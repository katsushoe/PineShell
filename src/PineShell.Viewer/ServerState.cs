using System.Text.Json.Nodes;

namespace PineShell.Viewer;

/// <summary>サーバの稼働状態の種類です。</summary>
public enum ServerStateKind
{
    /// <summary>状態を取得できていません。</summary>
    Unknown,

    /// <summary>稼働中です。</summary>
    Running,

    /// <summary>受け付けを一時停止しています。</summary>
    Paused,

    /// <summary>停止しています。</summary>
    Stopped,
}

/// <summary>トレイに示すサーバの状態です。</summary>
/// <param name="Kind">稼働状態です。</param>
/// <param name="Sessions">開いているセッションの数です。</param>
public sealed record ServerState(ServerStateKind Kind, int Sessions = 0)
{
    /// <summary>サーバの応答から作成します。応答がない場合は停止中とします。</summary>
    public static ServerState From(JsonNode? status) => status is null
        ? new ServerState(ServerStateKind.Stopped)
        : new ServerState(
            status["state"]?.GetValue<string>() switch
            {
                "running" => ServerStateKind.Running,
                "paused" => ServerStateKind.Paused,
                _ => ServerStateKind.Unknown,
            },
            status["sessions"]?.GetValue<int>() ?? 0);
}
