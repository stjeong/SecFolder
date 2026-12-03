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

    /// <param name="justUpdated">업데이트 후 다시 시작된 경우 true: 알림을 띄운다.</param>
    public TrayAppContext(bool justUpdated = false)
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
        _updateItem = new ToolStripMenuItem(UpdateMenuText, null, (_, _) => CheckForUpdates());
        _menu.Items.Add(_updateItem);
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

        if (justUpdated)
            ShowBalloon($"버전 {Updater.CurrentVersion}(으)로 업데이트되었습니다.", ToolTipIcon.Info);

        // 새 버전 확인: 시작 직후 한 번(비동기), 그 뒤 실행 중에는 하루마다.
        _updateCheckTimer = new System.Windows.Forms.Timer { Interval = (int)UpdateCheckInterval.TotalMilliseconds };
        _updateCheckTimer.Tick += (_, _) => CheckForUpdatesInBackground();
        _updateCheckTimer.Start();
        CheckForUpdatesInBackground();
    }

    private const string UpdateMenuText = "최신 버전 업데이트";
    private static readonly TimeSpan UpdateCheckInterval = TimeSpan.FromDays(1);

    private readonly ToolStripMenuItem _updateItem;
    private readonly System.Windows.Forms.Timer _updateCheckTimer;
    private bool _backgroundCheckRunning;

    /// <summary>
    /// GitHub 에 새 버전이 있는지 조용히 확인해 메뉴 표시만 바꾼다.
    /// 네트워크 오류 등은 사용자를 방해하지 않도록 무시하고 다음 확인 때 다시 시도한다.
    /// </summary>
    private async void CheckForUpdatesInBackground()
    {
        if (_backgroundCheckRunning)
            return;
        _backgroundCheckRunning = true;
        try
        {
            ReleaseInfo latest = await Updater.GetLatestReleaseAsync(CancellationToken.None);
            SetUpdateAvailable(latest.Version > Updater.CurrentVersion ? latest.Version : null);
        }
        catch (Exception ex) when (ex is UpdateException or HttpRequestException or TaskCanceledException
                                       or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // 조용히 무시
        }
        finally
        {
            _backgroundCheckRunning = false;
        }
    }

    /// <summary>새 버전이 있으면 메뉴에 "*" 를 붙이고, 없으면(null) 뗀다.</summary>
    private void SetUpdateAvailable(Version? newVersion)
    {
        _updateItem.Text = newVersion == null ? UpdateMenuText : UpdateMenuText + " *";
        _updateItem.ToolTipText = newVersion == null ? "" : $"새 버전 {newVersion}이(가) 있습니다.";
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
        if (CloseAllWindows())
            ExitThread();
    }

    /// <summary>
    /// 열린 창을 모두 닫는다. 편집 중인 내용이 있으면 저장 여부를 묻고,
    /// 사용자가 취소하면 false.
    /// </summary>
    private bool CloseAllWindows()
    {
        foreach (Form form in new Form?[] { _editorForm, _foldersForm, _aboutForm }.OfType<Form>().Where(f => !f.IsDisposed))
        {
            form.Close();
            if (!form.IsDisposed && form.Visible)
                return false;
        }
        return true;
    }

    private UpdateProgressForm? _updateForm;

    /// <summary>"최신 버전 업데이트": GitHub 최신 릴리스를 확인하고 내려받아 설치한다.</summary>
    private async void CheckForUpdates()
    {
        if (_updateForm != null && !_updateForm.IsDisposed)
        {
            _updateForm.Activate();
            return;
        }

        var form = _updateForm = new UpdateProgressForm();
        form.SetStatus("최신 버전을 확인하는 중...");
        form.Show();
        CancellationToken ct = form.Token;

        try
        {
            ReleaseInfo latest = await Updater.GetLatestReleaseAsync(ct);
            Version current = Updater.CurrentVersion;
            SetUpdateAvailable(latest.Version > current ? latest.Version : null);

            if (latest.Version <= current)
            {
                form.Finish();
                ShowMessage($"최신 버전을 사용 중입니다.\n\n현재 버전: {current}\nGitHub 최신 버전: {latest.Version}", MessageBoxIcon.Information);
                return;
            }

            bool packaged = Updater.IsPackaged;
            ReleaseAsset? asset = packaged ? latest.Msix : latest.Zip;
            string? blocker =
                asset == null ? $"릴리스 {latest.Tag}에 {(packaged ? "MSIX" : "ZIP")} 파일이 없습니다."
                : !packaged && !Updater.IsSingleFileApp ? "개발 빌드(exe + dll)에서는 자동 업데이트를 할 수 없습니다."
                : null;
            if (blocker != null)
            {
                form.Finish();
                AskOpenReleasePage($"새 버전 {latest.Version}이(가) 있지만 자동으로 설치할 수 없습니다.\n\n{blocker}", latest.PageUrl);
                return;
            }

            string notes = latest.Notes.Length > 600 ? latest.Notes[..600] + "..." : latest.Notes;
            string question = $"새 버전이 있습니다.\n\n현재 버전: {current}\n최신 버전: {latest.Version}\n\n" +
                              (notes.Length > 0 ? $"{notes}\n\n" : "") +
                              (packaged
                                  ? "내려받아 Windows 앱 설치 관리자로 설치할까요?"
                                  : "내려받아 설치할까요? 설치가 끝나면 프로그램이 다시 시작됩니다.");
            if (MessageBox.Show(form, question, "최신 버전 업데이트", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                form.Finish();
                return;
            }

            form.SetStatus($"{asset!.Name} 내려받는 중...");
            form.SetProgress(0);
            string file = await Updater.DownloadAsync(asset, new Progress<int>(form.SetProgress), ct);

            if (packaged)
            {
                form.Finish();
                Updater.OpenInstaller(file);
                return;
            }

            form.SetStatus("설치하는 중...");
            form.SetProgress(-1);
            form.DisableCancel();

            // exe 를 바꾸기 전에 창을 닫는다(편집 중이면 저장 여부를 묻는다). 취소하면 업데이트도 멈춘다.
            if (!CloseAllWindows())
            {
                form.Finish();
                ShowMessage("열린 창을 닫지 않아 업데이트를 취소했습니다.", MessageBoxIcon.Information);
                return;
            }

            Updater.ReplaceExecutableFromZip(file, latest.Version);
            Updater.RestartUpdated();
            form.Finish();
            ExitThread();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            form.Finish();
        }
        catch (Exception ex) when (ex is UpdateException or HttpRequestException or TaskCanceledException
                                       or IOException or UnauthorizedAccessException or InvalidDataException
                                       or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException
                                       or System.ComponentModel.Win32Exception)
        {
            form.Finish();
            string message = ex switch
            {
                UpdateException => ex.Message,
                UnauthorizedAccessException => $"프로그램 폴더에 쓸 권한이 없습니다. 관리자 권한으로 실행하거나 직접 내려받아 바꿔 주세요.\n\n{ex.Message}",
                TaskCanceledException => "GitHub 응답이 없어 시간 초과되었습니다.",
                _ => ex.Message,
            };
            AskOpenReleasePage($"업데이트에 실패했습니다.\n\n{message}", Updater.LatestReleasePage);
        }
        finally
        {
            _updateForm = null;
        }
    }

    private static void ShowMessage(string text, MessageBoxIcon icon) =>
        MessageBox.Show(text, "최신 버전 업데이트", MessageBoxButtons.OK, icon);

    private static void AskOpenReleasePage(string text, string url)
    {
        if (MessageBox.Show($"{text}\n\nGitHub 릴리스 페이지를 열까요?", "최신 버전 업데이트",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
        {
            try
            {
                Updater.OpenReleasePage(url);
            }
            catch (System.ComponentModel.Win32Exception)
            {
            }
        }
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
            _updateCheckTimer.Dispose();
            _watcher.Dispose();
            _trayIcon.Dispose();
            _menu.Dispose();
        }
        base.Dispose(disposing);
    }
}
