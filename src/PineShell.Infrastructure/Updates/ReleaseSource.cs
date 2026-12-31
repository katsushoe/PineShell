using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using PineShell.Core.Configuration;
using PineShell.Infrastructure.Hosting;

namespace PineShell.Infrastructure.Updates;

/// <summary>公開されている、今より新しいインストーラーです。</summary>
/// <param name="Version">版です。</param>
/// <param name="FileName">MSIのファイル名です。</param>
/// <param name="Address">ダウンロード元です。</param>
/// <param name="Size">バイト数です。</param>
/// <param name="Sha256">SHA-256の16進表記です。</param>
public sealed record ReleasePackage(Version Version, string FileName, Uri Address, long Size, string Sha256);

/// <summary>GitHub Releasesから、新しい正式版を探して取得します。</summary>
/// <param name="data">データフォルダーです。</param>
/// <param name="current">今の版です。</param>
/// <param name="handler">通信の処理です。省略時は実際に接続します。</param>
public sealed class ReleaseSource(DataDirectory data, Version current, HttpMessageHandler? handler = null)
{
    private const string Repository = "katsushoe/PineShell";
    private const string DigestPrefix = "sha256:";
    private const long MaximumPackageBytes = 512L * 1024 * 1024;
    private const int MaximumMetadataBytes = 1024 * 1024;
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(15);

    private readonly HttpClient _client = new(handler ?? new SocketsHttpHandler())
    {
        Timeout = TimeSpan.FromSeconds(30),
        MaxResponseContentBufferSize = MaximumMetadataBytes,
        DefaultRequestHeaders = { UserAgent = { new ProductInfoHeaderValue("PineShell", current.ToString()) } },
    };

    /// <summary>今の版です。</summary>
    public Version Current => current;

    /// <summary>新しい正式版を探します。ない場合は <see langword="null"/> を返します。</summary>
    public async Task<ReleasePackage?> FindAsync()
    {
        using var response = await _client.GetAsync(new Uri($"https://api.github.com/repos/{Repository}/releases/latest")).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            // 正式版をまだ公開していません。
            return null;
        }

        response.EnsureSuccessStatusCode();
        var release = await response.Content.ReadFromJsonAsync<Release>(JsonDefaults.Compact).ConfigureAwait(false);
        if (release is null || release.Draft || release.Prerelease
            || !Version.TryParse(release.TagName?.TrimStart('v'), out var published))
        {
            return null;
        }

        // 実行ファイルの版は常に4桁のため、3桁で公開した版も4桁にそろえて比べます。
        var version = new Version(published.Major, published.Minor, Math.Max(published.Build, 0), Math.Max(published.Revision, 0));
        if (version <= current)
        {
            return null;
        }

        var name = $"PineShell-{published}-win-x64.msi";
        var address = $"https://github.com/{Repository}/releases/download/{release.TagName}/{name}";
        var asset = release.Assets?.FirstOrDefault(candidate => candidate.Name == name && candidate.BrowserDownloadUrl == address)
            ?? throw new InvalidDataException($"The release {release.TagName} has no installer.");
        if (asset.Size is <= 0 or > MaximumPackageBytes)
        {
            throw new InvalidDataException($"The size of the installer is not acceptable: {asset.Size}");
        }

        return asset.Digest?.StartsWith(DigestPrefix, StringComparison.Ordinal) == true
            ? new ReleasePackage(version, name, new Uri(address), asset.Size, asset.Digest[DigestPrefix.Length..])
            : throw new InvalidDataException("The release has no SHA-256 digest.");
    }

    /// <summary>MSIを取得し、大きさとSHA-256を確かめて、そのパスを返します。取得済みの場合は再利用します。</summary>
    public async Task<string> DownloadAsync(ReleasePackage package)
    {
        var folder = Directory.CreateDirectory(data.UpdateDirectory);
        var path = Path.Combine(folder.FullName, package.FileName);
        if (File.Exists(path) && await MatchesAsync(path, package).ConfigureAwait(false))
        {
            return path;
        }

        // 修復には元のMSIが必要なため、今の版のものは残します。3桁で公開した版は、ファイル名も3桁です。
        string[] keep = [$"PineShell-{current}-win-x64.msi", $"PineShell-{current.ToString(3)}-win-x64.msi"];
        foreach (var old in folder.EnumerateFiles("PineShell-*").Where(file => !keep.Contains(file.Name)))
        {
            old.Delete();
        }

        var partial = path + ".partial";
        using var timeout = new CancellationTokenSource(DownloadTimeout);
        using (var response = await _client.GetAsync(package.Address, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            await using var target = File.Create(partial);
            var buffer = new byte[81920];
            int read;
            while ((read = await source.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
            {
                if (target.Length + read > package.Size)
                {
                    throw new InvalidDataException("The installer is larger than announced.");
                }

                await target.WriteAsync(buffer.AsMemory(0, read), timeout.Token).ConfigureAwait(false);
            }
        }

        if (!await MatchesAsync(partial, package).ConfigureAwait(false))
        {
            File.Delete(partial);
            throw new InvalidDataException("The installer does not match its SHA-256 digest.");
        }

        File.Move(partial, path, overwrite: true);
        return path;
    }

    private static async Task<bool> MatchesAsync(string path, ReleasePackage package)
    {
        await using var file = File.OpenRead(path);
        return file.Length == package.Size
            && Convert.ToHexString(await SHA256.HashDataAsync(file).ConfigureAwait(false)).Equals(package.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    private sealed record Release(string? TagName, bool Draft, bool Prerelease, List<Asset>? Assets);

    private sealed record Asset(string? Name, string? BrowserDownloadUrl, long Size, string? Digest);
}
