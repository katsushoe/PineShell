using System.Runtime.ExceptionServices;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using PineShell.Infrastructure.Clients;
using PineShell.Infrastructure.Hosting;
using PineShell.Infrastructure.Logs;
using PineShell.Infrastructure.Updates;
using PineShell.Viewer;

namespace PineShell.Integration.Tests;

public sealed class TrayTests(ServerFixture fixture) : IClassFixture<ServerFixture>, IDisposable
{
    private readonly DirectoryInfo _profile = Directory.CreateTempSubdirectory("pineshell-tray-profile-");
    private readonly string _runKey = $@"Software\PineShell.Tests.{Guid.NewGuid():N}";

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_runKey, throwOnMissingSubKey: false);
        _profile.Delete(true);
    }

    [Theory]
    [InlineData(null, ServerStateKind.Stopped, 0)]
    [InlineData("{\"state\":\"running\",\"sessions\":2}", ServerStateKind.Running, 2)]
    [InlineData("{\"state\":\"paused\",\"sessions\":1}", ServerStateKind.Paused, 1)]
    [InlineData("{\"state\":\"new\"}", ServerStateKind.Unknown, 0)]
    public void State_FromServerResponse_IsRecognized(string? json, ServerStateKind kind, int sessions) =>
        ServerState.From(json is null ? null : JsonNode.Parse(json)).Should().Be(new ServerState(kind, sessions));

    [Theory]
    [InlineData(ServerStateKind.Running, "stopItem,pauseItem")]
    [InlineData(ServerStateKind.Paused, "stopItem,resumeItem")]
    [InlineData(ServerStateKind.Stopped, "startItem")]
    [InlineData(ServerStateKind.Unknown, "")]
    public void Menu_ForEachState_EnablesOnlyPossibleOperations(ServerStateKind kind, string expected) => RunInSta(() =>
    {
        using var icon = CreateIcon(fixture.Data);

        icon.Apply(new ServerState(kind, 3));

        var server = (ToolStripMenuItem)icon.Menu.Items["serverMenu"]!;
        string[] operations = ["startItem", "stopItem", "pauseItem", "resumeItem"];
        string.Join(',', operations.Where(name => server.DropDownItems[name]!.Enabled)).Should().Be(expected);
        server.DropDownItems["checkItem"]!.Enabled.Should().BeTrue();
        server.DropDownItems["statusItem"]!.Text.Should().StartWith("状態: ").And.NotContain("Server");
    });

    [Fact]
    public void Menu_OpenAndExit_RaiseEvents() => RunInSta(() =>
    {
        using var icon = CreateIcon(fixture.Data);
        var raised = new List<string>();
        icon.OpenRequested += (_, _) => raised.Add("open");
        icon.ExitRequested += (_, _) => raised.Add("exit");

        icon.Menu.Items["openItem"]!.PerformClick();
        icon.Menu.Items["exitItem"]!.PerformClick();

        raised.Should().Equal("open", "exit");
    });

    [Fact]
    public void Menu_WhenNotInstalledByMsi_DisablesUpdates() => RunInSta(() =>
    {
        using var icon = CreateIcon(fixture.Data);

        icon.Menu.Items["updateItem"]!.Enabled.Should().BeFalse();
        icon.Menu.Items["autoUpdateItem"]!.Enabled.Should().BeFalse();
    });

    [Fact]
    public void Menu_PauseAndResume_ChangeServer() => RunInSta(() =>
    {
        using var icon = CreateIcon(fixture.Data);
        icon.Show();
        WaitFor(() => icon.State.Kind == ServerStateKind.Running);
        var server = (ToolStripMenuItem)icon.Menu.Items["serverMenu"]!;

        // 状態の確認中に押した操作も受け付けます。
        server.DropDownItems["checkItem"]!.PerformClick();
        server.DropDownItems["pauseItem"]!.PerformClick();
        server.DropDownItems["pauseItem"]!.Enabled.Should().BeFalse();
        WaitFor(() => icon.State.Kind == ServerStateKind.Paused);

        server.DropDownItems["resumeItem"]!.PerformClick();
        WaitFor(() => icon.State.Kind == ServerStateKind.Running);
    });

    [Fact]
    public void Menu_WhenServerCannotStart_ReturnsToStopped() => RunInSta(() =>
    {
        var folder = Directory.CreateTempSubdirectory("pineshell-tray-");
        try
        {
            using var icon = CreateIcon(new DataDirectory(folder.FullName));
            icon.Show();
            WaitFor(() => icon.State.Kind == ServerStateKind.Stopped);
            var start = ((ToolStripMenuItem)icon.Menu.Items["serverMenu"]!).DropDownItems["startItem"]!;

            start.PerformClick();
            WaitFor(() => start.Enabled);

            icon.State.Kind.Should().Be(ServerStateKind.Stopped);
        }
        finally
        {
            folder.Delete(true);
        }
    });

    [Theory]
    [InlineData("claudeItem", "claude")]
    [InlineData("codexItem", "codex")]
    public void ClientMenu_ConfigureAndUnconfigure_ChangeSettings(string name, string client) => RunInSta(() =>
    {
        _profile.CreateSubdirectory($".{client}");
        using var icon = CreateIcon(fixture.Data);
        var item = ClientItem(icon, name);
        var asked = 0;
        var answer = ClientAction.None;
        icon.AskClientAction = _ =>
        {
            asked++;
            return answer;
        };

        Click(item);
        Clients().IsConfigured(client).Should().BeTrue();
        asked.Should().Be(0);

        Click(item);
        Clients().IsConfigured(client).Should().BeTrue();
        asked.Should().Be(1);

        answer = ClientAction.Unconfigure;
        Click(item);
        Clients().IsConfigured(client).Should().BeFalse();
        asked.Should().Be(2);
    });

    [Fact]
    public void ClientMenu_WhenClientIsNotInstalled_CreatesNothing() => RunInSta(() =>
    {
        using var icon = CreateIcon(fixture.Data);

        Click(ClientItem(icon, "claudeItem"));

        _profile.GetFileSystemInfos().Should().BeEmpty();
    });

    [Fact]
    public void ClientMenu_WhenOpened_ChecksOnlyConfiguredClients() => RunInSta(() =>
    {
        _profile.CreateSubdirectory(".claude");
        _profile.CreateSubdirectory(".codex");
        File.WriteAllText(Path.Combine(_profile.FullName, ".codex", "config.toml"), "[");
        Clients().Configure("claude", 45490, "token");
        using var icon = CreateIcon(fixture.Data);

        icon.Menu.Show(Point.Empty);
        icon.Menu.Close();

        ((ToolStripMenuItem)ClientItem(icon, "claudeItem")).Checked.Should().BeTrue();
        ((ToolStripMenuItem)ClientItem(icon, "codexItem")).Checked.Should().BeFalse();
    });

    [Theory]
    [InlineData("client_not_found")]
    [InlineData("invalid_client_config")]
    [InlineData("unsupported_client_config")]
    [InlineData("client_config_busy")]
    public void ClientErrors_HaveMessages(string code)
    {
        var resources = new System.Resources.ResourceManager("PineShell.Viewer.Strings", typeof(TrayIcon).Assembly);

        resources.GetString($"Error_{code}").Should().Contain("{0}");
    }

    [Fact]
    public void SessionList_Title_EndsWithVersion() => RunInSta(() =>
    {
        using var form = new MainForm(new SqliteLogReader(fixture.Data.DatabasePath));

        form.Text.Should().Be($"PineShell セッション一覧 ver.{typeof(MainForm).Assembly.GetName().Version!.ToString(3)}");
    });

    [Fact]
    public void Images_ForEachState_Differ()
    {
        var images = Enum.GetValues<ServerStateKind>().Select(kind =>
        {
            using var icon = TrayImages.Create(kind, new Size(16, 16));
            using var bitmap = icon.ToBitmap();
            icon.Size.Should().Be(new Size(16, 16));
            return string.Join(',', from x in Enumerable.Range(0, 16) from y in Enumerable.Range(0, 16) select bitmap.GetPixel(x, y).ToArgb());
        });

        images.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void AutoStart_RegisterAndUnregister_CoverServerAndTray()
    {
        var autoStart = new AutoStart(@"C:\Pine Shell", @"D:\data\", _runKey);
        autoStart.IsRegistered.Should().BeFalse();
        autoStart.Unregister();

        autoStart.Register();

        autoStart.IsRegistered.Should().BeTrue();
        using (var key = Registry.CurrentUser.OpenSubKey(_runKey)!)
        {
            key.GetValue("PineShell").Should().Be(@"""C:\Pine Shell\PineShell.Server.exe"" --data-dir ""D:\data""");
            key.GetValue("PineShell.Tray").Should().Be(@"""C:\Pine Shell\PineShell.Viewer.exe"" --tray --data-dir ""D:\data""");
        }

        autoStart.Unregister();
        autoStart.IsRegistered.Should().BeFalse();
        using var empty = Registry.CurrentUser.OpenSubKey(_runKey)!;
        empty.ValueCount.Should().Be(0);
    }

    private ClientRegistration Clients() => new(new ClientRegistrationTests.FakeEnvironment(), _profile.FullName);

    private TrayIcon CreateIcon(DataDirectory data)
    {
        var control = new ServerControl(data, Path.Combine(data.Root, "missing"));
        var updater = new AutoUpdater(
            data, control, new ReleaseSource(data, new Version(1, 0, 0, 0)), new UpdateInstaller(data, data.Root, _runKey), TimeProvider.System);
        return new TrayIcon(control, new AutoStart(data.Root, data.Root, _runKey), updater, data, Clients(), null);
    }

    private static ToolStripItem ClientItem(TrayIcon icon, string name) =>
        ((ToolStripMenuItem)icon.Menu.Items["clientMenu"]!).DropDownItems[name]!;

    private static void Click(ToolStripItem item)
    {
        item.PerformClick();
        WaitFor(() => item.Enabled);
    }

    private static void WaitFor(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!condition())
        {
            (DateTime.UtcNow < deadline).Should().BeTrue("the state should change in time");
            Application.DoEvents();
            Thread.Sleep(20);
        }
    }

    private static void RunInSta(Action action)
    {
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            // DoEventsを抜けても、画面のスレッドへ戻る設定が外れないようにします。
            WindowsFormsSynchronizationContext.AutoInstall = false;
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }
}
