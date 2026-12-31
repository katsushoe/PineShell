namespace PineShell.Viewer;

partial class LogForm
{
    private System.ComponentModel.IContainer components = null!;
    private TableLayoutPanel rootLayout;
    private FlowLayoutPanel toolPanel;
    private TextBox searchText;
    private Button searchButton;
    private CheckBox failuresCheck;
    private CheckBox detailsCheck;
    private CheckBox followCheck;
    private Button olderButton;
    private RichTextBox logText;
    private Label statusLabel;
    private System.Windows.Forms.Timer refreshTimer;

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing && (components != null))
        {
            components.Dispose();
        }

        base.Dispose(disposing);
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(
        nameof(rootLayout), nameof(toolPanel), nameof(searchText), nameof(searchButton), nameof(failuresCheck),
        nameof(detailsCheck), nameof(followCheck), nameof(olderButton), nameof(logText), nameof(statusLabel), nameof(refreshTimer))]
    private void InitializeComponent()
    {
        components = new System.ComponentModel.Container();
        rootLayout = new TableLayoutPanel();
        toolPanel = new FlowLayoutPanel();
        searchText = new TextBox();
        searchButton = new Button();
        failuresCheck = new CheckBox();
        detailsCheck = new CheckBox();
        followCheck = new CheckBox();
        olderButton = new Button();
        logText = new RichTextBox();
        statusLabel = new Label();
        refreshTimer = new System.Windows.Forms.Timer(components);
        rootLayout.SuspendLayout();
        toolPanel.SuspendLayout();
        SuspendLayout();
        //
        // rootLayout
        //
        rootLayout.ColumnCount = 1;
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootLayout.Controls.Add(toolPanel, 0, 0);
        rootLayout.Controls.Add(logText, 0, 1);
        rootLayout.Controls.Add(statusLabel, 0, 2);
        rootLayout.Dock = DockStyle.Fill;
        rootLayout.Location = new Point(0, 0);
        rootLayout.Name = "rootLayout";
        rootLayout.RowCount = 3;
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
        rootLayout.Size = new Size(1000, 640);
        rootLayout.TabIndex = 0;
        //
        // toolPanel
        //
        toolPanel.AutoSize = true;
        toolPanel.Controls.Add(searchText);
        toolPanel.Controls.Add(searchButton);
        toolPanel.Controls.Add(failuresCheck);
        toolPanel.Controls.Add(detailsCheck);
        toolPanel.Controls.Add(followCheck);
        toolPanel.Controls.Add(olderButton);
        toolPanel.Dock = DockStyle.Fill;
        toolPanel.Location = new Point(3, 3);
        toolPanel.Name = "toolPanel";
        toolPanel.Size = new Size(994, 34);
        toolPanel.TabIndex = 0;
        //
        // searchText
        //
        searchText.AccessibleName = "検索する文字";
        searchText.Anchor = AnchorStyles.Left;
        searchText.Name = "searchText";
        searchText.PlaceholderText = "検索する文字";
        searchText.Size = new Size(220, 23);
        searchText.TabIndex = 0;
        searchText.KeyDown += OnSearchKeyDown;
        //
        // searchButton
        //
        searchButton.Anchor = AnchorStyles.Left;
        searchButton.AutoSize = true;
        searchButton.Name = "searchButton";
        searchButton.Size = new Size(90, 28);
        searchButton.TabIndex = 1;
        searchButton.Text = "次を検索(&N)";
        searchButton.UseVisualStyleBackColor = true;
        searchButton.Click += OnSearch;
        //
        // failuresCheck
        //
        failuresCheck.Anchor = AnchorStyles.Left;
        failuresCheck.AutoSize = true;
        failuresCheck.Name = "failuresCheck";
        failuresCheck.Size = new Size(80, 19);
        failuresCheck.TabIndex = 2;
        failuresCheck.Text = "失敗のみ(&F)";
        failuresCheck.UseVisualStyleBackColor = true;
        failuresCheck.CheckedChanged += OnFilterChanged;
        //
        // detailsCheck
        //
        detailsCheck.Anchor = AnchorStyles.Left;
        detailsCheck.AutoSize = true;
        detailsCheck.Name = "detailsCheck";
        detailsCheck.Size = new Size(150, 19);
        detailsCheck.TabIndex = 3;
        detailsCheck.Text = "時刻と終了コード(&T)";
        detailsCheck.UseVisualStyleBackColor = true;
        detailsCheck.CheckedChanged += OnFilterChanged;
        //
        // followCheck
        //
        followCheck.Anchor = AnchorStyles.Left;
        followCheck.AutoSize = true;
        followCheck.Checked = true;
        followCheck.CheckState = CheckState.Checked;
        followCheck.Name = "followCheck";
        followCheck.Size = new Size(110, 19);
        followCheck.TabIndex = 4;
        followCheck.Text = "末尾に追従(&E)";
        followCheck.UseVisualStyleBackColor = true;
        //
        // olderButton
        //
        olderButton.Anchor = AnchorStyles.Left;
        olderButton.AutoSize = true;
        olderButton.Enabled = false;
        olderButton.Name = "olderButton";
        olderButton.Size = new Size(130, 28);
        olderButton.TabIndex = 5;
        olderButton.Text = "以前のログも表示(&O)";
        olderButton.UseVisualStyleBackColor = true;
        olderButton.Click += OnLoadOlder;
        //
        // logText
        //
        logText.AccessibleName = "ログ";
        logText.BackColor = Color.Black;
        logText.BorderStyle = BorderStyle.None;
        logText.DetectUrls = false;
        logText.Dock = DockStyle.Fill;
        logText.Font = new Font("BIZ UDGothic", 10F);
        logText.ForeColor = Color.Gainsboro;
        logText.HideSelection = false;
        logText.Name = "logText";
        logText.ReadOnly = true;
        logText.Size = new Size(994, 574);
        logText.TabIndex = 1;
        logText.Text = "";
        logText.WordWrap = false;
        //
        // statusLabel
        //
        statusLabel.AutoEllipsis = true;
        statusLabel.Dock = DockStyle.Fill;
        statusLabel.Name = "statusLabel";
        statusLabel.Size = new Size(994, 26);
        statusLabel.TabIndex = 2;
        statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        //
        // refreshTimer
        //
        refreshTimer.Enabled = true;
        refreshTimer.Interval = 500;
        refreshTimer.Tick += OnRefresh;
        //
        // LogForm
        //
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1000, 640);
        Controls.Add(rootLayout);
        Font = new Font("Yu Gothic UI", 9F);
        MinimumSize = new Size(560, 320);
        Name = "LogForm";
        Shown += OnRefresh;
        rootLayout.ResumeLayout(false);
        rootLayout.PerformLayout();
        toolPanel.ResumeLayout(false);
        toolPanel.PerformLayout();
        ResumeLayout(false);
    }
}
