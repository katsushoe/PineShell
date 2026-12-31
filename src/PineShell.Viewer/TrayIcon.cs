using System.ComponentModel;
using Microsoft.Extensions.Logging;
using PineShell.Infrastructure.Clients;
using PineShell.Infrastructure.Hosting;
using PineShell.Infrastructure.Updates;

namespace PineShell.Viewer;

/// <summary>登録済みのAIクライアントに行う操作です。</summary>
public enum ClientAction
{
    /// <summary>何もしません。</summary>
    None,

    /// <summary>現在の設定で登録し直します。</summary>
    Configure,

    /// <summary>登録を解除します。</summary>
    Unconfigure,
}

/// <summary>サーバの状態を示し、操作するトレイアイコンです。</summary>
public sealed partial class TrayIcon : Component
{
    private const int BalloonMilliseconds = 5000;

    private readonly ServerControl _control;
    private readonly AutoStart _autoStart;
    private readonly AutoUpdater _updater;
    private readonly DataDirectory _data;
    private readonly ClientRegistration _clients;
    private readonly ILogger? _logger;
    private readonly Dictionary<ServerStateKind, Icon> _icons;
    private bool _operating;
    private bool _refreshing;

    /// <summary>操作の対象を指定して作成します。</summary>
    public TrayIcon(ServerControl control, AutoStart autoStart, AutoUpdater updater, DataDirectory data, ClientRegistration clients, ILogger? logger)
    {
        _control = control;
        _autoStart = autoStart;
        _updater = updater;
        _data = data;
        _clients = clients;
        _logger = logger;
        _icons = Enum.GetValues<ServerStateKind>().ToDictionary(kind => kind, kind => TrayImages.Create(kind, SystemInformation.SmallIconSize));
        InitializeComponent();
        updateItem.Enabled = autoUpdateItem.Enabled = updater.IsSupported;
        Apply(State);
    }

    /// <summary>セッション一覧を開く操作です。</summary>
    public event EventHandler? OpenRequested;

    /// <summary>終了の操作です。</summary>
    public event EventHandler? ExitRequested;

    /// <summary>登録済みのAIクライアントを選んだときに、行う操作を尋ねます。引数はAIクライアントの表示名です。</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<string, ClientAction> AskClientAction { get; set; } = ShowClientDialog;

    /// <summary>最後に取得したサーバの状態です。</summary>
    public ServerState State { get; private set; } = new(ServerStateKind.Unknown);

    /// <summary>右クリックメニューです。</summary>
    public ContextMenuStrip Menu => trayMenu;

    /// <summary>アイコンを表示し、状態の取得を始めます。</summary>
    public void Show()
    {
        notifyIcon.Visible = true;
        refreshTimer.Start();
        OnRefresh(this, EventArgs.Empty);
        updateTimer.Enabled = _updater.IsSupported;
    }

    /// <summary>更新後の起動で、更新できたかどうかを知らせます。</summary>
    /// <param name="version">更新しようとした版です。</param>
    public void ShowUpdateResult(string version)
    {
        var succeeded = version == _updater.Current.ToString();
        if (!succeeded)
        {
            _logger?.LogError("The update to {Version} failed", version);
        }

        notifyIcon.ShowBalloonTip(
            BalloonMilliseconds, "PineShell", Strings.Format(succeeded ? "UpdateCompleted" : "UpdateFailed", version),
            succeeded ? ToolTipIcon.Info : ToolTipIcon.Error);
    }

    /// <summary>状態をアイコンとメニューに反映します。</summary>
    public void Apply(ServerState state)
    {
        State = state;
        var text = state.Kind switch
        {
            ServerStateKind.Running => Strings.Format("ServerRunning", state.Sessions),
            ServerStateKind.Paused => Strings.Format("ServerPaused", state.Sessions),
            ServerStateKind.Stopped => Strings.Get("ServerStopped"),
            _ => Strings.Get("ServerUnknown"),
        };
        ShowText(text);
        notifyIcon.Icon = _icons[state.Kind];
        checkItem.Enabled = true;
        startItem.Enabled = state.Kind == ServerStateKind.Stopped;
        stopItem.Enabled = state.Kind is ServerStateKind.Running or ServerStateKind.Paused;
        pauseItem.Enabled = state.Kind == ServerStateKind.Running;
        resumeItem.Enabled = state.Kind == ServerStateKind.Paused;
    }

    private void ShowText(string text)
    {
        statusItem.Text = Strings.Format("ServerStatus", text);
        notifyIcon.Text = $"PineShell: {text}";
    }

    private void OnOpen(object? sender, EventArgs e) => OpenRequested?.Invoke(this, EventArgs.Empty);

    private void OnExit(object? sender, EventArgs e) => ExitRequested?.Invoke(this, EventArgs.Empty);

    private async void OnRefresh(object? sender, EventArgs e)
    {
        if (_operating || _refreshing)
        {
            return;
        }

        _refreshing = true;
        var state = await ReadStateAsync();
        _refreshing = false;

        // 確認中に操作が始まった場合は、操作後の状態を優先します。
        if (!_operating && !_disposed)
        {
            Apply(state);
        }
    }

    private async void OnStart(object? sender, EventArgs e) => await RunAsync("ServerStarting", async () =>
    {
        if (await _control.StartAsync() is null)
        {
            throw new InvalidOperationException("The server did not start.");
        }
    });

    private async void OnStop(object? sender, EventArgs e)
    {
        // 停止するとセッションのプロセスも終わるため、作業中の場合は確認します。
        if (State.Sessions > 0 && MessageBox.Show(
            Strings.Format("ConfirmStop", State.Sessions), "PineShell", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) != DialogResult.OK)
        {
            return;
        }

        await RunAsync("ServerStopping", async () =>
        {
            if (!await _control.StopAsync())
            {
                throw new TimeoutException("The server did not stop.");
            }
        });
    }

    private async void OnPause(object? sender, EventArgs e) => await RunAsync("ServerPausing", () => _control.PostAsync("pause"));

    private async void OnResume(object? sender, EventArgs e) => await RunAsync("ServerResuming", () => _control.PostAsync("resume"));

    private void OnMenuOpening(object? sender, CancelEventArgs e)
    {
        autoStartItem.Checked = _autoStart.IsRegistered;
        foreach (var item in new[] { claudeItem, codexItem })
        {
            item.Checked = IsConfigured(ClientName(item));
        }

        try
        {
            autoUpdateItem.Checked = _updater.IsSupported && _updater.IsEnabled;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            autoUpdateItem.Checked = false;
            _logger?.LogWarning(exception, "The settings could not be read");
        }
    }

    private static string ClientName(ToolStripItem item) => (string)item.Tag!;

    private static ClientAction ShowClientDialog(string label)
    {
        var configure = new TaskDialogCommandLinkButton(Strings.Get("ClientConfigureAgain"), Strings.Get("ClientConfigureAgainNote"));
        var unconfigure = new TaskDialogCommandLinkButton(Strings.Get("ClientUnconfigure"), Strings.Get("ClientUnconfigureNote"));
        var selected = TaskDialog.ShowDialog(new TaskDialogPage
        {
            Caption = "PineShell",
            Heading = Strings.Format("ClientConfiguredAlready", label),
            Buttons = { configure, unconfigure, TaskDialogButton.Cancel },
            DefaultButton = TaskDialogButton.Cancel,
            AllowCancel = true,
        });
        return selected == configure ? ClientAction.Configure : selected == unconfigure ? ClientAction.Unconfigure : ClientAction.None;
    }

    private bool IsConfigured(string client)
    {
        try
        {
            return _clients.IsConfigured(client);
        }
        catch (Exception exception) when (exception is IOException or ClientConfigException or UnauthorizedAccessException)
        {
            // 未登録として扱い、登録を選んだときに理由を知らせます。
            _logger?.LogWarning(exception, "The settings of {Client} could not be read", client);
            return false;
        }
    }

    private async void OnClient(object? sender, EventArgs e)
    {
        var item = (ToolStripMenuItem)sender!;
        var client = ClientName(item);
        var label = item.Text!;
        var action = IsConfigured(client) ? AskClientAction(label) : ClientAction.Configure;
        if (action == ClientAction.None)
        {
            return;
        }

        var configure = action == ClientAction.Configure;
        await RunAsync(configure ? "ClientConfiguring" : "ClientUnconfiguring", async () =>
        {
            try
            {
                // 環境変数の変更はほかのアプリにも通知され、時間がかかることがあります。
                var result = await Task.Run(() => configure ? _clients.Configure(client, _data) : _clients.Unconfigure(client));
                var message = !result.Changed ? "ClientUnchanged" : configure ? "ClientConfigured" : "ClientUnconfigured";
                ShowClientResult(Strings.Format(message, label), ToolTipIcon.Info);
            }
            catch (ClientConfigException exception)
            {
                _logger?.LogError(exception, "The settings of {Client} could not be changed", client);
                ShowClientResult(Strings.Format($"Error_{exception.Code}", label), ToolTipIcon.Error);
            }
        });
    }

    private void ShowClientResult(string text, ToolTipIcon icon)
    {
        if (!_disposed)
        {
            notifyIcon.ShowBalloonTip(BalloonMilliseconds, "PineShell", text, icon);
        }
    }

    private void OnToggleAutoUpdate(object? sender, EventArgs e) => Try(() => _updater.IsEnabled = !_updater.IsEnabled);

    private async void OnUpdateTimer(object? sender, EventArgs e)
    {
        // ログを見ている間は、ウィンドウを閉じないようにします。
        if (_operating || Application.OpenForms.Count > 0)
        {
            return;
        }

        try
        {
            await Task.Run(_updater.RunScheduledAsync);
        }
        catch (Exception exception)
        {
            // オフラインなどでも起きるため、通知はしません。後でもう一度試します。
            _logger?.LogWarning(exception, "The automatic update failed");
        }
    }

    private async void OnUpdate(object? sender, EventArgs e) => await RunAsync("UpdateChecking", async () =>
    {
        var package = await Task.Run(_updater.FindAsync);
        if (package is null)
        {
            MessageBox.Show(Strings.Format("UpdateNone", _updater.Current), "PineShell", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        else if (MessageBox.Show(
            Strings.Format("UpdateConfirm", package.Version, _updater.Current), "PineShell", MessageBoxButtons.OKCancel,
            MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.OK)
        {
            ShowText(Strings.Get("UpdateDownloading"));
            await Task.Run(() => _updater.InstallAsync(package));
        }
    });

    private void OnToggleAutoStart(object? sender, EventArgs e) => Try(() =>
    {
        if (_autoStart.IsRegistered)
        {
            _autoStart.Unregister();
        }
        else
        {
            _autoStart.Register();
        }
    });

    private void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            ReportFailure(exception);
        }
    }

    private async Task RunAsync(string progress, Func<Task> action)
    {
        if (_operating)
        {
            return;
        }

        _operating = true;
        ShowText(Strings.Get(progress));
        foreach (var item in new[] { checkItem, startItem, stopItem, pauseItem, resumeItem, updateItem, claudeItem, codexItem })
        {
            item.Enabled = false;
        }

        try
        {
            await action();
        }
        catch (Exception exception)
        {
            ReportFailure(exception);
        }

        var state = await ReadStateAsync();
        _operating = false;
        updateItem.Enabled = _updater.IsSupported;
        claudeItem.Enabled = codexItem.Enabled = true;
        if (!_disposed)
        {
            Apply(state);
        }
    }

    private async Task<ServerState> ReadStateAsync()
    {
        try
        {
            // 設定ファイルの読み取りも含めて、画面の処理を止めないようにします。
            return ServerState.From(await Task.Run(_control.TryGetStatusAsync));
        }
        catch (Exception exception)
        {
            if (State.Kind != ServerStateKind.Unknown)
            {
                _logger?.LogWarning(exception, "The server state could not be read");
            }

            return new ServerState(ServerStateKind.Unknown);
        }
    }

    private void ReportFailure(Exception exception)
    {
        _logger?.LogError(exception, "Tray operation failed");
        if (!_disposed)
        {
            notifyIcon.ShowBalloonTip(BalloonMilliseconds, "PineShell", Strings.Get("OperationFailed"), ToolTipIcon.Error);
        }
    }
}
