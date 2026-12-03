namespace SecFolder;

/// <summary>업데이트 확인/다운로드 진행 창. 취소 버튼이나 창 닫기로 작업을 취소한다.</summary>
internal sealed class UpdateProgressForm : DpiAwareForm
{
    private readonly Label _status;
    private readonly ProgressBar _progress;
    private readonly Button _cancelButton;
    private readonly CancellationTokenSource _cts = new();

    public CancellationToken Token => _cts.Token;

    public UpdateProgressForm()
    {
        BeginScaledLayout();

        Text = "최신 버전 업데이트";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(380, 110);

        _status = new Label { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(3, 3, 3, 6) };
        _progress = new ProgressBar
        {
            Dock = DockStyle.Fill,
            Style = ProgressBarStyle.Marquee,
            Height = 18,
        };
        _cancelButton = new Button
        {
            Text = "취소",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(16, 2, 16, 2),
            Anchor = AnchorStyles.Right,
            Margin = new Padding(3, 10, 3, 3),
            UseVisualStyleBackColor = true,
        };
        _cancelButton.Click += (_, _) => Cancel();

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(10),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(_status, 0, 0);
        root.Controls.Add(_progress, 0, 1);
        root.Controls.Add(_cancelButton, 0, 2);
        Controls.Add(root);
        CancelButton = _cancelButton;

        EndScaledLayout();
    }

    public void SetStatus(string text) => _status.Text = text;

    /// <summary>0~100, 모르면 -1(움직이는 막대).</summary>
    public void SetProgress(int percent)
    {
        if (percent < 0)
        {
            _progress.Style = ProgressBarStyle.Marquee;
            return;
        }
        _progress.Style = ProgressBarStyle.Continuous;
        _progress.Value = Math.Clamp(percent, 0, 100);
    }

    /// <summary>설치 단계처럼 취소하면 안 되는 구간에서 취소를 막는다.</summary>
    public void DisableCancel() => _cancelButton.Enabled = false;

    private void Cancel()
    {
        if (_cancelButton.Enabled)
            _cts.Cancel();
    }

    /// <summary>작업이 끝났을 때 작업 쪽에서 창을 닫는다.</summary>
    public void Finish()
    {
        _allowClose = true;
        Close();
    }

    private bool _allowClose;

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // 사용자가 X 로 닫으면 창은 그대로 두고 작업만 취소한다. 창은 작업 쪽이 Finish()로 닫는다.
        // (코드의 Close()도 CloseReason.UserClosing 으로 들어오므로 플래그로 구분한다.)
        if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Cancel();
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _cts.Dispose();
        base.Dispose(disposing);
    }
}
