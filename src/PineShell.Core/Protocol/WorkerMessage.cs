namespace PineShell.Core.Protocol;

/// <summary>サーバとワーカーが1行1件のJSONで交換するメッセージです。</summary>
public sealed record WorkerMessage
{
    /// <summary>種別です。<see cref="WorkerMessageTypes"/> の値を使います。</summary>
    public required string Type { get; init; }

    /// <summary>コマンドの識別子です。</summary>
    public string? Id { get; init; }

    /// <summary>実行するコマンドです。</summary>
    public string? Command { get; init; }

    /// <summary>カレントディレクトリです。</summary>
    public string? Cwd { get; init; }

    /// <summary>削除を許可するフォルダーです。</summary>
    public IReadOnlyList<string>? DeleteRoots { get; init; }

    /// <summary>出力行です。</summary>
    public IReadOnlyList<OutputLine>? Lines { get; init; }

    /// <summary>終了コードです。</summary>
    public int? ExitCode { get; init; }

    /// <summary>失敗の理由です。</summary>
    public string? Error { get; init; }
}

/// <summary>出力の1行です。</summary>
/// <param name="Stream">出力の種類です。</param>
/// <param name="Text">改行を除いた文字列です。</param>
public sealed record OutputLine(string Stream, string Text);

/// <summary>出力の種類です。</summary>
public static class OutputStreams
{
    /// <summary>通常の出力です。</summary>
    public const string Out = "out";

    /// <summary>エラー出力です。</summary>
    public const string Error = "err";

    /// <summary>警告です。</summary>
    public const string Warning = "warn";
}

/// <summary>メッセージの種別です。</summary>
public static class WorkerMessageTypes
{
    /// <summary>ワーカーの準備が完了しました。</summary>
    public const string Ready = "ready";

    /// <summary>セッションの開始位置と権限を設定します。</summary>
    public const string Initialize = "initialize";

    /// <summary>設定が完了しました。</summary>
    public const string Initialized = "initialized";

    /// <summary>コマンドを実行します。</summary>
    public const string Run = "run";

    /// <summary>実行中のコマンドを中止します。</summary>
    public const string Cancel = "cancel";

    /// <summary>出力です。</summary>
    public const string Output = "output";

    /// <summary>コマンドが終了しました。</summary>
    public const string Completed = "completed";
}
