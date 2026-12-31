namespace PineShell.Infrastructure.Workers;

/// <summary>利用者のPCにあるPowerShell 7を探します。</summary>
public static class PowerShellLocator
{
    private const string FileName = "pwsh.exe";

    /// <summary><c>PATH</c>、既定のインストール先、ストア版の順に探します。見つからない場合は <see langword="null"/> を返します。</summary>
    public static string? Find() => Find(
        Environment.GetEnvironmentVariable("PATH"),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary>探す場所を指定して探します。</summary>
    /// <param name="path"><c>PATH</c> の値です。</param>
    /// <param name="programFiles">Program Filesフォルダーです。</param>
    /// <param name="localAppData">利用者のアプリデータのフォルダーです。</param>
    public static string? Find(string? path, string programFiles, string localAppData)
    {
        // ストア版の実体の場所は更新のたびに変わるため、変わらない起動用のリンクを使います。
        var packages = Path.Combine(programFiles, "WindowsApps") + Path.DirectorySeparatorChar;
        return (path ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(folder => folder.Trim('"'))
            .Where(folder => Path.IsPathFullyQualified(folder) && !folder.StartsWith(packages, StringComparison.OrdinalIgnoreCase))
            .Append(Path.Combine(programFiles, "PowerShell", "7"))
            .Append(Path.Combine(localAppData, "Microsoft", "WindowsApps"))
            .Select(folder => Path.Combine(folder, FileName))
            .FirstOrDefault(File.Exists);
    }
}
