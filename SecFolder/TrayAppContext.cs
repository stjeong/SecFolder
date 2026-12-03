namespace SecFolder;

/// <summary>트레이 아이콘과 메뉴, 각 창, 폴더 감시 서비스를 관리한다.</summary>
internal sealed class TrayAppContext : ApplicationContext
{
    private readonly FolderStore _store;
    private readonly FolderWatcherService _watcher;
    private readonly ContextMenuStrip _menu;
    private readonly NotifyIcon _trayIcon;
    private readonly SynchronizationContext _ui;

    private FoldersForm? _foldersForm;
    private EditorForm? _editorForm;
    private AboutForm? _aboutForm;

    public TrayAppContext()
    {
        _menu = new ContextMenuStrip();
        // ContextMenuStrip(Control) 생성 시 WinForms 동기화 컨텍스트가 설치된다.
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();

        var foldersItem = new ToolStripMenuItem("보안 폴더", null, (_, _) => ShowFolders());
        foldersItem.Font = new Font(foldersItem.Font, FontStyle.Bold); // 기본 동작(더블클릭)
        _menu.Items.Add(foldersItem);
        _menu.Items.Add(new ToolStripMenuItem("보안 파일 편집", null, (_, _) => ShowEditor()));
        _menu.Items.Add(new ToolStripSeparator());
        var startupItem = new ToolStripMenuItem("Run at startup");
        startupItem.Click += (_, _) => ToggleRunAtStartup(startupItem);
        _menu.Items.Add(startupItem);
        // 레지스트리를 밖에서 바꿨을 수도 있으므로 메뉴를 열 때마다 실제 상태로 체크 표시를 맞춘다.
        _menu.Opening += (_, _) => startupItem.Checked = SafeIsStartupEnabled();
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(new ToolStripMenuItem("정보", null, (_, _) => ShowAbout()));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(new ToolStripMenuItem("종료", null, (_, _) => ExitApp()));

        _trayIcon = new NotifyIcon
        {
            Icon = AppIcons.CreateTrayIcon(),
            Text = "보안 폴더",
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _trayIcon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ShowFolders();
        };

        _store = new FolderStore();
        _watcher = new FolderWatcherService();
        _watcher.Failed += (path, message) => _ui.Post(_ => ShowBalloon($"{message}\n{path}", ToolTipIcon.Warning), null);
        _store.Changed += (_, _) => _watcher.SetFolders(_store.Folders);
        _watcher.SetFolders(_store.Folders);
    }

    private void ShowBalloon(string text, ToolTipIcon icon)
    {
        if (!_trayIcon.Visible)
            return;
        _trayIcon.ShowBalloonTip(5000, "보안 폴더", text, icon);
    }

    private static bool SafeIsStartupEnabled()
    {
        try
        {
            return StartupRegistration.IsEnabled();
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>"Run at startup": 체크 안 됨 → 레지스트리에 등록, 체크됨 → 등록 해제.</summary>
    private static void ToggleRunAtStartup(ToolStripMenuItem item)
    {
        try
        {
            if (item.Checked)
                StartupRegistration.Disable();
            else
                StartupRegistration.Enable();
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            MessageBox.Show($"시작 프로그램 설정을 바꾸지 못했습니다.\n\n{ex.Message}", "보안 폴더",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        item.Checked = SafeIsStartupEnabled();
    }

    private void ShowFolders() => ShowSingle(ref _foldersForm, () => new FoldersForm(_store));

    private void ShowEditor() => ShowSingle(ref _editorForm, () => new EditorForm());

    private void ShowAbout() => ShowSingle(ref _aboutForm, () => new AboutForm());

    /// <summary>창을 하나만 띄운다. 이미 열려 있으면 앞으로 가져온다.</summary>
    private static void ShowSingle<T>(ref T? form, Func<T> create) where T : Form
    {
        if (form == null || form.IsDisposed)
        {
            form = create();
            form.Show();
        }
        if (form.WindowState == FormWindowState.Minimized)
            form.WindowState = FormWindowState.Normal;
        form.Activate();
    }

    private void ExitApp()
    {
        // 편집 중인 내용이 있으면 저장 여부를 묻고, 취소하면 종료하지 않는다.
        foreach (Form form in new Form?[] { _editorForm, _foldersForm, _aboutForm }.OfType<Form>().Where(f => !f.IsDisposed))
        {
            form.Close();
            if (!form.IsDisposed && form.Visible)
                return;
        }
        ExitThread();
    }

    protected override void ExitThreadCore()
    {
        _trayIcon.Visible = false;
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _watcher.Dispose();
            _trayIcon.Dispose();
            _menu.Dispose();
        }
        base.Dispose(disposing);
    }
}
