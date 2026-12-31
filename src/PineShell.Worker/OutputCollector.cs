using System.Text;
using System.Text.RegularExpressions;
using PineShell.Core.Protocol;

namespace PineShell.Worker;

/// <summary>出力を行へ組み立て、短い間隔でまとめて送信します。</summary>
internal sealed partial class OutputCollector : IDisposable
{
    private const int MaxLineLength = 32_768;
    private const int MaxBatchChars = 65_536;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(50);
    private readonly Lock _lock = new();
    private readonly Action<IReadOnlyList<OutputLine>> _send;
    private readonly Timer _timer;
    private readonly StringBuilder _partial = new();
    private string _partialStream = OutputStreams.Out;
    private List<OutputLine> _lines = [];
    private int _chars;

    public OutputCollector(Action<IReadOnlyList<OutputLine>> send)
    {
        _send = send;
        _timer = new Timer(_ => Flush(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public void Write(string stream, string text)
    {
        lock (_lock)
        {
            if (_partial.Length > 0 && _partialStream != stream)
            {
                EndLine();
            }

            _partialStream = stream;
            var start = 0;
            while (start < text.Length)
            {
                var end = text.IndexOf('\n', start);
                _partial.Append(text, start, (end < 0 ? text.Length : end) - start);
                if (end < 0)
                {
                    break;
                }

                EndLine();
                start = end + 1;
            }

            if (_partial.Length >= MaxLineLength)
            {
                EndLine();
            }

            if (_chars >= MaxBatchChars)
            {
                SendLines();
            }
        }
    }

    /// <summary>改行で終わっていない行も含めて、すべて送信します。</summary>
    public void Complete()
    {
        lock (_lock)
        {
            if (_partial.Length > 0)
            {
                EndLine();
            }

            SendLines();
        }
    }

    public void Dispose() => _timer.Dispose();

    private void Flush()
    {
        lock (_lock)
        {
            SendLines();
        }
    }

    private void EndLine()
    {
        var text = AnsiSequence().Replace(_partial.ToString().TrimEnd('\r'), string.Empty);
        _partial.Clear();
        if (_lines.Count == 0)
        {
            // 待機中にCPUを使わないよう、送る行ができたときだけ1回動かします。
            _timer.Change(FlushInterval, Timeout.InfiniteTimeSpan);
        }

        _lines.Add(new OutputLine(_partialStream, text));
        _chars += text.Length + 1;
    }

    private void SendLines()
    {
        if (_lines.Count == 0)
        {
            return;
        }

        var lines = _lines;
        _lines = [];
        _chars = 0;
        _send(lines);
    }

    [GeneratedRegex(@"\x1B(?:\[[0-?]*[ -/]*[@-~]|\][^\x07\x1B]*(?:\x07|\x1B\\)|[@-Z\\-_])")]
    private static partial Regex AnsiSequence();
}
