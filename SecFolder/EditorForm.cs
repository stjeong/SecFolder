using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SecFolder;

/// <summary>"보안 파일 편집" 창: 보안 파일을 복호화해 편집하고, 다시 암호화해 저장한다.</summary>
internal sealed class EditorForm : DpiAwareForm
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly TextBox _editor;
    private readonly Label _pathLabel;

    private string? _currentPath;
    private Encoding _encoding = new UTF8Encoding(false);
    private bool _useLfOnly;
    private bool _dirty;
    private bool _loading;

    public EditorForm()
    {
        BeginScaledLayout();

        ClientSize = new Size(760, 520);
        LogicalMinimumClientSize = new Size(420, 240);
        KeyPreview = true;

        var openButton = CreateButton("열기...", (_, _) => OpenFile());
        var saveButton = CreateButton("저장", (_, _) => SaveFile());

        _pathLabel = new Label
        {
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(8, 3, 3, 3),
            AutoEllipsis = true,
        };

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Margin = new Padding(0, 0, 0, 3),
        };
        toolbar.Controls.Add(openButton);
        toolbar.Controls.Add(saveButton);
        toolbar.Controls.Add(_pathLabel);

        _editor = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            AcceptsReturn = true,
            AcceptsTab = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            MaxLength = 0,
            Font = new Font("Consolas", 10F),
            HideSelection = false,
        };
        _editor.TextChanged += (_, _) =>
        {
            if (_loading || _dirty)
                return;
            _dirty = true;
            UpdateTitle();
        };

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(6),
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.Controls.Add(toolbar, 0, 0);
        root.Controls.Add(_editor, 0, 1);

        Controls.Add(root);

        EndScaledLayout();
        UpdateTitle();
    }

    private static Button CreateButton(string text, EventHandler onClick)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 2, 10, 2),
            UseVisualStyleBackColor = true,
        };
        button.Click += onClick;
        return button;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.O:
                OpenFile();
                return true;
            case Keys.Control | Keys.S:
                SaveFile();
                return true;
            case Keys.Control | Keys.A when _editor.Focused:
                _editor.SelectAll();
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void UpdateTitle()
    {
        string name = _currentPath == null ? "새 파일" : Path.GetFileName(_currentPath);
        Text = $"{(_dirty ? "*" : "")}{name} - 보안 파일 편집";
        _pathLabel.Text = _currentPath ?? "";
    }

    /// <summary>저장하지 않은 변경이 있으면 저장 여부를 묻는다. 계속 진행해도 되면 true.</summary>
    private bool ConfirmDiscard()
    {
        if (!_dirty)
            return true;

        var result = MessageBox.Show(this, "변경 내용을 저장할까요?", "보안 파일 편집",
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        return result switch
        {
            DialogResult.Yes => SaveFile(),
            DialogResult.No => true,
            _ => false,
        };
    }

    private void OpenFile()
    {
        if (!ConfirmDiscard())
            return;

        using var dialog = new OpenFileDialog
        {
            Title = "보안 파일 열기",
            Filter = "모든 파일 (*.*)|*.*",
            CheckFileExists = true,
        };
        if (_currentPath != null)
            dialog.InitialDirectory = Path.GetDirectoryName(_currentPath);
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        string path = dialog.FileName;
        byte[] content;
        try
        {
            content = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowError($"파일을 읽을 수 없습니다.\n\n{ex.Message}");
            return;
        }

        if (!SecureFile.HasHeader(content))
        {
            MessageBox.Show(this, "올바르지 않은 형식입니다.\n\n보안 파일(암호화된 파일)만 열 수 있습니다.",
                "보안 파일 편집", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        byte[] plain;
        try
        {
            plain = SecureFile.Decrypt(content);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or InvalidDataException)
        {
            ShowError($"복호화에 실패했습니다. 다른 사용자 계정이나 다른 PC에서 암호화된 파일일 수 있습니다.\n\n{ex.Message}");
            return;
        }

        string text = DecodeText(plain, out _encoding);
        _useLfOnly = text.Contains('\n') && !text.Contains("\r\n");

        _loading = true;
        try
        {
            // TextBox 는 CRLF 만 줄바꿈으로 표시하므로 LF 를 CRLF 로 맞춘다. 저장할 때 원래대로 되돌린다.
            _editor.Text = _useLfOnly ? text.Replace("\n", "\r\n") : text;
            _editor.SelectionStart = 0;
            _editor.ScrollToCaret();
        }
        finally
        {
            _loading = false;
        }

        _currentPath = path;
        _dirty = false;
        UpdateTitle();
    }

    /// <summary>저장에 성공하면 true.</summary>
    private bool SaveFile()
    {
        string? path = _currentPath;
        if (path == null)
        {
            using var dialog = new SaveFileDialog
            {
                Title = "보안 파일 저장",
                Filter = "모든 파일 (*.*)|*.*",
                OverwritePrompt = true,
            };
            if (dialog.ShowDialog(this) != DialogResult.OK)
                return false;
            path = dialog.FileName;
        }

        string text = _editor.Text;
        if (_useLfOnly)
            text = text.Replace("\r\n", "\n");

        try
        {
            byte[] preamble = _encoding.GetPreamble();
            byte[] body = _encoding.GetBytes(text);
            byte[] plain = new byte[preamble.Length + body.Length];
            preamble.CopyTo(plain, 0);
            body.CopyTo(plain, preamble.Length);

            File.WriteAllBytes(path, SecureFile.Encrypt(plain));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or EncoderFallbackException)
        {
            ShowError($"저장에 실패했습니다.\n\n{ex.Message}");
            return false;
        }

        _currentPath = path;
        _dirty = false;
        UpdateTitle();
        return true;
    }

    /// <summary>BOM 이 있으면 그 인코딩, 없으면 UTF-8, UTF-8 이 아니면 시스템 ANSI 코드 페이지(예: CP949)로 해석한다.</summary>
    private static string DecodeText(byte[] bytes, out Encoding encoding)
    {
        using (var reader = new StreamReader(new MemoryStream(bytes), Utf8NoBom, detectEncodingFromByteOrderMarks: true))
        {
            try
            {
                string text = reader.ReadToEnd();
                encoding = reader.CurrentEncoding is UTF8Encoding && !HasUtf8Bom(bytes)
                    ? new UTF8Encoding(false)
                    : reader.CurrentEncoding;
                return text;
            }
            catch (DecoderFallbackException)
            {
                // UTF-8 이 아님: 아래에서 ANSI 코드 페이지로 해석
            }
        }

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        encoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.ANSICodePage);
        return encoding.GetString(bytes);
    }

    private static bool HasUtf8Bom(byte[] bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;

    private void ShowError(string message) =>
        MessageBox.Show(this, message, "보안 파일 편집", MessageBoxButtons.OK, MessageBoxIcon.Error);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!e.Cancel && !ConfirmDiscard())
            e.Cancel = true;
    }
}
