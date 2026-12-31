using System.Runtime.InteropServices;
using PineShell.Infrastructure.Logs;

namespace PineShell.Viewer;

/// <summary>1つのセッションのログを、PowerShellの画面に近い形で表示します。</summary>
public sealed partial class LogForm : Form
{
    private const int PageSize = 500;
    private const int MaxTextLength = 4_000_000;
    private const int WmSetRedraw = 0x000B;
    private readonly SqliteLogReader _reader;
    private readonly SessionRecord _session;
    private LogFeed _feed;
    private int _firstSequence;
    private bool _loading;

    /// <summary>表示するセッションを指定して作成します。</summary>
    public LogForm(SqliteLogReader reader, SessionRecord session)
    {
        _reader = reader;
        _session = session;
        InitializeComponent();
        Text = Strings.Format("LogTitle", session.ClientName, session.Cwd);
        _firstSequence = Math.Max(1, session.CommandCount - PageSize + 1);
        _feed = CreateFeed();
    }

    private static Color ToColor(LogTone tone) => tone switch
    {
        LogTone.Command => Color.FromArgb(255, 255, 140),
        LogTone.Error => Color.FromArgb(255, 95, 95),
        LogTone.Warning => Color.FromArgb(255, 200, 80),
        LogTone.Detail => Color.FromArgb(140, 140, 140),
        _ => Color.FromArgb(220, 220, 220),
    };

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    private LogFeed CreateFeed()
    {
        olderButton.Enabled = _firstSequence > 1;
        statusLabel.Text = _firstSequence > 1 ? Strings.Format("OlderHidden", _firstSequence - 1) : string.Empty;
        return new LogFeed(_reader, _session.Id, _firstSequence, failuresCheck.Checked, detailsCheck.Checked);
    }

    private void Reload()
    {
        logText.Clear();
        _feed = CreateFeed();
        OnRefresh(this, EventArgs.Empty);
    }

    private async void OnRefresh(object? sender, EventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _loading = true;
        try
        {
            var hasMore = true;
            while (hasMore && !IsDisposed)
            {
                var feed = _feed;
                (var segments, hasMore) = await Task.Run(feed.Read);
                if (IsDisposed)
                {
                    return;
                }

                // 読み取り中に表示条件が変わった場合は、古い結果を捨てて読み直します。
                if (feed != _feed)
                {
                    hasMore = true;
                    continue;
                }

                Append(segments);
            }
        }
        catch (Exception exception)
        {
            if (!IsDisposed)
            {
                statusLabel.Text = Strings.Format("ReadFailed", exception.Message);
            }
        }
        finally
        {
            _loading = false;
        }
    }

    private void Append(IReadOnlyList<LogSegment> segments)
    {
        if (segments.Count == 0)
        {
            return;
        }

        var start = logText.SelectionStart;
        var length = logText.SelectionLength;
        SendMessage(logText.Handle, WmSetRedraw, 0, 0);
        try
        {
            foreach (var group in Merge(segments))
            {
                logText.Select(logText.TextLength, 0);
                logText.SelectionColor = ToColor(group.Tone);
                logText.AppendText(group.Text);
            }

            if (logText.TextLength > MaxTextLength)
            {
                logText.Select(0, logText.TextLength - (MaxTextLength / 2));
                logText.ReadOnly = false;
                logText.SelectedText = string.Empty;
                logText.ReadOnly = true;
                start = length = 0;
            }

            logText.Select(followCheck.Checked ? logText.TextLength : start, followCheck.Checked ? 0 : length);
        }
        finally
        {
            SendMessage(logText.Handle, WmSetRedraw, 1, 0);
            logText.Invalidate();
        }

        if (followCheck.Checked)
        {
            logText.ScrollToCaret();
        }
    }

    // 色の変更は遅いため、同じ色が続く部分をまとめて追加します。
    private static IEnumerable<LogSegment> Merge(IReadOnlyList<LogSegment> segments)
    {
        for (var i = 0; i < segments.Count;)
        {
            var end = i;
            while (end < segments.Count && segments[end].Tone == segments[i].Tone)
            {
                end++;
            }

            yield return new LogSegment(string.Concat(segments.Skip(i).Take(end - i).Select(segment => segment.Text)), segments[i].Tone);
            i = end;
        }
    }

    private void OnFilterChanged(object? sender, EventArgs e) => Reload();

    private void OnLoadOlder(object? sender, EventArgs e)
    {
        _firstSequence = Math.Max(1, _firstSequence - PageSize);
        Reload();
    }

    private void OnSearch(object? sender, EventArgs e)
    {
        var word = searchText.Text;
        if (word.Length == 0)
        {
            return;
        }

        // 検索した位置を保つため、末尾への追従を止めます。
        followCheck.Checked = false;
        var from = logText.SelectionStart + logText.SelectionLength;
        var found = from < logText.TextLength ? logText.Find(word, from, RichTextBoxFinds.None) : -1;
        if (found < 0)
        {
            found = logText.Find(word, 0, RichTextBoxFinds.None);
        }

        statusLabel.Text = found < 0 ? Strings.Get("SearchNotFound") : string.Empty;
        if (found >= 0)
        {
            logText.ScrollToCaret();
        }
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            OnSearch(sender, e);
        }
    }
}
