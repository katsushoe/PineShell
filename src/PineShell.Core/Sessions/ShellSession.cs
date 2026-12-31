using System.Diagnostics;
using Microsoft.Extensions.Logging;
using PineShell.Core.Configuration;
using PineShell.Core.Logging;
using PineShell.Core.Security;

namespace PineShell.Core.Sessions;

/// <summary>1つのAIセッションに対応する実行環境です。</summary>
public sealed class ShellSession : IAsyncDisposable
{
    private const int KeptRuns = 20;
    private static readonly TimeSpan CancelGrace = TimeSpan.FromSeconds(5);
    private readonly Lock _lock = new();
    private readonly List<CommandRun> _runs = [];
    private readonly WorkerPool _pool;
    private readonly PineShellOptions _options;
    private readonly ILogSink _sink;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private IWorker? _worker;
    private CommandRun? _current;
    private int _sequence;
    private bool _closed;

    internal ShellSession(
        string id, string clientName, string cwd, IWorker worker, WorkerPool pool,
        PineShellOptions options, ILogSink sink, TimeProvider time, ILogger logger)
    {
        Id = id;
        ClientName = clientName;
        Cwd = cwd;
        _worker = worker;
        _pool = pool;
        _options = options;
        _sink = sink;
        _time = time;
        _logger = logger;
        StartedAt = LastActivityAt = time.GetUtcNow();
    }

    /// <summary>識別子です。</summary>
    public string Id { get; }

    /// <summary>AIの名前です。</summary>
    public string ClientName { get; }

    /// <summary>カレントディレクトリです。</summary>
    public string Cwd { get; private set; }

    /// <summary>開始時刻です。</summary>
    public DateTimeOffset StartedAt { get; }

    /// <summary>最後に操作した時刻です。</summary>
    public DateTimeOffset LastActivityAt { get; private set; }

    /// <summary>実行したコマンドの数です。</summary>
    public int CommandCount => Volatile.Read(ref _sequence);

    /// <summary>状態です。</summary>
    public string State
    {
        get
        {
            lock (_lock)
            {
                return _closed ? SessionStates.Closed : _current is null ? SessionStates.Idle : SessionStates.Running;
            }
        }
    }

    /// <summary>コマンドの実行を始めます。前のコマンドが実行中の場合は拒否します。</summary>
    public CommandRun Start(string command, TimeSpan timeout)
    {
        CommandRun run;
        lock (_lock)
        {
            ThrowIfClosed();
            if (_current is not null)
            {
                throw new PineShellException("session_busy", $"Command {_current.Id} is still running in this session. Wait for it, cancel it, or open another session.");
            }

            run = new CommandRun(Guid.NewGuid().ToString("N"), ++_sequence, command, Cwd, timeout, _options.MaxResponseChars);
            _current = run;
            _runs.Add(run);
            if (_runs.Count > KeptRuns)
            {
                _runs.RemoveAt(0);
            }

            LastActivityAt = _time.GetUtcNow();
        }

        _sink.CommandStarted(Id, run.Id, run.Sequence, Cwd, SecretRedactor.RedactText(command), _time.GetUtcNow());
        _ = Task.Run(() => ExecuteAsync(run));
        return run;
    }

    /// <summary>コマンドを探します。省略時は最後のコマンドを返します。</summary>
    public CommandRun Find(string? commandId)
    {
        lock (_lock)
        {
            ThrowIfClosed();
            LastActivityAt = _time.GetUtcNow();
            return (commandId is null ? _runs.LastOrDefault() : _runs.Find(run => run.Id == commandId))
                ?? throw new PineShellException("command_not_found", "The command was not found in this session.");
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        CommandRun? run;
        IWorker? worker;
        lock (_lock)
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            run = _current;
            worker = _worker;
            _worker = null;
        }

        run?.CancelRequest.TrySetResult();
        if (worker is not null)
        {
            await worker.DisposeAsync().ConfigureAwait(false);
        }

        if (run is not null)
        {
            await run.Completion.ConfigureAwait(false);
        }

        _sink.SessionClosed(Id, _time.GetUtcNow());
    }

    private async Task ExecuteAsync(CommandRun run)
    {
        var started = Stopwatch.GetTimestamp();
        var state = CommandStates.WorkerLost;
        WorkerResult? result = null;
        var reset = false;
        try
        {
            var worker = _worker ?? await ReplaceWorkerAsync().ConfigureAwait(false);
            (state, result) = await RunOnWorkerAsync(worker, run).ConfigureAwait(false);
            reset = result is null;
        }
        catch (Exception exception)
        {
            reset = true;
            _logger.LogError(exception, "Command {CommandId} failed in session {SessionId}", run.Id, Id);
            run.Output.Add([new(Protocol.OutputStreams.Error, "PineShell could not run the command: " + exception.Message)]);
        }

        if (reset)
        {
            await DiscardWorkerAsync().ConfigureAwait(false);
        }

        var cwd = result?.Cwd ?? Cwd;
        var elapsed = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        var exitCode = state == CommandStates.Completed ? result?.ExitCode : null;
        run.Finish(state, exitCode, cwd, elapsed, reset);
        _sink.CommandCompleted(Id, run.Id, state, exitCode, cwd, elapsed);
        lock (_lock)
        {
            Cwd = cwd;
            _current = null;
            LastActivityAt = _time.GetUtcNow();
        }

        run.SignalCompletion();
    }

    // 結果がnullの場合、ワーカーは応答しないため作り直しが必要です。
    private async Task<(string State, WorkerResult? Result)> RunOnWorkerAsync(IWorker worker, CommandRun run)
    {
        var log = new CommandLogger(_sink, run.Id, _options.MaxLogChars);
        var execution = worker.RunAsync(run.Id, run.Command, lines =>
        {
            run.Output.Add(lines);
            log.Write(lines);
        });
        using var timer = new CancellationTokenSource();
        var timeout = Task.Delay(run.Timeout, _time, timer.Token);
        var first = await Task.WhenAny(execution, timeout, run.CancelRequest.Task).ConfigureAwait(false);
        await timer.CancelAsync().ConfigureAwait(false);
        var state = CommandStates.Completed;
        try
        {
            if (first != execution)
            {
                state = first == timeout ? CommandStates.TimedOut : CommandStates.Cancelled;
                await worker.CancelAsync().ConfigureAwait(false);
                await execution.WaitAsync(CancelGrace, _time).ConfigureAwait(false);
            }

            return (state, await execution.ConfigureAwait(false));
        }
        catch (TimeoutException)
        {
            _ = execution.ContinueWith(task => task.Exception, TaskContinuationOptions.OnlyOnFaulted);
            return (state, null);
        }
        catch (WorkerLostException exception)
        {
            _logger.LogWarning(exception, "The worker of session {SessionId} exited", Id);
            return (state == CommandStates.Completed ? CommandStates.WorkerLost : state, null);
        }
    }

    private async Task<IWorker> ReplaceWorkerAsync()
    {
        var worker = await _pool.TakeAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            await worker.InitializeAsync(Cwd, _options.DeleteRoots, CancellationToken.None).ConfigureAwait(false);
            lock (_lock)
            {
                ThrowIfClosed();
                _worker = worker;
            }

            return worker;
        }
        catch
        {
            await worker.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task DiscardWorkerAsync()
    {
        IWorker? worker;
        lock (_lock)
        {
            worker = _worker;
            _worker = null;
        }

        if (worker is not null)
        {
            await worker.DisposeAsync().ConfigureAwait(false);
        }
    }

    private void ThrowIfClosed()
    {
        if (_closed)
        {
            throw new PineShellException("session_not_found", "The session is closed. Open a new session with shell_open.");
        }
    }
}
