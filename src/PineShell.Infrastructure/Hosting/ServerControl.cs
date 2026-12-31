using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace PineShell.Infrastructure.Hosting;

/// <summary>サーバを起動し、管理用の要求を送ります。</summary>
/// <param name="data">データフォルダーです。</param>
/// <param name="directory">サーバの実行ファイルのフォルダーです。</param>
public sealed class ServerControl(DataDirectory data, string directory)
{
    /// <summary>サーバの実行ファイルの名前です。</summary>
    public const string ServerFile = "PineShell.Server.exe";

    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(30);
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(30) };

    /// <summary>サーバを起動し、応答するまで待ちます。起動済みの場合は何もしません。起動できない場合は <see langword="null"/> を返します。</summary>
    public async Task<JsonNode?> StartAsync()
    {
        if (await TryGetStatusAsync().ConfigureAwait(false) is { } running)
        {
            return running;
        }

        // シェル経由で起動し、呼び出し元の標準出力をサーバへ引き継がないようにします。
        var info = new ProcessStartInfo(Path.Combine(directory, ServerFile)) { UseShellExecute = true, WorkingDirectory = directory };
        info.ArgumentList.Add(DataDirectory.Argument);
        info.ArgumentList.Add(data.Root);
        using var process = Process.Start(info) ?? throw new InvalidOperationException("The server could not be started.");
        var started = Stopwatch.StartNew();
        while (started.Elapsed < StartTimeout && !process.HasExited)
        {
            if (await TryGetStatusAsync().ConfigureAwait(false) is { } status)
            {
                return status;
            }

            await Task.Delay(200).ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>サーバを止め、応答しなくなるまで待ちます。停止済みの場合は何もしません。時間内に止まらない場合は <see langword="false"/> を返します。</summary>
    public async Task<bool> StopAsync()
    {
        if (await TryGetStatusAsync().ConfigureAwait(false) is null)
        {
            return true;
        }

        await PostAsync("stop").ConfigureAwait(false);
        var started = Stopwatch.StartNew();
        while (await TryGetStatusAsync().ConfigureAwait(false) is not null)
        {
            if (started.Elapsed > StopTimeout)
            {
                return false;
            }

            await Task.Delay(200).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>状態を返します。停止中の場合は <see langword="null"/> を返します。</summary>
    public async Task<JsonNode?> TryGetStatusAsync()
    {
        try
        {
            return data.ReadToken() is null ? null : await SendAsync(HttpMethod.Get, "status").ConfigureAwait(false);
        }
        catch (HttpRequestException exception) when (exception.StatusCode is null)
        {
            return null;
        }
    }

    /// <summary><c>stop</c>、<c>pause</c>、<c>resume</c> を実行します。</summary>
    public Task<JsonNode?> PostAsync(string command) => SendAsync(HttpMethod.Post, command);

    private async Task<JsonNode?> SendAsync(HttpMethod method, string path)
    {
        using var request = new HttpRequestMessage(method, $"http://127.0.0.1:{data.ReadOptions().Port}/admin/{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", data.ReadToken());
        using var response = await Client.SendAsync(request).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return JsonNode.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
    }
}
