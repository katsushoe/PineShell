using Microsoft.Data.Sqlite;

namespace PineShell.Infrastructure.Logs;

/// <summary>ログを読み取り専用で参照します。</summary>
public sealed class SqliteLogReader(string path)
{
    /// <summary>ログが作成済みかを示します。</summary>
    public bool Exists => File.Exists(path);

    /// <summary>セッションを新しい順に返します。</summary>
    public IReadOnlyList<SessionRecord> ReadSessions() => Query(
        "SELECT id, client_name, cwd, state, started_at, ended_at, command_count FROM sessions ORDER BY started_at DESC, id",
        reader => new SessionRecord(
            reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
            ToTime(reader.GetInt64(4)), reader.IsDBNull(5) ? null : ToTime(reader.GetInt64(5)), reader.GetInt32(6)));

    /// <summary>指定した番号以降のコマンドを古い順に返します。</summary>
    public IReadOnlyList<CommandRecord> ReadCommands(string sessionId, int fromSequence, int limit) => Query(
        """
        SELECT id, sequence, cwd_before, cwd_after, command, state, exit_code, started_at, duration_ms
        FROM commands WHERE session_id = $session AND sequence >= $from ORDER BY sequence LIMIT $limit
        """,
        reader => new CommandRecord(
            reader.GetString(0), reader.GetInt32(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3),
            reader.GetString(4), reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetInt32(6),
            ToTime(reader.GetInt64(7)), reader.IsDBNull(8) ? null : reader.GetInt64(8)),
        ("$session", sessionId), ("$from", fromSequence), ("$limit", limit));

    /// <summary>指定した行より後の出力を順番に返します。</summary>
    public IReadOnlyList<OutputRecord> ReadOutput(string commandId, long afterId, int limit) => Query(
        "SELECT id, stream, text FROM output_lines WHERE command_id = $command AND id > $after ORDER BY id LIMIT $limit",
        reader => new OutputRecord(reader.GetInt64(0), reader.GetString(1), reader.GetString(2)),
        ("$command", commandId), ("$after", afterId), ("$limit", limit));

    private static DateTimeOffset ToTime(long milliseconds) => DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);

    private List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params (string Name, object Value)[] parameters)
    {
        using var connection = LogDatabase.OpenReader(path);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            rows.Add(map(reader));
        }

        return rows;
    }
}

/// <summary>セッションの記録です。</summary>
public sealed record SessionRecord(
    string Id, string ClientName, string Cwd, string State, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, int CommandCount);

/// <summary>コマンドの記録です。</summary>
public sealed record CommandRecord(
    string Id, int Sequence, string CwdBefore, string? CwdAfter, string Command, string State, int? ExitCode, DateTimeOffset StartedAt, long? DurationMs);

/// <summary>出力行の記録です。</summary>
public sealed record OutputRecord(long Id, string Stream, string Text);
