using System.Diagnostics;

namespace SecFolder;

/// <summary>"보안 폴더" 목록 창: 디렉터리 추가/삭제.</summary>
internal sealed class FoldersForm : DpiAwareForm
{
    private readonly FolderStore _store;
    private readonly ListBox _list;
    private readonly Button _addButton;
    private readonly Button _removeButton;
    private readonly Button _openButton;

    public FoldersForm(FolderStore store)
    {
        _store = store;

        BeginScaledLayout();

        Text = "보안 폴더";
        ClientSize = new Size(560, 320);
        LogicalMinimumClientSize = new Size(400, 200);

        _list = new ListBox
        {
            Dock = DockStyle.Fill,
            IntegralHeight = false,
            HorizontalScrollbar = true,
            SelectionMode = SelectionMode.MultiExtended,
        };
        _list.SelectedIndexChanged += (_, _) => UpdateButtons();
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete)
                RemoveSelected();
            else if (e.KeyCode == Keys.Enter)
                OpenSelectedInExplorer();
        };
        _list.MouseDoubleClick += (_, e) =>
        {
            if (_list.IndexFromPoint(e.Location) != ListBox.NoMatches)
                OpenSelectedInExplorer();
        };

        _addButton = CreateButton("추가...", (_, _) => AddFolder());
        _removeButton = CreateButton("삭제", (_, _) => RemoveSelected());
        _openButton = CreateButton("탐색기로 열기", (_, _) => OpenSelectedInExplorer());
        var closeButton = CreateButton("닫기", (_, _) => Close());

        // 버튼 열: AutoSize 열에 Dock=Fill 버튼을 두면 가장 긴 글자에 맞춰 폭이 같아진다.
        var buttons = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 5,
            Margin = new Padding(0),
        };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttons.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        buttons.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        buttons.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        buttons.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        buttons.Controls.Add(_addButton, 0, 0);
        buttons.Controls.Add(_removeButton, 0, 1);
        buttons.Controls.Add(_openButton, 0, 2);
        buttons.Controls.Add(closeButton, 0, 4);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(8),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.Controls.Add(new Label
        {
            Text = "이 폴더(하위 폴더 포함)에 생성/변경되는 파일은 자동으로 암호화됩니다.",
            AutoSize = true,
            Margin = new Padding(3, 3, 3, 6),
        }, 0, 0);
        root.SetColumnSpan(root.GetControlFromPosition(0, 0)!, 2);
        root.Controls.Add(_list, 0, 1);
        root.Controls.Add(buttons, 1, 1);

        Controls.Add(root);
        CancelButton = closeButton;

        EndScaledLayout();

        _store.Changed += Store_Changed;
        Reload();
    }

    private static Button CreateButton(string text, EventHandler onClick)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 2, 10, 2),
            UseVisualStyleBackColor = true,
        };
        button.Click += onClick;
        return button;
    }

    private void Store_Changed(object? sender, EventArgs e) => Reload();

    private void Reload()
    {
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (string folder in _store.Folders)
            _list.Items.Add(folder);
        _list.EndUpdate();
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        bool hasSelection = _list.SelectedIndices.Count > 0;
        _removeButton.Enabled = hasSelection;
        _openButton.Enabled = hasSelection;
    }

    /// <summary>선택된 디렉터리를 Windows 탐색기로 연다(여러 개면 각각).</summary>
    private void OpenSelectedInExplorer()
    {
        foreach (string folder in _list.SelectedItems.Cast<string>().ToList())
        {
            if (!Directory.Exists(folder))
            {
                MessageBox.Show(this, $"폴더가 존재하지 않습니다.\n\n{folder}", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                continue;
            }
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { folder }, UseShellExecute = false })?.Dispose();
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                MessageBox.Show(this, $"탐색기를 열 수 없습니다.\n\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private void AddFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "보안 폴더로 등록할 디렉터리를 선택하세요.",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        if (!_store.Add(dialog.SelectedPath))
        {
            MessageBox.Show(this, "이미 등록된 폴더입니다.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _list.ClearSelected();
        _list.SelectedItem = FolderStore.Normalize(dialog.SelectedPath);
    }

    private void RemoveSelected()
    {
        var selected = _list.SelectedItems.Cast<string>().ToList();
        if (selected.Count == 0)
            return;

        string message = selected.Count == 1
            ? $"다음 폴더를 목록에서 삭제할까요?\n\n{selected[0]}"
            : $"선택한 {selected.Count}개 폴더를 목록에서 삭제할까요?";
        message += "\n\n(폴더와 파일 자체는 삭제되지 않으며, 감시만 중단됩니다.)";

        if (MessageBox.Show(this, message, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            _store.Remove(selected);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _store.Changed -= Store_Changed;
        base.OnFormClosed(e);
    }
}
