using PineShell.Core.Protocol;
using PineShell.Core.Security;

namespace PineShell.Core.Logging;

/// <summary>1コマンドの出力を伏せ字にし、上限まで記録します。</summary>
public sealed class CommandLogger(ILogSink sink, string commandId, int maxChars)
{
    private readonly SecretRedactor _redactor = new();
    private int _chars;
    private bool _full;

    /// <summary>出力を記録します。</summary>
    public void Write(IReadOnlyList<OutputLine> lines)
    {
        if (_full)
        {
            return;
        }

        var saved = new List<OutputLine>(lines.Count);
        foreach (var line in lines)
        {
            _chars += line.Text.Length + 1;
            if (_chars > maxChars)
            {
                _full = true;
                saved.Add(new OutputLine(OutputStreams.Warning, "[PineShell] The log limit was reached. The rest of the output was not saved."));
                break;
            }

            saved.Add(line with { Text = _redactor.RedactLine(line.Text) });
        }

        sink.OutputWritten(commandId, saved);
    }
}
