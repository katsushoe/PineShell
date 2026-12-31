using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using PineShell.Core.Sessions;

namespace PineShell.Server;

/// <summary>AIへ公開するMCPツールです。</summary>
[McpServerToolType]
public sealed class ShellTools(SessionManager sessions)
{
    private const int DefaultWaitSeconds = 50;
    private const int MaxWaitSeconds = 600;

    /// <summary>サーバの名前とバージョンを返します。</summary>
    [McpServerTool(Name = "get_version", ReadOnly = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("Returns the PineShell server name and version.")]
    public static VersionResult GetVersion() => ServerInfo.Current;

    /// <summary>セッションを開始します。</summary>
    [McpServerTool(Name = "shell_open", ReadOnly = false, Destructive = false, OpenWorld = false, UseStructuredContent = true)]
    [Description("Opens a persistent PowerShell 7 session and returns its session_id. Keep using the same session_id: the current folder, variables, functions and environment variables stay between commands and are not shared with other sessions. Each agent or subagent must open its own session. Close it with shell_close when finished.")]
    public async Task<SessionResult> Open(
        [Description("Name of the AI client shown to the user in the log viewer, for example 'Claude Code' or 'Codex'.")] string client_name,
        [Description("Absolute path of an existing folder to start in.")] string cwd,
        CancellationToken cancellationToken)
    {
        try
        {
            return ToResult(await sessions.OpenAsync(client_name, cwd, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is PineShellException or WorkerLostException)
        {
            throw ToMcp(exception);
        }
    }

    /// <summary>コマンドを実行します。</summary>
    [McpServerTool(Name = "shell_run", ReadOnly = false, Destructive = true, OpenWorld = true, UseStructuredContent = true)]
    [Description("Runs a PowerShell command in the session. If it does not finish within wait_seconds, state is 'running'; call shell_output with the command_id to keep waiting. Only one command runs at a time in a session. Interactive input and full-screen programs are not supported. Deletions are allowed only inside the folders the user configured; use Remove-Item.")]
    public async Task<CommandResult> Run(
        [Description("session_id returned by shell_open.")] string session_id,
        [Description("PowerShell command or script. Multiple lines are allowed.")] string command,
        [Description("The command is stopped after this many seconds. The default is set by the server configuration.")] int? timeout_seconds = null,
        [Description("How long this call waits for completion, 0 to 600. The command keeps running after that.")] int wait_seconds = DefaultWaitSeconds,
        CancellationToken cancellationToken = default)
    {
        CheckWait(wait_seconds);
        return await GuardAsync(() => WaitAsync(sessions.Start(session_id, command, timeout_seconds), wait_seconds, cancellationToken)).ConfigureAwait(false);
    }

    /// <summary>実行中または終了したコマンドの出力を返します。</summary>
    [McpServerTool(Name = "shell_output", ReadOnly = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("Waits for a command and returns its state and all output so far.")]
    public async Task<CommandResult> Output(
        [Description("session_id returned by shell_open.")] string session_id,
        [Description("command_id returned by shell_run. The latest command is used when omitted.")] string? command_id = null,
        [Description("How long this call waits for completion, 0 to 600.")] int wait_seconds = DefaultWaitSeconds,
        CancellationToken cancellationToken = default)
    {
        CheckWait(wait_seconds);
        return await GuardAsync(() => WaitAsync(sessions.Get(session_id).Find(command_id), wait_seconds, cancellationToken)).ConfigureAwait(false);
    }

    /// <summary>コマンドを中止します。</summary>
    [McpServerTool(Name = "shell_cancel", ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("Stops a running command. If it does not stop, its process is terminated and session_reset is true: variables are lost, but the session stays usable in the same folder.")]
    public async Task<CommandResult> Cancel(
        [Description("session_id returned by shell_open.")] string session_id,
        [Description("command_id returned by shell_run. The latest command is used when omitted.")] string? command_id = null,
        CancellationToken cancellationToken = default) => await GuardAsync(() =>
        {
            var run = sessions.Get(session_id).Find(command_id);
            run.RequestCancel();
            return WaitAsync(run, DefaultWaitSeconds, cancellationToken);
        }).ConfigureAwait(false);

    /// <summary>セッションの一覧を返します。</summary>
    [McpServerTool(Name = "shell_list", ReadOnly = true, Idempotent = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("Lists open sessions, including those of other AI clients. Use only sessions you opened.")]
    public SessionListResult List() => new([.. sessions.Sessions.Select(ToResult)]);

    /// <summary>セッションを終了します。</summary>
    [McpServerTool(Name = "shell_close", ReadOnly = false, Destructive = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("Closes a session and ends every process started from it.")]
    public async Task<CloseResult> Close([Description("session_id returned by shell_open.")] string session_id) => await GuardAsync(async () =>
    {
        await sessions.CloseAsync(session_id).ConfigureAwait(false);
        return new CloseResult(session_id, true);
    }).ConfigureAwait(false);

    private static async Task<T> GuardAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (PineShellException exception)
        {
            throw ToMcp(exception);
        }
    }

    private static McpException ToMcp(Exception exception) =>
        new($"{(exception as PineShellException)?.Code ?? "worker_failed"}: {exception.Message}", exception);

    private static void CheckWait(int seconds)
    {
        if (seconds is < 0 or > MaxWaitSeconds)
        {
            throw new McpException($"invalid_argument: wait_seconds must be between 0 and {MaxWaitSeconds}.");
        }
    }

    private static async Task<CommandResult> WaitAsync(CommandRun run, int seconds, CancellationToken cancellationToken)
    {
        if (!run.Completion.IsCompleted && seconds > 0)
        {
            // 応答を待つのをやめても、コマンドは実行を続けます。
            using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            await Task.WhenAny(run.Completion, Task.Delay(TimeSpan.FromSeconds(seconds), timer.Token)).ConfigureAwait(false);
            await timer.CancelAsync().ConfigureAwait(false);
        }

        var completed = run.Completion.IsCompleted;
        var (text, omitted) = run.Output.Read();
        return new CommandResult(
            run.Id, completed ? run.State : Core.Logging.CommandStates.Running, completed ? run.ExitCode : null, run.Cwd, text,
            omitted, completed ? run.DurationMs : null, completed && run.SessionReset);
    }

    private static SessionResult ToResult(ShellSession session) =>
        new(session.Id, session.ClientName, session.Cwd, session.State, session.StartedAt, session.CommandCount);
}

/// <summary>サーバの情報です。</summary>
public static class ServerInfo
{
    /// <summary>実行中のサーバの名前とバージョンです。</summary>
    public static VersionResult Current { get; } =
        new("PineShell", typeof(ServerInfo).Assembly.GetName().Version?.ToString() ?? "0.0.0.0");
}

/// <summary>名前とバージョンです。</summary>
public sealed record VersionResult(string Name, string Version);

/// <summary>セッションの情報です。</summary>
public sealed record SessionResult(string SessionId, string ClientName, string Cwd, string State, DateTimeOffset StartedAt, int CommandCount);

/// <summary>セッションの一覧です。</summary>
public sealed record SessionListResult(IReadOnlyList<SessionResult> Sessions);

/// <summary>コマンドの結果です。</summary>
public sealed record CommandResult(
    string CommandId, string State, int? ExitCode, string Cwd, string Output, long OmittedChars, long? DurationMs, bool SessionReset);

/// <summary>終了の結果です。</summary>
public sealed record CloseResult(string SessionId, bool Closed);
