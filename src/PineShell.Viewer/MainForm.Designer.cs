namespace PineShell.Viewer;

partial class MainForm
{
    private System.ComponentModel.IContainer components = null!;
    private TableLayoutPanel rootLayout;
    private DataGridView sessionGrid;
    private DataGridViewTextBoxColumn clientColumn;
    private DataGridViewTextBoxColumn cwdColumn;
    private DataGridViewTextBoxColumn startedColumn;
    private DataGridViewTextBoxColumn countColumn;
    private DataGridViewTextBoxColumn stateColumn;
    private Label statusLabel;
    private Button openButton;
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
        nameof(rootLayout), nameof(sessionGrid), nameof(clientColumn), nameof(cwdColumn), nameof(startedColumn),
        nameof(countColumn), nameof(stateColumn), nameof(statusLabel), nameof(openButton), nameof(refreshTimer))]
    private void InitializeComponent()
    {
        components = new System.ComponentModel.Container();
        rootLayout = new TableLayoutPanel();
        sessionGrid = new DataGridView();
        clientColumn = new DataGridViewTextBoxColumn();
        cwdColumn = new DataGridViewTextBoxColumn();
        startedColumn = new DataGridViewTextBoxColumn();
        countColumn = new DataGridViewTextBoxColumn();
        stateColumn = new DataGridViewTextBoxColumn();
        statusLabel = new Label();
        openButton = new Button();
        refreshTimer = new System.Windows.Forms.Timer(components);
        rootLayout.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)sessionGrid).BeginInit();
        SuspendLayout();
        //
        // rootLayout
        //
        rootLayout.ColumnCount = 2;
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140F));
        rootLayout.Controls.Add(sessionGrid, 0, 0);
        rootLayout.Controls.Add(statusLabel, 0, 1);
        rootLayout.Controls.Add(openButton, 1, 1);
        rootLayout.Dock = DockStyle.Fill;
        rootLayout.Location = new Point(0, 0);
        rootLayout.Name = "rootLayout";
        rootLayout.Padding = new Padding(8);
        rootLayout.RowCount = 2;
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
        rootLayout.Size = new Size(960, 480);
        rootLayout.TabIndex = 0;
        //
        // sessionGrid
        //
        sessionGrid.AllowUserToAddRows = false;
        sessionGrid.AllowUserToDeleteRows = false;
        sessionGrid.AllowUserToResizeRows = false;
        sessionGrid.BackgroundColor = SystemColors.Window;
        sessionGrid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        sessionGrid.Columns.AddRange(new DataGridViewColumn[] { clientColumn, cwdColumn, startedColumn, countColumn, stateColumn });
        rootLayout.SetColumnSpan(sessionGrid, 2);
        sessionGrid.Dock = DockStyle.Fill;
        sessionGrid.Location = new Point(11, 11);
        sessionGrid.MultiSelect = false;
        sessionGrid.Name = "sessionGrid";
        sessionGrid.ReadOnly = true;
        sessionGrid.RowHeadersVisible = false;
        sessionGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        sessionGrid.Size = new Size(938, 414);
        sessionGrid.StandardTab = true;
        sessionGrid.TabIndex = 0;
        sessionGrid.CellDoubleClick += OnCellDoubleClick;
        //
        // clientColumn
        //
        clientColumn.HeaderText = "AI名";
        clientColumn.Name = "clientColumn";
        clientColumn.ReadOnly = true;
        clientColumn.SortMode = DataGridViewColumnSortMode.NotSortable;
        clientColumn.Width = 160;
        //
        // cwdColumn
        //
        cwdColumn.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        cwdColumn.HeaderText = "現在のフォルダー";
        cwdColumn.Name = "cwdColumn";
        cwdColumn.ReadOnly = true;
        cwdColumn.SortMode = DataGridViewColumnSortMode.NotSortable;
        //
        // startedColumn
        //
        startedColumn.HeaderText = "開始";
        startedColumn.Name = "startedColumn";
        startedColumn.ReadOnly = true;
        startedColumn.SortMode = DataGridViewColumnSortMode.NotSortable;
        startedColumn.Width = 160;
        //
        // countColumn
        //
        countColumn.HeaderText = "件数";
        countColumn.Name = "countColumn";
        countColumn.ReadOnly = true;
        countColumn.SortMode = DataGridViewColumnSortMode.NotSortable;
        countColumn.Width = 70;
        //
        // stateColumn
        //
        stateColumn.HeaderText = "状態";
        stateColumn.Name = "stateColumn";
        stateColumn.ReadOnly = true;
        stateColumn.SortMode = DataGridViewColumnSortMode.NotSortable;
        stateColumn.Width = 90;
        //
        // statusLabel
        //
        statusLabel.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        statusLabel.AutoEllipsis = true;
        statusLabel.Location = new Point(11, 442);
        statusLabel.Name = "statusLabel";
        statusLabel.Size = new Size(798, 23);
        statusLabel.TabIndex = 1;
        statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        //
        // openButton
        //
        openButton.Dock = DockStyle.Fill;
        openButton.Enabled = false;
        openButton.Location = new Point(815, 431);
        openButton.Name = "openButton";
        openButton.Size = new Size(134, 38);
        openButton.TabIndex = 2;
        openButton.Text = "ログ参照(&L)";
        openButton.UseVisualStyleBackColor = true;
        openButton.Click += OnOpenLog;
        //
        // refreshTimer
        //
        refreshTimer.Enabled = true;
        refreshTimer.Interval = 1000;
        refreshTimer.Tick += OnRefresh;
        //
        // MainForm
        //
        AcceptButton = openButton;
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(960, 480);
        Controls.Add(rootLayout);
        Font = new Font("Yu Gothic UI", 9F);
        MinimumSize = new Size(640, 320);
        Name = "MainForm";
        StartPosition = FormStartPosition.CenterScreen;
        Text = "PineShell セッション一覧";
        Shown += OnRefresh;
        rootLayout.ResumeLayout(false);
        ((System.ComponentModel.ISupportInitialize)sessionGrid).EndInit();
        ResumeLayout(false);
    }
}
