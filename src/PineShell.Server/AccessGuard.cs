using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace PineShell.Server;

/// <summary>Host、Origin、接続用トークンを検査します。</summary>
internal sealed class AccessGuard(RequestDelegate next, AccessToken token)
{
    public const string VersionPath = "/version";
    private const string Scheme = "Bearer ";

    public async Task InvokeAsync(HttpContext context)
    {
        // DNSリバインディングと、Webページからの呼び出しを防ぎます。
        if (!IsLoopback(context.Request.Host.Host) || !IsAllowedOrigin(context.Request.Headers.Origin.ToString()))
        {
            await RejectAsync(context, StatusCodes.Status403Forbidden, "forbidden_origin").ConfigureAwait(false);
            return;
        }

        if (context.Request.Path != VersionPath && !token.Matches(ReadToken(context.Request)))
        {
            context.Response.Headers.WWWAuthenticate = Scheme.Trim();
            await RejectAsync(context, StatusCodes.Status401Unauthorized, "invalid_token").ConfigureAwait(false);
            return;
        }

        await next(context).ConfigureAwait(false);
    }

    private static string ReadToken(HttpRequest request)
    {
        var value = request.Headers.Authorization.ToString();
        return value.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase) ? value[Scheme.Length..].Trim() : string.Empty;
    }

    private static bool IsAllowedOrigin(string origin) =>
        origin.Length == 0 || (Uri.TryCreate(origin, UriKind.Absolute, out var uri) && IsLoopback(uri.Host));

    private static bool IsLoopback(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        (IPAddress.TryParse(host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address));

    private static Task RejectAsync(HttpContext context, int status, string error)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new { error });
    }
}

/// <summary>接続用トークンです。</summary>
internal sealed class AccessToken(string value)
{
    private readonly byte[] _hash = SHA256.HashData(Encoding.UTF8.GetBytes(value));

    public bool Matches(string candidate) =>
        CryptographicOperations.FixedTimeEquals(_hash, SHA256.HashData(Encoding.UTF8.GetBytes(candidate)));
}
