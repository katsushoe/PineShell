using System.ComponentModel;
using System.Diagnostics;

namespace PineShell.Infrastructure.Hosting;

/// <summary>サーバとトレイアプリを終了させ、実行ファイルを置き換えられる状態にします。</summary>
/// <param name="data">データフォルダーです。</param>
/// <param name="directory">実行ファイルのフォルダーです。</param>
public sealed class ProductShutdown(DataDirectory data, string directory)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private static readonly string[] ProcessNames = ["PineShell.Server", "PineShell.Viewer"];

    /// <summary>終了を求め、すべて終わるまで待ちます。時間内に終わらない場合は <see langword="false"/> を返します。</summary>
    public async Task<bool> RunAsync()
    {
        var stopped = await new ServerControl(data, directory).StopAsync().ConfigureAwait(false);
        var started = Stopwatch.StartNew();
        while (RequestTrayExit() || IsAnyRunning() || IsWorkerLoaded())
        {
            if (started.Elapsed > Timeout)
            {
                return false;
            }

            await Task.Delay(200).ConfigureAwait(false);
        }

        return stopped;
    }

    private bool RequestTrayExit()
    {
        if (!EventWaitHandle.TryOpenExisting(TraySignals.Exit(data), out var signal))
        {
            return false;
        }

        using (signal)
        {
            signal.Set();
        }

        return true;
    }

    private bool IsAnyRunning()
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)) + Path.DirectorySeparatorChar;
        var found = false;
        foreach (var process in ProcessNames.SelectMany(Process.GetProcessesByName))
        {
            using (process)
            {
                found |= PathOf(process)?.StartsWith(root, StringComparison.OrdinalIgnoreCase) == true;
            }
        }

        return found;
    }

    // ワーカーはpwshの中で動くため、プロセス名ではなく、DLLが使用中かどうかで調べます。
    private bool IsWorkerLoaded()
    {
        try
        {
            using var file = new FileStream(Path.Combine(directory, "worker", "PineShell.Worker.dll"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException)
        {
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    private static string? PathOf(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            // 終了した直後のプロセスと、ほかの利用者のプロセスは対象にしません。
            return null;
        }
    }
}
