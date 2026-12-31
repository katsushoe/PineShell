using Microsoft.Extensions.Logging;
using PineShell.Infrastructure.Clients;
using PineShell.Infrastructure.Hosting;
using PineShell.Infrastructure.Logs;
using PineShell.Infrastructure.Updates;

namespace PineShell.Viewer;

/// <summary>トレイに常駐し、求められたときにセッション一覧を開きます。</summary>
internal sealed class TrayContext : ApplicationContext
{
    private readonly SqliteLogReader _reader;
    private readonly AutoUpdater _updater;
    private readonly TrayIcon _icon;
    private readonly RegisteredWaitHandle _openRegistration;
    private readonly RegisteredWaitHandle _exitRegistration;
    private MainForm? _form;

    /// <param name="data">データフォルダーです。</param>
    /// <param name="openSignal">後から起動したアプリが、一覧の表示を求める合図です。</param>
    /// <param name="exitSignal">インストーラーなどが、終了を求める合図です。</param>
    /// <param name="updatedVersion">更新後の起動の場合に、更新しようとした版です。</param>
    /// <param name="logger">製品ログです。</param>
    public TrayContext(DataDirectory data, WaitHandle openSignal, WaitHandle exitSignal, string? updatedVersion, ILogger? logger)
    {
        _reader = new SqliteLogReader(data.DatabasePath);
        var control = new ServerControl(data, AppContext.BaseDirectory);
        var version = typeof(ReleaseSource).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);
        _updater = new AutoUpdater(
            data, control, new ReleaseSource(data, version), new UpdateInstaller(data, AppContext.BaseDirectory), TimeProvider.System);
        _icon = new TrayIcon(
            control, new AutoStart(AppContext.BaseDirectory, data.Root), _updater, data, ClientRegistration.ForCurrentUser(), logger);
        _icon.OpenRequested += (_, _) => OpenSessions();
        _icon.ExitRequested += (_, _) => ExitThread();
        var context = SynchronizationContext.Current ?? throw new InvalidOperationException("The user interface thread is not ready.");
        _openRegistration = OnSignal(openSignal, OpenSessions);
        _exitRegistration = OnSignal(exitSignal, ExitThread);

        RegisteredWaitHandle OnSignal(WaitHandle signal, Action action) => ThreadPool.RegisterWaitForSingleObject(
            signal, (_, _) => context.Post(_ => action(), null), null, Timeout.Infinite, executeOnlyOnce: false);

        _icon.Show();
        if (updatedVersion is not null)
        {
            _icon.ShowUpdateResult(updatedVersion);
        }
    }

    /// <summary>セッション一覧を開きます。開いている場合は手前に表示します。</summary>
    public void OpenSessions()
    {
        if (_form is null || _form.IsDisposed)
        {
            _form = new MainForm(_reader);
            _form.Show();
        }

        if (_form.WindowState == FormWindowState.Minimized)
        {
            _form.WindowState = FormWindowState.Normal;
        }

        _form.Activate();
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _openRegistration.Unregister(null);
            _exitRegistration.Unregister(null);
            _icon.Dispose();
            _updater.Dispose();
        }

        base.Dispose(disposing);
    }
}
