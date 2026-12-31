using System.ComponentModel;

namespace PineShell.Viewer;

partial class TrayIcon
{
    private Container components = null!;
    private NotifyIcon notifyIcon;
    private ContextMenuStrip trayMenu;
    private ToolStripMenuItem openItem;
    private ToolStripSeparator openSeparator;
    private ToolStripMenuItem serverMenu;
    private ToolStripMenuItem statusItem;
    private ToolStripSeparator statusSeparator;
    private ToolStripMenuItem checkItem;
    private ToolStripMenuItem startItem;
    private ToolStripMenuItem stopItem;
    private ToolStripMenuItem pauseItem;
    private ToolStripMenuItem resumeItem;
    private ToolStripMenuItem clientMenu;
    private ToolStripMenuItem claudeItem;
    private ToolStripMenuItem codexItem;
    private ToolStripMenuItem autoStartItem;
    private ToolStripMenuItem updateItem;
    private ToolStripMenuItem autoUpdateItem;
    private ToolStripSeparator exitSeparator;
    private ToolStripMenuItem exitItem;
    private System.Windows.Forms.Timer refreshTimer;
    private System.Windows.Forms.Timer updateTimer;
    private bool _disposed;

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            notifyIcon.Visible = false;
            components.Dispose();
            foreach (var icon in _icons.Values)
            {
                icon.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(
        nameof(notifyIcon), nameof(trayMenu), nameof(refreshTimer), nameof(updateTimer),
        nameof(openItem), nameof(openSeparator), nameof(serverMenu), nameof(statusItem),
        nameof(statusSeparator), nameof(checkItem), nameof(startItem), nameof(stopItem),
        nameof(pauseItem), nameof(resumeItem), nameof(autoStartItem), nameof(updateItem),
        nameof(autoUpdateItem), nameof(exitSeparator), nameof(clientMenu), nameof(claudeItem), nameof(codexItem),
        nameof(exitItem))]
    private void InitializeComponent()
    {
        components = new Container();
        notifyIcon = new NotifyIcon(components);
        trayMenu = new ContextMenuStrip(components);
        refreshTimer = new System.Windows.Forms.Timer(components);
        updateTimer = new System.Windows.Forms.Timer(components);
        openItem = new ToolStripMenuItem();
        openSeparator = new ToolStripSeparator();
        serverMenu = new ToolStripMenuItem();
        statusItem = new ToolStripMenuItem();
        statusSeparator = new ToolStripSeparator();
        checkItem = new ToolStripMenuItem();
        startItem = new ToolStripMenuItem();
        stopItem = new ToolStripMenuItem();
        pauseItem = new ToolStripMenuItem();
        resumeItem = new ToolStripMenuItem();
        clientMenu = new ToolStripMenuItem();
        claudeItem = new ToolStripMenuItem();
        codexItem = new ToolStripMenuItem();
        autoStartItem = new ToolStripMenuItem();
        updateItem = new ToolStripMenuItem();
        autoUpdateItem = new ToolStripMenuItem();
        exitSeparator = new ToolStripSeparator();
        exitItem = new ToolStripMenuItem();
        trayMenu.SuspendLayout();
        //
        // trayMenu
        //
        trayMenu.Items.AddRange(new ToolStripItem[] { openItem, openSeparator, serverMenu, clientMenu, autoStartItem, autoUpdateItem, updateItem, exitSeparator, exitItem });
        trayMenu.Name = "trayMenu";
        trayMenu.Opening += OnMenuOpening;
        //
        // serverMenu
        //
        serverMenu.DropDownItems.AddRange(new ToolStripItem[] { statusItem, statusSeparator, checkItem, startItem, stopItem, pauseItem, resumeItem });
        serverMenu.Name = "serverMenu";
        serverMenu.Text = "MCPサーバー(&M)";
        //
        // statusItem
        //
        statusItem.Enabled = false;
        statusItem.Name = "statusItem";
        //
        // openItem
        //
        openItem.Font = new Font(trayMenu.Font, FontStyle.Bold);
        openItem.Name = "openItem";
        openItem.Text = "開く(&O)";
        openItem.Click += OnOpen;
        //
        // checkItem
        //
        checkItem.Name = "checkItem";
        checkItem.Text = "状態を確認(&C)";
        checkItem.Click += OnRefresh;
        //
        // startItem
        //
        startItem.Name = "startItem";
        startItem.Text = "起動(&S)";
        startItem.Click += OnStart;
        //
        // stopItem
        //
        stopItem.Name = "stopItem";
        stopItem.Text = "停止(&T)";
        stopItem.Click += OnStop;
        //
        // pauseItem
        //
        pauseItem.Name = "pauseItem";
        pauseItem.Text = "一時停止(&P)";
        pauseItem.Click += OnPause;
        //
        // resumeItem
        //
        resumeItem.Name = "resumeItem";
        resumeItem.Text = "再開(&R)";
        resumeItem.Click += OnResume;
        //
        // clientMenu
        //
        clientMenu.DropDownItems.AddRange(new ToolStripItem[] { claudeItem, codexItem });
        clientMenu.Name = "clientMenu";
        clientMenu.Text = "AIに登録（MCPサーバ）(&I)";
        //
        // claudeItem
        //
        claudeItem.Name = "claudeItem";
        claudeItem.Tag = "claude";
        claudeItem.Text = "Claude Code";
        claudeItem.Click += OnClient;
        //
        // codexItem
        //
        codexItem.Name = "codexItem";
        codexItem.Tag = "codex";
        codexItem.Text = "Codex（ChatGPT）";
        codexItem.Click += OnClient;
        //
        // autoStartItem
        //
        autoStartItem.Name = "autoStartItem";
        autoStartItem.Text = "サインイン時に自動で起動(&A)";
        autoStartItem.Click += OnToggleAutoStart;
        //
        // autoUpdateItem
        //
        autoUpdateItem.Name = "autoUpdateItem";
        autoUpdateItem.Text = "自動で更新(&G)";
        autoUpdateItem.Click += OnToggleAutoUpdate;
        //
        // updateItem
        //
        updateItem.Name = "updateItem";
        updateItem.Text = "更新を確認(&U)";
        updateItem.Click += OnUpdate;
        //
        // exitItem
        //
        exitItem.Name = "exitItem";
        exitItem.Text = "終了(&X)";
        exitItem.Click += OnExit;
        //
        // notifyIcon
        //
        notifyIcon.ContextMenuStrip = trayMenu;
        notifyIcon.DoubleClick += OnOpen;
        //
        // refreshTimer
        //
        refreshTimer.Interval = 5000;
        refreshTimer.Tick += OnRefresh;
        //
        // updateTimer
        //
        updateTimer.Interval = 60000;
        updateTimer.Tick += OnUpdateTimer;
        trayMenu.ResumeLayout(false);
    }
}
