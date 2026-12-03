namespace SecFolder;

/// <summary>
/// PerMonitorV2 환경용 공통 폼.
/// 자식 컨트롤은 AutoScaleMode.Dpi 로 WinForms 가 스케일하고, 레이아웃은 AutoSize/Dock 기반이라
/// 폰트가 바뀌면 다시 측정된다. 최소 크기는 96 DPI 기준 논리 크기에서 현재 DPI 로 직접 계산해
/// DPI 가 여러 번 바뀌어도 누적 오차가 생기지 않게 한다.
/// </summary>
internal class DpiAwareForm : Form
{
    /// <summary>96 DPI 기준 최소 클라이언트 크기.</summary>
    protected Size LogicalMinimumClientSize { get; set; }

    /// <summary>
    /// 파생 클래스 생성자의 맨 앞에서 호출한다. 끝에서는 EndScaledLayout()을 호출한다.
    /// (디자이너 생성 코드와 같은 순서: 96 DPI 기준으로 배치한 뒤 한 번에 현재 DPI 로 스케일)
    /// </summary>
    protected void BeginScaledLayout()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        Icon = AppIcons.Window;
    }

    protected void EndScaledLayout()
    {
        ResumeLayout(false);
        PerformLayout();
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        ApplyMinimumSize(DeviceDpi);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        ApplyMinimumSize(e.DeviceDpiNew);
        PerformLayout();
    }

    private void ApplyMinimumSize(int dpi)
    {
        if (LogicalMinimumClientSize.IsEmpty)
            return;
        var client = new Size(
            LogicalMinimumClientSize.Width * dpi / 96,
            LogicalMinimumClientSize.Height * dpi / 96);
        // 클라이언트 크기를 창 크기로 변환(테두리/제목 표시줄 포함)
        MinimumSize = SizeFromClientSize(client);
    }
}
