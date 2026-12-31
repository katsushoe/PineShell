using System.Security.Cryptography;
using System.Text;

namespace PineShell.Infrastructure.Hosting;

/// <summary>起動済みのトレイアプリへ送る合図の名前です。データフォルダーごとに分けます。</summary>
public static class TraySignals
{
    /// <summary>セッション一覧の表示を求める合図です。</summary>
    public static string Open(DataDirectory data) => Name(data, string.Empty);

    /// <summary>終了を求める合図です。</summary>
    public static string Exit(DataDirectory data) => Name(data, ".Exit");

    private static string Name(DataDirectory data, string suffix)
    {
        var root = Path.TrimEndingDirectorySeparator(data.Root).ToUpperInvariant();
        return $@"Local\PineShell.Viewer.{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(root)))}{suffix}";
    }
}
