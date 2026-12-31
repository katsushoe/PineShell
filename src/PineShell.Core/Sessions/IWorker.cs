using PineShell.Core.Protocol;

namespace PineShell.Core.Sessions;

/// <summary>PowerShellを実行する常駐プロセスです。</summary>
public interface IWorker : IAsyncDisposable
{
    /// <summary>プロセスIDです。</summary>
    int ProcessId { get; }

    /// <summary>プロセスが動作しているかを示します。</summary>
    bool IsAlive { get; }

    /// <summary>開始位置と削除の許可範囲を設定し、実際のカレントディレクトリを返します。</summary>
    Task<string> InitializeAsync(string cwd, IReadOnlyList<string> deleteRoots, CancellationToken cancellationToken);

    /// <summary>コマンドを実行します。プロセスが失われた場合は <see cref="WorkerLostException"/> になります。</summary>
    Task<WorkerResult> RunAsync(string commandId, string command, Action<IReadOnlyList<OutputLine>> onOutput);

    /// <summary>実行中のコマンドの中止を依頼します。</summary>
    Task CancelAsync();
}

/// <summary>ワーカーを起動します。</summary>
public interface IWorkerFactory
{
    /// <summary>起動して準備の完了を待ちます。</summary>
    Task<IWorker> CreateAsync(CancellationToken cancellationToken);
}

/// <summary>コマンドの実行結果です。</summary>
/// <param name="ExitCode">終了コードです。</param>
/// <param name="Cwd">実行後のカレントディレクトリです。</param>
public sealed record WorkerResult(int ExitCode, string Cwd);

/// <summary>ワーカーのプロセスが予期せず終了したことを示します。</summary>
public sealed class WorkerLostException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>利用者へそのまま返せるエラーです。</summary>
/// <param name="code">エラーの種類です。</param>
/// <param name="message">説明です。</param>
public sealed class PineShellException(string code, string message) : Exception(message)
{
    /// <summary>エラーの種類です。</summary>
    public string Code { get; } = code;
}
