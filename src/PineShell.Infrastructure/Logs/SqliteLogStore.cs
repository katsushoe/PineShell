using System.Threading.Channels;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using PineShell.Core.Logging;
using PineShell.Core.Protocol;

namespace PineShell.Infrastructure.Logs;

/// <summary>操作記録をSQLiteへ順番に保存します。</summary>
public sealed class SqliteLogStore : ILogSink, IAsyncDisposable
{
    private const int MaxBatch = 500;
    private const int MaxAttempts = 3;
    private readonly Channel<Action<SqliteTransaction>> _queue =
        Channel.CreateUnbounded<Action<SqliteTransaction>>(new UnboundedChannelOptions { SingleReader = true });

    private readonly SqliteConnection _connection;
    private readonly ILogger<SqliteLogStore> _logger;
    private readonly Task _writer;
    private int _failedBatches;

    /// <summary>データベースを開き、前回異常終了した記録を閉じます。</summary>
    public SqliteLogStore(string path, TimeProvider time, ILogger<SqliteLogStore> logger)
    {
        _logger = logger;
        _connection = LogDatabase.OpenWriter(path);
        using (var transaction = _connection.BeginTransaction())
        {
            Execute(transaction, "UPDATE commands SET state = $lost, cwd_after = cwd_before WHERE state = $running",
                ("$lost", CommandStates.WorkerLost), ("$running", CommandStates.Running));
            Execute(transaction, "UPDATE sessions SET state = $closed, ended_at = $at WHERE state <> $closed",
                ("$closed", SessionStates.Closed), ("$at", time.GetUtcNow().ToUnixTimeMilliseconds()));
            transaction.Commit();
        }

        _writer = Task.Run(WriteAsync);
    }

    /// <summary>保存できなかったまとまりの数です。</summary>
    public int FailedBatches => Volatile.Read(ref _failedBatches);

    /// <inheritdoc />
    public void SessionOpened(string sessionId, string clientName, string cwd, DateTimeOffset at) => Enqueue(transaction =>
        Execute(transaction, "INSERT INTO sessions (id, client_name, cwd, state, started_at) VALUES ($id, $client, $cwd, $state, $at)",
            ("$id", sessionId), ("$client", clientName), ("$cwd", cwd), ("$state", SessionStates.Idle), ("$at", at.ToUnixTimeMilliseconds())));

    /// <inheritdoc />
    public void SessionClosed(string sessionId, DateTimeOffset at) => Enqueue(transaction =>
        Execute(transaction, "UPDATE sessions SET state = $state, ended_at = $at WHERE id = $id",
            ("$id", sessionId), ("$state", SessionStates.Closed), ("$at", at.ToUnixTimeMilliseconds())));

    /// <inheritdoc />
    public void CommandStarted(string sessionId, string commandId, int sequence, string cwd, string command, DateTimeOffset at) => Enqueue(transaction =>
    {
        Execute(transaction, """
            INSERT INTO commands (id, session_id, sequence, cwd_before, command, state, started_at)
            VALUES ($id, $session, $sequence, $cwd, $command, $state, $at)
            """,
            ("$id", commandId), ("$session", sessionId), ("$sequence", sequence), ("$cwd", cwd), ("$command", command),
            ("$state", CommandStates.Running), ("$at", at.ToUnixTimeMilliseconds()));
        Execute(transaction, "UPDATE sessions SET state = $state, command_count = $count WHERE id = $id",
            ("$id", sessionId), ("$state", SessionStates.Running), ("$count", sequence));
    });

    /// <inheritdoc />
    public void OutputWritten(string commandId, IReadOnlyList<OutputLine> lines) => Enqueue(transaction =>
    {
        using var command = CreateCommand(transaction, "INSERT INTO output_lines (command_id, stream, text) VALUES ($id, $stream, $text)",
            ("$id", commandId), ("$stream", string.Empty), ("$text", string.Empty));
        foreach (var line in lines)
        {
            command.Parameters["$stream"].Value = line.Stream;
            command.Parameters["$text"].Value = line.Text;
            command.ExecuteNonQuery();
        }
    });

    /// <inheritdoc />
    public void CommandCompleted(string sessionId, string commandId, string state, int? exitCode, string cwd, long durationMs) => Enqueue(transaction =>
    {
        Execute(transaction, "UPDATE commands SET state = $state, exit_code = $exit, cwd_after = $cwd, duration_ms = $duration WHERE id = $id",
            ("$id", commandId), ("$state", state), ("$exit", exitCode), ("$cwd", cwd), ("$duration", durationMs));
        Execute(transaction, "UPDATE sessions SET state = $state, cwd = $cwd WHERE id = $id",
            ("$id", sessionId), ("$state", SessionStates.Idle), ("$cwd", cwd));
    });

    /// <summary>基準時刻より古いコマンドと、空になった終了済みセッションを消します。</summary>
    public void Purge(DateTimeOffset before) => Enqueue(transaction =>
    {
        var limit = before.ToUnixTimeMilliseconds();
        Execute(transaction, "DELETE FROM commands WHERE started_at < $before AND state <> $running", ("$before", limit), ("$running", CommandStates.Running));
        Execute(transaction, """
            DELETE FROM sessions WHERE state = $closed AND ended_at < $before
            AND NOT EXISTS (SELECT 1 FROM commands WHERE session_id = sessions.id)
            """, ("$closed", SessionStates.Closed), ("$before", limit));
    });

    /// <summary>これまでに受け取った記録の保存を待ちます。</summary>
    public Task FlushAsync()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Enqueue(_ => done.TrySetResult());
        return done.Task;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _queue.Writer.TryComplete();
        await _writer.ConfigureAwait(false);
        await _connection.DisposeAsync().ConfigureAwait(false);
    }

    private static void Execute(SqliteTransaction transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = CreateCommand(transaction, sql, parameters);
        command.ExecuteNonQuery();
    }

    private static SqliteCommand CreateCommand(SqliteTransaction transaction, string sql, params (string Name, object? Value)[] parameters)
    {
        var command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }

    private void Enqueue(Action<SqliteTransaction> action)
    {
        if (!_queue.Writer.TryWrite(action))
        {
            _logger.LogWarning("A log entry arrived after the log was closed");
        }
    }

    private async Task WriteAsync()
    {
        var batch = new List<Action<SqliteTransaction>>();
        while (await _queue.Reader.WaitToReadAsync().ConfigureAwait(false))
        {
            batch.Clear();
            while (batch.Count < MaxBatch && _queue.Reader.TryRead(out var action))
            {
                batch.Add(action);
            }

            await SaveAsync(batch).ConfigureAwait(false);
        }
    }

    private async Task SaveAsync(List<Action<SqliteTransaction>> batch)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var transaction = _connection.BeginTransaction();
                batch.ForEach(action => action(transaction));
                transaction.Commit();
                return;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Saving the operation log failed (attempt {Attempt})", attempt);
                if (attempt == MaxAttempts)
                {
                    Interlocked.Increment(ref _failedBatches);
                    return;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt)).ConfigureAwait(false);
            }
        }
    }
}
