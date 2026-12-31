using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using Microsoft.Extensions.Logging;
using PineShell.Core.Protocol;
using PineShell.Core.Sessions;

namespace PineShell.Infrastructure.Workers;

/// <summary><c>pwsh</c> の中で <c>PineShell.Worker.dll</c> を動かし、名前付きパイプで操作します。</summary>
public sealed class WorkerProcess : IWorker
{
    private const int UnsupportedVersion = 64;
    private const int DiagnosticStackBytes = 256 * 1024;
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan InitializeTimeout = TimeSpan.FromSeconds(30);
    private readonly Process _process;
    private readonly KillOnCloseJob _job;
    private readonly NamedPipeServerStream _pipe;
    private readonly MessageChannel _channel;
    private readonly ILogger _logger;
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<WorkerMessage> _initialized = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Lock _lock = new();
    private ActiveRun? _active;
    private bool _lost;
    private int _disposed;

    private WorkerProcess(Process process, KillOnCloseJob job, NamedPipeServerStream pipe, ILogger logger)
    {
        _process = process;
        _job = job;
        _pipe = pipe;
        _logger = logger;
        _channel = new MessageChannel(pipe);
        ProcessId = process.Id;
    }

    /// <inheritdoc />
    public int ProcessId { get; }

    /// <inheritdoc />
    public bool IsAlive
    {
        get
        {
            lock (_lock)
            {
                return !_lost;
            }
        }
    }

    /// <summary>起動し、準備の完了を待ちます。</summary>
    /// <param name="powerShell"><c>pwsh.exe</c> のパスです。</param>
    /// <param name="workerPath"><c>PineShell.Worker.dll</c> のパスです。</param>
    /// <param name="logger">ログの出力先です。</param>
    /// <param name="cancellationToken">起動の中止に使います。</param>
    public static async Task<WorkerProcess> StartAsync(
        string powerShell, string workerPath, ILogger logger, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(StartTimeout);
        var pipeName = $"PineShell.{Guid.NewGuid():N}";
        var pipe = new NamedPipeServerStream(
            pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        KillOnCloseJob? job = null;
        WorkerProcess? worker = null;
        try
        {
            job = new KillOnCloseJob();
            var process = Launch(powerShell, workerPath, pipeName, job, logger);
            worker = new WorkerProcess(process, job, pipe, logger);
            var connection = pipe.WaitForConnectionAsync(timeout.Token);
            if (await Task.WhenAny(connection, process.WaitForExitAsync(timeout.Token)).ConfigureAwait(false) != connection)
            {
                timeout.Token.ThrowIfCancellationRequested();
                throw new WorkerLostException(process.ExitCode == UnsupportedVersion
                    ? $"PowerShell 7.6 or later is required. Update PowerShell or set pwsh_path in config.json: {powerShell}"
                    : $"The worker exited during startup with code {process.ExitCode}.");
            }

            await connection.ConfigureAwait(false);
            _ = Task.Run(worker.ReceiveAsync, CancellationToken.None);
            await worker._ready.Task.WaitAsync(timeout.Token).ConfigureAwait(false);
            return worker;
        }
        catch (Exception exception)
        {
            if (worker is not null)
            {
                await worker.DisposeAsync().ConfigureAwait(false);
            }
            else
            {
                job?.Dispose();
                await pipe.DisposeAsync().ConfigureAwait(false);
            }

            if (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                throw new WorkerLostException("The worker did not start in time.", exception);
            }

            throw;
        }
    }

    /// <inheritdoc />
    public async Task<string> InitializeAsync(string cwd, IReadOnlyList<string> deleteRoots, CancellationToken cancellationToken)
    {
        await _channel.SendAsync(
            new WorkerMessage { Type = WorkerMessageTypes.Initialize, Cwd = cwd, DeleteRoots = deleteRoots }, cancellationToken).ConfigureAwait(false);
        var reply = await _initialized.Task.WaitAsync(InitializeTimeout, cancellationToken).ConfigureAwait(false);
        return reply.Error is null ? reply.Cwd ?? cwd : throw new PineShellException("invalid_argument", reply.Error);
    }

    /// <inheritdoc />
    public async Task<WorkerResult> RunAsync(string commandId, string command, Action<IReadOnlyList<OutputLine>> onOutput)
    {
        var run = new ActiveRun(commandId, onOutput);
        lock (_lock)
        {
            if (_lost)
            {
                throw new WorkerLostException("The worker has exited.");
            }

            _active = run;
        }

        try
        {
            await _channel.SendAsync(new WorkerMessage { Type = WorkerMessageTypes.Run, Id = commandId, Command = command }).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            throw new WorkerLostException("The worker connection was lost.", exception);
        }

        return await run.Completion.Task.ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task CancelAsync()
    {
        try
        {
            await _channel.SendAsync(new WorkerMessage { Type = WorkerMessageTypes.Cancel }).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            throw new WorkerLostException("The worker connection was lost.", exception);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _job.Dispose();
        await _pipe.DisposeAsync().ConfigureAwait(false);
        MarkLost(null);
        _process.Dispose();
    }

    private static Process Launch(string powerShell, string workerPath, string pipeName, KillOnCloseJob job, ILogger logger)
    {
        var info = new ProcessStartInfo(powerShell)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(workerPath),
        };
        foreach (var argument in (string[])["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", CreateBootstrap(workerPath, pipeName)])
        {
            info.ArgumentList.Add(argument);
        }

        var process = Start(info);
        try
        {
            job.Add(process.SafeHandle);
        }
        catch
        {
            process.Kill();
            process.Dispose();
            throw;
        }

        // 入力を閉じ、入力待ちの外部コマンドが止まり続けないようにします。
        process.StandardInput.Close();
        ReadDiagnostics(process.StandardOutput, "output", logger);
        ReadDiagnostics(process.StandardError, "error", logger);
        return process;
    }

    // このパイプは同期の読み取りしかできず、BeginOutputReadLineを使うと、ワーカーが終わるまでスレッドプールをふさぎます。
    // サーバ全体の応答が止まらないよう、専用のスレッドで読みます。
    private static void ReadDiagnostics(StreamReader reader, string name, ILogger logger)
    {
        var thread = new Thread(Read, DiagnosticStackBytes) { IsBackground = true, Name = $"Worker {name}" };
        thread.Start();

        void Read()
        {
            try
            {
                using (reader)
                {
                    while (reader.ReadLine() is { } line)
                    {
                        LogDiagnostic(logger, line);
                    }
                }
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "The worker diagnostics could not be read");
            }
        }
    }

    // 古い版でも構文エラーにならない書き方で、版を確かめてから読み込みます。
    private static string CreateBootstrap(string workerPath, string pipeName) =>
        $"$v = $PSVersionTable.PSVersion; if ($v.Major -lt 7 -or ($v.Major -eq 7 -and $v.Minor -lt 6)) {{ exit {UnsupportedVersion} }}; " +
        $"$null = [Reflection.Assembly]::LoadFrom('{workerPath.Replace("'", "''", StringComparison.Ordinal)}'); " +
        $"exit [PineShell.Worker.WorkerEntry]::Run('{pipeName}')";

    private static Process Start(ProcessStartInfo info)
    {
        try
        {
            return Process.Start(info) ?? throw new WorkerLostException("The worker could not be started.");
        }
        catch (Win32Exception exception)
        {
            throw new WorkerLostException($"PowerShell could not be started: {info.FileName}: {exception.Message}", exception);
        }
    }

    private static void LogDiagnostic(ILogger logger, string? line)
    {
        if (!string.IsNullOrEmpty(line))
        {
            logger.LogWarning("Worker diagnostic: {Line}", Core.Security.SecretRedactor.RedactText(line));
        }
    }

    private async Task ReceiveAsync()
    {
        Exception? reason = null;
        try
        {
            while (await _channel.ReceiveAsync().ConfigureAwait(false) is { } message)
            {
                Handle(message);
            }
        }
        catch (Exception exception)
        {
            reason = exception;
            if (Volatile.Read(ref _disposed) == 0)
            {
                _logger.LogWarning(exception, "The connection to worker {ProcessId} failed", ProcessId);
            }
        }

        MarkLost(reason);
    }

    private void Handle(WorkerMessage message)
    {
        switch (message.Type)
        {
            case WorkerMessageTypes.Ready:
                _ready.TrySetResult();
                break;
            case WorkerMessageTypes.Initialized:
                _initialized.TrySetResult(message);
                break;
            case WorkerMessageTypes.Output:
                FindActive(message.Id)?.OnOutput(message.Lines ?? []);
                break;
            case WorkerMessageTypes.Completed:
                FindActive(message.Id)?.Completion.TrySetResult(new WorkerResult(message.ExitCode ?? 1, message.Cwd ?? string.Empty));
                break;
        }
    }

    private ActiveRun? FindActive(string? id)
    {
        lock (_lock)
        {
            return _active?.Id == id ? _active : null;
        }
    }

    private void MarkLost(Exception? reason)
    {
        ActiveRun? active;
        lock (_lock)
        {
            _lost = true;
            active = _active;
        }

        var exception = new WorkerLostException("The worker exited unexpectedly.", reason);
        _ready.TrySetException(exception);
        _initialized.TrySetException(exception);
        active?.Completion.TrySetException(exception);

        // 待つ相手がいない場合に、未処理の例外として報告されるのを防ぎます。
        _ = _ready.Task.Exception;
        _ = _initialized.Task.Exception;
        _ = active?.Completion.Task.Exception;
    }

    private sealed record ActiveRun(string Id, Action<IReadOnlyList<OutputLine>> OnOutput)
    {
        public TaskCompletionSource<WorkerResult> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}

/// <summary><see cref="WorkerProcess"/> を作成します。</summary>
/// <param name="powerShell"><c>pwsh.exe</c> のパスです。<see langword="null"/> の場合は、起動のたびに探します。</param>
/// <param name="workerPath"><c>PineShell.Worker.dll</c> のパスです。</param>
/// <param name="logger">ログの出力先です。</param>
public sealed class WorkerProcessFactory(string? powerShell, string workerPath, ILogger<WorkerProcessFactory> logger) : IWorkerFactory
{
    /// <inheritdoc />
    public async Task<IWorker> CreateAsync(CancellationToken cancellationToken) =>
        await WorkerProcess.StartAsync(
            powerShell ?? PowerShellLocator.Find() ?? throw new WorkerLostException(
                "PowerShell 7 was not found. Install PowerShell 7.6 or later, or set pwsh_path in config.json."),
            workerPath, logger, cancellationToken).ConfigureAwait(false);
}
