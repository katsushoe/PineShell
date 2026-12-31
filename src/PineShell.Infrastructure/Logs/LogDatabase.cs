using Microsoft.Data.Sqlite;

namespace PineShell.Infrastructure.Logs;

/// <summary>ログのデータベースを開きます。</summary>
internal static class LogDatabase
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS sessions (
            id TEXT PRIMARY KEY,
            client_name TEXT NOT NULL,
            cwd TEXT NOT NULL,
            state TEXT NOT NULL,
            started_at INTEGER NOT NULL,
            ended_at INTEGER,
            command_count INTEGER NOT NULL DEFAULT 0
        );
        CREATE TABLE IF NOT EXISTS commands (
            id TEXT PRIMARY KEY,
            session_id TEXT NOT NULL REFERENCES sessions(id) ON DELETE CASCADE,
            sequence INTEGER NOT NULL,
            cwd_before TEXT NOT NULL,
            cwd_after TEXT,
            command TEXT NOT NULL,
            state TEXT NOT NULL,
            exit_code INTEGER,
            started_at INTEGER NOT NULL,
            duration_ms INTEGER
        );
        CREATE UNIQUE INDEX IF NOT EXISTS ix_commands_session ON commands(session_id, sequence);
        CREATE INDEX IF NOT EXISTS ix_commands_started ON commands(started_at);
        CREATE TABLE IF NOT EXISTS output_lines (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            command_id TEXT NOT NULL REFERENCES commands(id) ON DELETE CASCADE,
            stream TEXT NOT NULL,
            text TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_output_command ON output_lines(command_id, id);
        """;

    public static SqliteConnection OpenWriter(string path)
    {
        var connection = Open(path, SqliteOpenMode.ReadWriteCreate);
        Execute(connection, "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA foreign_keys=ON;");
        Execute(connection, Schema);
        return connection;
    }

    public static SqliteConnection OpenReader(string path) => Open(path, SqliteOpenMode.ReadOnly);

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var builder = new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false, DefaultTimeout = 10 };
        var connection = new SqliteConnection(builder.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
