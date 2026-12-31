using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using PineShell.Core.Configuration;
using PineShell.Core.Logging;
using PineShell.Core.Security;

namespace PineShell.Core.Sessions;

/// <summary>セッションの開始、検索、終了を管理します。</summary>
public sealed class SessionManager(
    WorkerPool pool, PineShellOptions options, ILogSink sink, TimeProvider time, ILogger<SessionManager> logger) : IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, ShellSession> _sessions = new(StringComparer.Ordinal);
    private int _reserved;

    /// <summary>新しいコマンドの受け付けを止めているかを示します。</summary>
    public bool IsPaused { get; set; }

    /// <summary>開いているセッションです。</summary>
    public IReadOnlyList<ShellSession> Sessions => [.. _sessions.Values.OrderBy(session => session.StartedAt)];

    /// <summary>セッションを開始します。</summary>
    public async Task<ShellSession> OpenAsync(string clientName, string cwd, CancellationToken cancellationToken)
    {
        ThrowIfPaused();
        if (string.IsNullOrWhiteSpace(clientName) || clientName.Length > 100)
        {
            throw new PineShellException("invalid_argument", "client_name must be 1 to 100 characters.");
        }

        if (!Path.IsPathFullyQualified(cwd) || !Directory.Exists(cwd))
        {
            throw new PineShellException("invalid_argument", $"cwd must be an existing absolute folder: {cwd}");
        }

        if (Interlocked.Increment(ref _reserved) > options.MaxSessions)
        {
            Interlocked.Decrement(ref _reserved);
            throw new PineShellException("too_many_sessions", $"The limit of {options.MaxSessions} sessions was reached. Close an unused session.");
        }

        IWorker? worker = null;
        try
        {
            worker = await pool.TakeAsync(cancellationToken).ConfigureAwait(false);
            var actual = await worker.InitializeAsync(cwd, options.DeleteRoots, cancellationToken).ConfigureAwait(false);
            var session = new ShellSession(Guid.NewGuid().ToString("N"), clientName.Trim(), actual, worker, pool, options, sink, time, logger);
            sink.SessionOpened(session.Id, SecretRedactor.RedactText(session.ClientName), actual, session.StartedAt);
            _sessions[session.Id] = session;
            return session;
        }
        catch
        {
            Interlocked.Decrement(ref _reserved);
            if (worker is not null)
            {
                await worker.DisposeAsync().ConfigureAwait(false);
            }

            throw;
        }
    }

    /// <summary>コマンドの実行を始めます。</summary>
    public CommandRun Start(string sessionId, string command, int? timeoutSeconds)
    {
        ThrowIfPaused();
        if (string.IsNullOrWhiteSpace(command))
        {
            throw new PineShellException("invalid_argument", "command must not be empty.");
        }

        var seconds = timeoutSeconds ?? options.DefaultTimeoutSeconds;
        if (seconds < 1 || seconds > options.MaxTimeoutSeconds)
        {
            throw new PineShellException("invalid_argument", $"timeout_seconds must be between 1 and {options.MaxTimeoutSeconds}.");
        }

        return Get(sessionId).Start(command, TimeSpan.FromSeconds(seconds));
    }

    /// <summary>セッションを返します。</summary>
    public ShellSession Get(string sessionId) => _sessions.TryGetValue(sessionId, out var session)
        ? session
        : throw new PineShellException("session_not_found", "The session was not found. Open a new session with shell_open.");

    /// <summary>セッションを終了します。</summary>
    public async Task CloseAsync(string sessionId)
    {
        if (!_sessions.TryRemove(sessionId, out var session))
        {
            throw new PineShellException("session_not_found", "The session was not found.");
        }

        Interlocked.Decrement(ref _reserved);
        await session.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>操作のないセッションを終了し、その数を返します。</summary>
    public async Task<int> CloseIdleAsync()
    {
        var limit = time.GetUtcNow() - TimeSpan.FromMinutes(options.IdleTimeoutMinutes);
        var count = 0;
        foreach (var session in _sessions.Values)
        {
            if (session.State == SessionStates.Idle && session.LastActivityAt < limit && _sessions.TryRemove(session.Id, out _))
            {
                Interlocked.Decrement(ref _reserved);
                await session.DisposeAsync().ConfigureAwait(false);
                count++;
            }
        }

        return count;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        foreach (var id in _sessions.Keys)
        {
            if (_sessions.TryRemove(id, out var session))
            {
                await session.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private void ThrowIfPaused()
    {
        if (IsPaused)
        {
            throw new PineShellException("paused", "PineShell is paused. Ask the user to run 'pineshell resume'.");
        }
    }
}
