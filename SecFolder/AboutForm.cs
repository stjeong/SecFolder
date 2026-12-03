using System.Reflection;

namespace SecFolder;

/// <summary>일반적인 About 대화 상자.</summary>
internal sealed class AboutForm : DpiAwareForm
{
    public AboutForm()
    {
        BeginScaledLayout();

        var assembly = Assembly.GetExecutingAssembly();
        string product = assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product ?? "보안 폴더";
        string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                         ?? assembly.GetName().Version?.ToString() ?? "";
        string description = assembly.GetCustomAttribute<AssemblyDescriptionAttribute>()?.Description ?? "";
        string copyright = assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? "";

        Text = $"{product} 정보";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var icon = new PictureBox
        {
            Image = AppIcons.CreateBitmap(64),
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(48, 48),
            Margin = new Padding(3, 3, 12, 3),
        };

        var info = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Margin = new Padding(0),
        };
        info.Controls.Add(new Label
        {
            Text = product,
            AutoSize = true,
            Font = new Font(Font.FontFamily, 12F, FontStyle.Bold),
            Margin = new Padding(3, 3, 3, 6),
        });
        info.Controls.Add(new Label { Text = $"버전 {version}", AutoSize = true });
        info.Controls.Add(new Label { Text = description, AutoSize = true, MaximumSize = new Size(340, 0) });
        info.Controls.Add(new Label { Text = copyright, AutoSize = true, Margin = new Padding(3, 9, 3, 3) });

        var okButton = new Button
        {
            Text = "확인",
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(16, 2, 16, 2),
            Anchor = AnchorStyles.Right,
            Margin = new Padding(3, 12, 3, 3),
            UseVisualStyleBackColor = true,
        };

        var root = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(12),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        root.Controls.Add(icon, 0, 0);
        root.Controls.Add(info, 1, 0);
        root.Controls.Add(okButton, 1, 1);

        Controls.Add(root);
        // 트레이에서 모달 없이(Show) 띄우므로 DialogResult 로는 닫히지 않는다. 직접 닫는다.
        okButton.Click += (_, _) => Close();
        AcceptButton = okButton;   // Enter
        CancelButton = okButton;   // ESC

        EndScaledLayout();
    }
}
