using Microsoft.Extensions.Logging.Abstractions;
using PineShell.Core.Logging;
using PineShell.Core.Protocol;
using PineShell.Infrastructure.Hosting;
using PineShell.Infrastructure.Logs;
using PineShell.Viewer;

namespace PineShell.Integration.Tests;

public sealed class LogTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("pineshell-log-");

    private string DatabasePath => Path.Combine(_folder.FullName, "log.db");

    public void Dispose() => _folder.Delete(true);

    [Fact]
    public async Task Read_WhileCommandRuns_ReturnsOnlyNewSegments()
    {
        await using var store = Open();
        store.SessionOpened("s", "AI", "E:\\a", Start);
        store.CommandStarted("s", "c1", 1, "E:\\a", "one\ntwo", Start);
        store.OutputWritten("c1", [new(OutputStreams.Out, "x")]);
        await store.FlushAsync();
        var feed = new LogFeed(new SqliteLogReader(DatabasePath), "s", 1, failuresOnly: false, showDetails: true);

        var first = feed.Read().Segments;
        var nothing = feed.Read().Segments;
        store.OutputWritten("c1", [new(OutputStreams.Error, "y")]);
        store.CommandCompleted("s", "c1", CommandStates.Completed, 2, "E:\\b", 1500);
        await store.FlushAsync();
        var last = feed.Read().Segments;

        first.Should().Equal(new LogSegment("PS E:\\a> one\n>> two\n", LogTone.Command), new LogSegment("x\n", LogTone.Output));
        nothing.Should().BeEmpty();
        last[0].Should().Be(new LogSegment("y\n", LogTone.Error));
        last[1].Tone.Should().Be(LogTone.Detail);
        new SqliteLogReader(DatabasePath).ReadSessions().Should().ContainSingle(session => session.Cwd == "E:\\b" && session.CommandCount == 1);
    }

    [Fact]
    public async Task Read_WhenFailuresOnly_SkipsSuccessfulCommands()
    {
        await using var store = Open();
        store.SessionOpened("s", "AI", "E:\\", Start);
        AddCommand(store, 1, CommandStates.Completed, 0);
        AddCommand(store, 2, CommandStates.Completed, 1);
        AddCommand(store, 3, CommandStates.TimedOut, null);
        await store.FlushAsync();

        var text = string.Concat(new LogFeed(new SqliteLogReader(DatabasePath), "s", 1, true, false).Read().Segments.Select(segment => segment.Text));

        text.Should().NotContain("cmd1").And.Contain("cmd2").And.Contain("cmd3").And.Contain("タイムアウト");
    }

    [Fact]
    public async Task Open_AfterAbnormalExit_ClosesUnfinishedRecords()
    {
        await using (var store = Open())
        {
            store.SessionOpened("s", "AI", "E:\\", Start);
            store.CommandStarted("s", "c", 1, "E:\\", "x", Start);
        }

        await using (Open())
        {
        }

        var reader = new SqliteLogReader(DatabasePath);
        reader.ReadSessions().Single().State.Should().Be(SessionStates.Closed);
        reader.ReadCommands("s", 1, 10).Single().State.Should().Be(CommandStates.WorkerLost);
    }

    [Fact]
    public async Task Purge_WhenRecordsAreOld_RemovesCommandsOutputAndSession()
    {
        await using var store = Open();
        store.SessionOpened("s", "AI", "E:\\", Start);
        AddCommand(store, 1, CommandStates.Completed, 0);
        store.SessionClosed("s", Start);
        store.Purge(Start.AddDays(1));
        await store.FlushAsync();

        var reader = new SqliteLogReader(DatabasePath);
        reader.ReadSessions().Should().BeEmpty();
        reader.ReadOutput("c1", 0, 10).Should().BeEmpty();
    }

    [Fact]
    public void Create_ForNewFolder_GrantsAccessOnlyToCurrentUser()
    {
        var data = new DataDirectory(Path.Combine(_folder.FullName, "data"));

        data.Create();

        var rules = new DirectoryInfo(data.Root).GetAccessControl().GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier));
        rules.Count.Should().Be(1);
        rules[0]!.IdentityReference.Should().Be(System.Security.Principal.WindowsIdentity.GetCurrent().User);
        data.LoadOptions().Port.Should().Be(45490);
        data.LoadToken().Should().HaveLength(64).And.Be(data.ReadToken());
    }

    [Fact]
    public void Create_WhenFolderBelongsToSomethingElse_IsRejected()
    {
        File.WriteAllText(Path.Combine(_folder.FullName, "other.txt"), "x");

        var act = () => new DataDirectory(_folder.FullName).Create();

        act.Should().Throw<InvalidOperationException>();
    }

    private static void AddCommand(SqliteLogStore store, int sequence, string state, int? exitCode)
    {
        store.CommandStarted("s", $"c{sequence}", sequence, "E:\\", $"cmd{sequence}", Start);
        store.OutputWritten($"c{sequence}", [new(OutputStreams.Out, "text")]);
        store.CommandCompleted("s", $"c{sequence}", state, exitCode, "E:\\", 1);
    }

    private SqliteLogStore Open() => new(DatabasePath, TimeProvider.System, NullLogger<SqliteLogStore>.Instance);
}
