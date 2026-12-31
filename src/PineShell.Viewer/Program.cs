using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using PineShell.Infrastructure.Hosting;
using PineShell.Infrastructure.Updates;

namespace PineShell.Viewer;

/// <summary>ログ閲覧アプリの起点です。</summary>
internal static class Program
{
    private const int AnyProcess = -1;

    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        DataDirectory? data = null;
        ILogger? logger = null;
        Application.ThreadException += (_, e) => Report(e.Exception, data, logger);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Report(e.ExceptionObject as Exception, data, logger);
            Environment.Exit(1);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            logger?.LogError(e.Exception, "Unobserved task exception");
            e.SetObserved();
        };

        try
        {
            data = DataDirectory.Resolve(args);
            if (Directory.Exists(data.LogDirectory))
            {
                logger = new FileLoggerProvider(data.LogDirectory, TimeProvider.System).CreateLogger("Viewer");
            }

            var trayOnly = args.Contains(AutoStart.TrayArgument);
            using var openSignal = new EventWaitHandle(false, EventResetMode.AutoReset, TraySignals.Open(data), out var isFirst);
            if (!isFirst)
            {
                // 起動済みのアプリに一覧を開かせ、トレイアイコンが重ならないようにします。
                if (!trayOnly)
                {
                    AllowSetForegroundWindow(AnyProcess);
                    openSignal.Set();
                }

                return 0;
            }

            using var exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, TraySignals.Exit(data));
            var updated = Array.IndexOf(args, UpdateInstaller.UpdatedArgument);
            using var context = new TrayContext(
                data, openSignal, exitSignal, updated < 0 ? null : args.ElementAtOrDefault(updated + 1), logger);
            if (!trayOnly)
            {
                context.OpenSessions();
            }

            Application.Run(context);
            return 0;
        }
        catch (Exception exception)
        {
            Report(exception, data, logger);
            return 1;
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);

    private static void Report(Exception? exception, DataDirectory? data, ILogger? logger)
    {
        logger?.LogError(exception, "Unexpected viewer error");
        MessageBox.Show(
            Strings.Format("UnexpectedError", data?.LogDirectory ?? string.Empty), "PineShell", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
