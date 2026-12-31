using PineShell.Core.Protocol;

namespace PineShell.Core.Logging;

/// <summary>操作記録の書き込み先です。呼び出し側を待たせず、受け取った順に保存します。</summary>
public interface ILogSink
{
    /// <summary>セッションの開始を記録します。</summary>
    void SessionOpened(string sessionId, string clientName, string cwd, DateTimeOffset at);

    /// <summary>セッションの終了を記録します。</summary>
    void SessionClosed(string sessionId, DateTimeOffset at);

    /// <summary>コマンドの開始を記録します。</summary>
    void CommandStarted(string sessionId, string commandId, int sequence, string cwd, string command, DateTimeOffset at);

    /// <summary>出力を記録します。</summary>
    void OutputWritten(string commandId, IReadOnlyList<OutputLine> lines);

    /// <summary>コマンドの終了を記録します。</summary>
    void CommandCompleted(string sessionId, string commandId, string state, int? exitCode, string cwd, long durationMs);
}

/// <summary>セッションの状態です。</summary>
public static class SessionStates
{
    /// <summary>コマンドを待っています。</summary>
    public const string Idle = "idle";

    /// <summary>コマンドを実行しています。</summary>
    public const string Running = "running";

    /// <summary>終了しました。</summary>
    public const string Closed = "closed";
}

/// <summary>コマンドの状態です。</summary>
public static class CommandStates
{
    /// <summary>実行中です。</summary>
    public const string Running = "running";

    /// <summary>最後まで実行しました。成否は終了コードで判断します。</summary>
    public const string Completed = "completed";

    /// <summary>時間切れで中止しました。</summary>
    public const string TimedOut = "timed_out";

    /// <summary>依頼により中止しました。</summary>
    public const string Cancelled = "cancelled";

    /// <summary>ワーカーが失われました。</summary>
    public const string WorkerLost = "worker_lost";
}
