using Microsoft.Win32;

namespace PineShell.Infrastructure.Hosting;

/// <summary>サインイン時の自動起動を登録します。</summary>
/// <param name="directory">実行ファイルのフォルダーです。</param>
/// <param name="dataDirectory">データフォルダーです。</param>
/// <param name="runKey">登録先のレジストリキーです。</param>
public sealed class AutoStart(string directory, string dataDirectory, string runKey = AutoStart.DefaultRunKey)
{
    /// <summary>トレイだけを表示して起動する、ログ閲覧アプリの引数です。</summary>
    public const string TrayArgument = "--tray";

    private const string DefaultRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ServerValue = "PineShell";
    private const string TrayValue = "PineShell.Tray";

    /// <summary>サーバが登録済みかを示します。</summary>
    public bool IsRegistered
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(runKey);
            return key?.GetValue(ServerValue) is not null;
        }
    }

    /// <summary>サーバとトレイを登録します。</summary>
    public void Register()
    {
        var data = $"{DataDirectory.Argument} \"{Path.TrimEndingDirectorySeparator(dataDirectory)}\"";
        using var key = Registry.CurrentUser.CreateSubKey(runKey);
        key.SetValue(ServerValue, $"\"{Path.Combine(directory, ServerControl.ServerFile)}\" {data}");
        key.SetValue(TrayValue, $"\"{Path.Combine(directory, "PineShell.Viewer.exe")}\" {TrayArgument} {data}");
    }

    /// <summary>サーバとトレイの登録を解除します。</summary>
    public void Unregister()
    {
        using var key = Registry.CurrentUser.OpenSubKey(runKey, writable: true);
        key?.DeleteValue(ServerValue, throwOnMissingValue: false);
        key?.DeleteValue(TrayValue, throwOnMissingValue: false);
    }
}
