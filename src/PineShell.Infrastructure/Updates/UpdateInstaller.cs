using System.Diagnostics;
using Microsoft.Win32;
using PineShell.Infrastructure.Hosting;

namespace PineShell.Infrastructure.Updates;

/// <summary>更新後に戻す、サーバの状態です。</summary>
public enum ServerRestore
{
    /// <summary>止めたままにします。</summary>
    Stopped,

    /// <summary>起動します。</summary>
    Running,

    /// <summary>起動して、受け付けを一時停止します。</summary>
    Paused,
}

/// <summary>別のプロセスでPineShellを終了させ、MSIを適用してから、起動し直します。</summary>
/// <param name="data">データフォルダーです。</param>
/// <param name="directory">実行ファイルのフォルダーです。</param>
/// <param name="productKey">MSIがインストール先を記録するレジストリキーです。</param>
/// <param name="start">プロセスを起動する処理です。</param>
public sealed class UpdateInstaller(
    DataDirectory data, string directory, string productKey = UpdateInstaller.DefaultProductKey, Action<ProcessStartInfo>? start = null)
{
    /// <summary>更新後に起動したことをログ閲覧アプリへ伝える引数です。後ろに、更新しようとした版が続きます。</summary>
    public const string UpdatedArgument = "--updated";

    private const string DefaultProductKey = @"Software\Akatsukisoft\PineShell";
    private const string VariablePrefix = "PINESHELL_UPDATE_";

    private string AttemptPath => Path.Combine(data.UpdateDirectory, "last-attempt.txt");

    /// <summary>MSIでインストールした場所から動いているかを示します。</summary>
    public bool IsInstalled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(productKey);
            return key?.GetValue("InstallDirectory") is string { Length: > 0 } installed
                && string.Equals(Normalize(Path.Combine(installed, "bin")), Normalize(directory), StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>その版への更新を試したことがあるかを示します。失敗する更新を、自動で繰り返さないために使います。</summary>
    public bool WasAttempted(Version version) => File.Exists(AttemptPath) && File.ReadAllText(AttemptPath).Trim() == version.ToString();

    /// <summary>更新を始めます。このプロセスとサーバは、まもなく終了します。</summary>
    public void Start(string package, Version version, ServerRestore restore)
    {
        Directory.CreateDirectory(data.UpdateDirectory);
        Directory.CreateDirectory(data.LogDirectory);
        File.WriteAllText(AttemptPath, version.ToString());

        // パスは環境変数で渡し、cmdの記号として解釈されないようにします。
        var values = new Dictionary<string, string>
        {
            ["CLI"] = Path.Combine(directory, "pineshell.exe"),
            ["VIEWER"] = Path.Combine(directory, "PineShell.Viewer.exe"),
            ["DATA"] = Path.TrimEndingDirectorySeparator(data.Root),
            ["MSI"] = package,
            ["LOG"] = Path.Combine(data.LogDirectory, "update.log"),
        };
        var steps = new List<string>
        {
            // cmdは先に1行全体の変数を置き換えます。起動し直すサーバには引き継がないよう、ここで消します。
            string.Join('&', values.Keys.Select(name => $"set \"{VariablePrefix}{name}=\"")),
            $"{Cli("shutdown")}&&start \"\" /wait msiexec.exe /i {Variable("MSI")} /qn /norestart /l*v {Variable("LOG")}",
        };

        // 更新に失敗した場合も、残っている版で起動し直します。
        if (restore != ServerRestore.Stopped)
        {
            steps.Add($"{Cli("start")}&&{Cli(restore == ServerRestore.Paused ? "pause" : "resume")}");
        }

        steps.Add($"start \"\" {Variable("VIEWER")} {AutoStart.TrayArgument} {DataDirectory.Argument} {Variable("DATA")} {UpdatedArgument} {version}");
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/d /s /c \"{string.Join('&', steps)}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = data.Root,
        };
        foreach (var (name, value) in values)
        {
            info.Environment[VariablePrefix + name] = value;
        }

        (start ?? StartProcess)(info);

        static string Variable(string name) => $"\"%{VariablePrefix}{name}%\"";
        static string Cli(string command) => $"{Variable("CLI")} {command} {DataDirectory.Argument} {Variable("DATA")}";
    }

    private static void StartProcess(ProcessStartInfo info)
    {
        using var process = Process.Start(info) ?? throw new InvalidOperationException("The update could not be started.");
    }

    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}
