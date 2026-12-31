using System.Reflection;
using PineShell.Core.Logging;
using PineShell.Infrastructure.Logs;

namespace PineShell.Viewer;

/// <summary>セッションの一覧です。</summary>
public sealed partial class MainForm : Form
{
    private readonly SqliteLogReader _reader;
    private bool _loading;

    /// <summary>ログの読み取り元を指定して作成します。</summary>
    public MainForm(SqliteLogReader reader)
    {
        _reader = reader;
        InitializeComponent();

        // 公開した版と同じ表記にするため、4桁のアセンブリの版は使いません。
        var version = typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        Text = $"{Text} ver.{version}";
    }

    private static string ToStateText(string state) => state switch
    {
        SessionStates.Running => Strings.Get("StateRunning"),
        SessionStates.Closed => Strings.Get("StateClosed"),
        _ => Strings.Get("StateIdle"),
    };

    private async void OnRefresh(object? sender, EventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _loading = true;
        try
        {
            var sessions = await Task.Run(() => _reader.Exists ? _reader.ReadSessions() : []);
            if (!IsDisposed)
            {
                ShowSessions(sessions);
            }
        }
        catch (Exception exception)
        {
            statusLabel.Text = Strings.Format("ReadFailed", exception.Message);
        }
        finally
        {
            _loading = false;
        }
    }

    private void ShowSessions(IReadOnlyList<SessionRecord> sessions)
    {
        // 選択とスクロール位置を保つため、行を作り直さずに値を更新します。
        while (sessionGrid.Rows.Count > sessions.Count)
        {
            sessionGrid.Rows.RemoveAt(sessionGrid.Rows.Count - 1);
        }

        var selectedId = SelectedSession?.Id;
        for (var i = 0; i < sessions.Count; i++)
        {
            var session = sessions[i];
            if (i == sessionGrid.Rows.Count)
            {
                sessionGrid.Rows.Add();
            }

            var row = sessionGrid.Rows[i];
            row.Tag = session;
            row.SetValues(
                session.ClientName, session.Cwd, session.StartedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
                session.CommandCount, ToStateText(session.State));
            if (session.Id == selectedId && !row.Selected)
            {
                sessionGrid.CurrentCell = row.Cells[0];
            }
        }

        statusLabel.Text = sessions.Count == 0 ? Strings.Get("NoLog") : Strings.Format("SessionCount", sessions.Count);
        openButton.Enabled = SelectedSession is not null;
    }

    private SessionRecord? SelectedSession => sessionGrid.CurrentRow?.Tag as SessionRecord;

    private void OnOpenLog(object? sender, EventArgs e)
    {
        if (SelectedSession is { } session)
        {
            new LogForm(_reader, session).Show();
        }
    }

    private void OnCellDoubleClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex >= 0)
        {
            OnOpenLog(sender, e);
        }
    }
}
