using PineShell.Core.Logging;

namespace PineShell.Core.Sessions;

/// <summary>実行した、または実行中のコマンドです。</summary>
public sealed class CommandRun
{
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal CommandRun(string id, int sequence, string command, string cwd, TimeSpan timeout, int maxResponseChars)
    {
        Id = id;
        Sequence = sequence;
        Command = command;
        Cwd = cwd;
        Timeout = timeout;
        Output = new OutputBuffer(maxResponseChars);
    }

    /// <summary>識別子です。</summary>
    public string Id { get; }

    /// <summary>セッション内の通し番号です。</summary>
    public int Sequence { get; }

    /// <summary>コマンドです。</summary>
    public string Command { get; }

    /// <summary>タイムアウトです。</summary>
    public TimeSpan Timeout { get; }

    /// <summary>応答用の出力です。</summary>
    public OutputBuffer Output { get; }

    /// <summary>状態です。</summary>
    public string State { get; private set; } = CommandStates.Running;

    /// <summary>終了コードです。中止した場合などは <see langword="null"/> です。</summary>
    public int? ExitCode { get; private set; }

    /// <summary>カレントディレクトリです。終了後は実行後の値です。</summary>
    public string Cwd { get; private set; }

    /// <summary>所要時間です。</summary>
    public long? DurationMs { get; private set; }

    /// <summary>変数などの状態が失われたかを示します。</summary>
    public bool SessionReset { get; private set; }

    /// <summary>終了すると完了するタスクです。</summary>
    public Task Completion => _completion.Task;

    internal TaskCompletionSource CancelRequest { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>中止を依頼します。</summary>
    public void RequestCancel() => CancelRequest.TrySetResult();

    internal void Finish(string state, int? exitCode, string cwd, long durationMs, bool sessionReset)
    {
        State = state;
        ExitCode = exitCode;
        Cwd = cwd;
        DurationMs = durationMs;
        SessionReset = sessionReset;
    }

    internal void SignalCompletion() => _completion.TrySetResult();
}
