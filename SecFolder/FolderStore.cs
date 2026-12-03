using System.Text.Json;

namespace SecFolder;

/// <summary>보안 폴더 목록을 %AppData%\SecFolder\folders.json 에 보관한다.</summary>
internal sealed class FolderStore
{
    private readonly string _filePath;
    private readonly List<string> _folders = new();

    public event EventHandler? Changed;

    public FolderStore()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SecFolder");
        Directory.CreateDirectory(dir);
        _filePath = Path.Combine(dir, "folders.json");
        Load();
    }

    public IReadOnlyList<string> Folders => _folders;

    public static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    public bool Contains(string path) =>
        _folders.Contains(Normalize(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>폴더를 추가한다. 이미 있으면 false.</summary>
    public bool Add(string path)
    {
        string normalized = Normalize(path);
        if (Contains(normalized))
            return false;
        _folders.Add(normalized);
        SaveAndNotify();
        return true;
    }

    public void Remove(IEnumerable<string> paths)
    {
        var targets = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
        if (_folders.RemoveAll(targets.Contains) > 0)
            SaveAndNotify();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_filePath))
                return;
            var list = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(_filePath));
            if (list == null)
                return;
            foreach (string path in list.Where(p => !string.IsNullOrWhiteSpace(p)))
            {
                string normalized = Normalize(path);
                if (!_folders.Contains(normalized, StringComparer.OrdinalIgnoreCase))
                    _folders.Add(normalized);
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or ArgumentException)
        {
            // 손상된 설정은 무시하고 빈 목록으로 시작한다.
        }
    }

    private void SaveAndNotify()
    {
        File.WriteAllText(_filePath, JsonSerializer.Serialize(_folders, new JsonSerializerOptions { WriteIndented = true }));
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
