using PineShell.Core.Logging;
using PineShell.Core.Protocol;
using PineShell.Infrastructure.Logs;

namespace PineShell.Viewer;

/// <summary>表示の種類です。</summary>
public enum LogTone
{
    /// <summary>通常の出力です。</summary>
    Output,

    /// <summary>プロンプトとコマンドです。</summary>
    Command,

    /// <summary>エラーです。</summary>
    Error,

    /// <summary>警告です。</summary>
    Warning,

    /// <summary>時刻や終了コードです。</summary>
    Detail,
}

/// <summary>同じ色で表示する文字列です。</summary>
/// <param name="Text">改行を含む文字列です。</param>
/// <param name="Tone">表示の種類です。</param>
public sealed record LogSegment(string Text, LogTone Tone);

/// <summary>セッションのログを、追加された分だけPowerShell風の表示へ変換します。</summary>
/// <param name="reader">ログの読み取り元です。</param>
/// <param name="sessionId">表示するセッションです。</param>
/// <param name="firstSequence">最初に表示するコマンドの番号です。</param>
/// <param name="failuresOnly">失敗したコマンドだけを表示するかを示します。</param>
/// <param name="showDetails">時刻と終了コードを表示するかを示します。</param>
public sealed class LogFeed(SqliteLogReader reader, string sessionId, int firstSequence, bool failuresOnly, bool showDetails)
{
    private const int CommandsPerRead = 50;
    private const int LinesPerRead = 1000;
    private const int MaxLines = 5000;
    private int _next = firstSequence;
    private bool _started;
    private long _lastLine;
    private int _lines;

    /// <summary>前回以降に増えた表示内容を返します。<c>HasMore</c> が真の場合は続けて呼び出します。</summary>
    public (IReadOnlyList<LogSegment> Segments, bool HasMore) Read()
    {
        var segments = new List<LogSegment>();
        var commands = reader.ReadCommands(sessionId, _next, CommandsPerRead);
        foreach (var command in commands)
        {
            var running = command.State == CommandStates.Running;
            if (failuresOnly && (running || !IsFailed(command)))
            {
                if (running)
                {
                    return (segments, false);
                }

                _next = command.Sequence + 1;
                continue;
            }

            if (!_started)
            {
                AddCommand(segments, command);
                _started = true;
            }

            if (AddOutput(segments, command))
            {
                return (segments, true);
            }

            if (running)
            {
                return (segments, false);
            }

            AddResult(segments, command);
            _next = command.Sequence + 1;
            _started = false;
            _lastLine = 0;
            _lines = 0;
        }

        return (segments, commands.Count == CommandsPerRead);
    }

    private static bool IsFailed(CommandRecord command) => command.State != CommandStates.Completed || command.ExitCode is not 0;

    private static void AddCommand(List<LogSegment> segments, CommandRecord command)
    {
        var text = command.Command.ReplaceLineEndings("\n").TrimEnd('\n').Replace("\n", "\n>> ", StringComparison.Ordinal);
        segments.Add(new LogSegment($"PS {command.CwdBefore}> {text}\n", LogTone.Command));
    }

    private bool AddOutput(List<LogSegment> segments, CommandRecord command)
    {
        if (_lines >= MaxLines)
        {
            return false;
        }

        var lines = reader.ReadOutput(command.Id, _lastLine, Math.Min(LinesPerRead, MaxLines - _lines));
        foreach (var line in lines)
        {
            segments.Add(new LogSegment(line.Text + "\n", ToTone(line.Stream)));
            _lastLine = line.Id;
        }

        _lines += lines.Count;
        if (_lines >= MaxLines)
        {
            segments.Add(new LogSegment(Strings.Format("LinesOmitted", MaxLines) + "\n", LogTone.Detail));
            return false;
        }

        return lines.Count == LinesPerRead;
    }

    private void AddResult(List<LogSegment> segments, CommandRecord command)
    {
        var problem = command.State switch
        {
            CommandStates.TimedOut => "CommandTimedOut",
            CommandStates.Cancelled => "CommandCancelled",
            CommandStates.WorkerLost => "CommandWorkerLost",
            _ => null,
        };
        if (problem is not null)
        {
            segments.Add(new LogSegment($"[{Strings.Get(problem)}]\n", LogTone.Error));
        }

        if (showDetails)
        {
            var started = command.StartedAt.ToLocalTime();
            var seconds = (command.DurationMs ?? 0) / 1000.0;
            var text = command.ExitCode is { } code
                ? Strings.Format("Detail", started, code, seconds)
                : Strings.Format("DetailNoExitCode", started, seconds);
            segments.Add(new LogSegment(text + "\n", LogTone.Detail));
        }

        segments.Add(new LogSegment("\n", LogTone.Output));
    }

    private static LogTone ToTone(string stream) => stream switch
    {
        OutputStreams.Error => LogTone.Error,
        OutputStreams.Warning => LogTone.Warning,
        _ => LogTone.Output,
    };
}
