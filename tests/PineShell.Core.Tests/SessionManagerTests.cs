using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using PineShell.Core.Configuration;
using PineShell.Core.Logging;
using PineShell.Core.Protocol;
using PineShell.Core.Sessions;

namespace PineShell.Core.Tests;

public sealed class SessionManagerTests
{
    private readonly FakeFactory _factory = new();
    private readonly FakeSink _sink = new();
    private readonly PineShellOptions _options = new() { MaxSessions = 2 };

    [Fact]
    public async Task Start_WhenCommandCompletes_UpdatesFolderAndLog()
    {
        await using var manager = Create();
        var session = await OpenAsync(manager);

        var run = manager.Start(session.Id, "cd", null);
        _factory.Workers[0].Finish(3, "X:\\new");
        await run.Completion;

        run.State.Should().Be(CommandStates.Completed);
        run.ExitCode.Should().Be(3);
        session.Cwd.Should().Be("X:\\new");
        _sink.Events.Should().Equal("opened", "started cd", "completed completed 3");
    }

    [Fact]
    public async Task Start_WhenPreviousCommandIsRunning_IsRejected()
    {
        await using var manager = Create();
        var session = await OpenAsync(manager);
        manager.Start(session.Id, "first", null);

        var act = () => manager.Start(session.Id, "second", null);

        act.Should().Throw<PineShellException>().Which.Code.Should().Be("session_busy");
    }

    [Fact]
    public async Task Start_WhenTimeoutPasses_CancelsAndKeepsWorker()
    {
        await using var manager = Create();
        var session = await OpenAsync(manager);
        _factory.Workers[0].FinishOnCancel = true;

        var run = manager.Start(session.Id, "slow", 1);
        await run.Completion;

        run.State.Should().Be(CommandStates.TimedOut);
        run.ExitCode.Should().BeNull();
        run.SessionReset.Should().BeFalse();
    }

    [Fact]
    public async Task Start_WhenWorkerIsLost_NextCommandUsesNewWorker()
    {
        await using var manager = Create();
        var session = await OpenAsync(manager);

        var run = manager.Start(session.Id, "crash", null);
        _factory.Workers[0].Lose();
        await run.Completion;
        var next = manager.Start(session.Id, "next", null);
        await _factory.WaitForAsync(2);
        _factory.Workers[1].Finish(0, session.Cwd);
        await next.Completion;

        run.State.Should().Be(CommandStates.WorkerLost);
        run.SessionReset.Should().BeTrue();
        next.ExitCode.Should().Be(0);
        _factory.Workers[0].Disposed.Should().BeTrue();
    }

    [Fact]
    public async Task RequestCancel_WhenRunning_ReportsCancelled()
    {
        await using var manager = Create();
        var session = await OpenAsync(manager);
        _factory.Workers[0].FinishOnCancel = true;

        var run = manager.Start(session.Id, "slow", null);
        run.RequestCancel();
        await run.Completion;

        run.State.Should().Be(CommandStates.Cancelled);
    }

    [Fact]
    public async Task OpenAsync_WhenLimitIsReached_IsRejectedUntilOneIsClosed()
    {
        await using var manager = Create();
        var first = await OpenAsync(manager);
        await OpenAsync(manager);

        var act = () => OpenAsync(manager);
        (await act.Should().ThrowAsync<PineShellException>()).Which.Code.Should().Be("too_many_sessions");
        await manager.CloseAsync(first.Id);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task OpenAsync_WhenPausedOrFolderIsMissing_IsRejected()
    {
        await using var manager = Create();

        var missing = () => manager.OpenAsync("test", "X:\\missing-folder", CancellationToken.None);
        (await missing.Should().ThrowAsync<PineShellException>()).Which.Code.Should().Be("invalid_argument");
        manager.IsPaused = true;

        var paused = () => OpenAsync(manager);
        (await paused.Should().ThrowAsync<PineShellException>()).Which.Code.Should().Be("paused");
    }

    [Fact]
    public async Task TakeAsync_WhenSpareFailed_StartsAnotherWorker()
    {
        _factory.FailuresLeft = 1;
        await using var pool = new WorkerPool(_factory, 1, NullLogger<WorkerPool>.Instance);
        pool.Fill();

        var worker = await pool.TakeAsync(CancellationToken.None);

        worker.IsAlive.Should().BeTrue();
    }

    private static Task<ShellSession> OpenAsync(SessionManager manager) => manager.OpenAsync("test", Path.GetTempPath(), CancellationToken.None);

    private SessionManager Create() => new(
        new WorkerPool(_factory, 0, NullLogger<WorkerPool>.Instance), _options, _sink, TimeProvider.System, NullLogger<SessionManager>.Instance);

    private sealed class FakeFactory : IWorkerFactory
    {
        public List<FakeWorker> Workers { get; } = [];

        public int FailuresLeft { get; set; }

        public Task<IWorker> CreateAsync(CancellationToken cancellationToken)
        {
            if (FailuresLeft-- > 0)
            {
                throw new WorkerLostException("failed");
            }

            var worker = new FakeWorker();
            Workers.Add(worker);
            return Task.FromResult<IWorker>(worker);
        }

        public async Task WaitForAsync(int count)
        {
            while (Workers.Count < count)
            {
                await Task.Delay(5);
            }
        }
    }

    private sealed class FakeWorker : IWorker
    {
        private readonly TaskCompletionSource<WorkerResult> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int ProcessId => 1;

        public bool IsAlive => !Disposed;

        public bool Disposed { get; private set; }

        public bool FinishOnCancel { get; set; }

        public Task<string> InitializeAsync(string cwd, IReadOnlyList<string> deleteRoots, CancellationToken cancellationToken) => Task.FromResult(cwd);

        public Task<WorkerResult> RunAsync(string commandId, string command, Action<IReadOnlyList<OutputLine>> onOutput) => _result.Task;

        public Task CancelAsync()
        {
            if (FinishOnCancel)
            {
                Finish(1, "X:\\");
            }

            return Task.CompletedTask;
        }

        public void Finish(int exitCode, string cwd) => _result.TrySetResult(new WorkerResult(exitCode, cwd));

        public void Lose() => _result.TrySetException(new WorkerLostException("lost"));

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            Lose();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeSink : ILogSink
    {
        public ConcurrentQueue<string> Events { get; } = [];

        public void SessionOpened(string sessionId, string clientName, string cwd, DateTimeOffset at) => Events.Enqueue("opened");

        public void SessionClosed(string sessionId, DateTimeOffset at) => Events.Enqueue("closed");

        public void CommandStarted(string sessionId, string commandId, int sequence, string cwd, string command, DateTimeOffset at) =>
            Events.Enqueue("started " + command);

        public void OutputWritten(string commandId, IReadOnlyList<OutputLine> lines) => Events.Enqueue("output");

        public void CommandCompleted(string sessionId, string commandId, string state, int? exitCode, string cwd, long durationMs) =>
            Events.Enqueue($"completed {state} {exitCode}");
    }
}
