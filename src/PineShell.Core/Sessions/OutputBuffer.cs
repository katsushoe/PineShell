using System.Text;
using PineShell.Core.Protocol;

namespace PineShell.Core.Sessions;

/// <summary>応答用の出力です。上限を超えた場合は先頭と末尾を残します。</summary>
public sealed class OutputBuffer(int maxChars)
{
    private readonly int _half = maxChars / 2;
    private readonly Lock _lock = new();
    private readonly StringBuilder _head = new();
    private readonly Queue<string> _tail = new();
    private int _tailChars;
    private long _omitted;

    /// <summary>行を追加します。</summary>
    public void Add(IReadOnlyList<OutputLine> lines)
    {
        lock (_lock)
        {
            foreach (var line in lines)
            {
                AddLine(line.Text);
            }
        }
    }

    /// <summary>現在の内容を返します。</summary>
    public (string Text, long OmittedChars) Read()
    {
        lock (_lock)
        {
            var text = new StringBuilder(_head.ToString());
            if (_omitted > 0)
            {
                text.Append("\n[... ").Append(_omitted).Append(" characters omitted ...]\n");
            }

            foreach (var line in _tail)
            {
                text.Append(line);
            }

            return (text.ToString().TrimEnd('\n'), _omitted);
        }
    }

    private void AddLine(string value)
    {
        var line = value + "\n";
        if (_tail.Count == 0 && _omitted == 0)
        {
            var room = _half - _head.Length;
            if (line.Length <= room)
            {
                _head.Append(line);
                return;
            }

            _head.Append(line, 0, Math.Max(room, 0));
            line = line[Math.Max(room, 0)..];
        }

        if (line.Length > _half)
        {
            _omitted += line.Length - _half;
            line = line[^_half..];
        }

        _tail.Enqueue(line);
        _tailChars += line.Length;
        while (_tailChars > _half)
        {
            var removed = _tail.Dequeue();
            _tailChars -= removed.Length;
            _omitted += removed.Length;
        }
    }
}
