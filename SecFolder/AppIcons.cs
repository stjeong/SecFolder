namespace SecFolder;

/// <summary>
/// 폴더 + 자물쇠 아이콘(app.ico, 16~256px 여러 크기 포함).
/// 아이콘은 tools\make-icon.ps1 로 생성한다.
/// </summary>
internal static class AppIcons
{
    private const string ResourceName = "SecFolder.app.ico";

    private static Icon? _window;

    /// <summary>창 아이콘. 여러 크기를 담고 있어 WinForms 가 제목 표시줄/작업 표시줄에 맞는 크기를 고른다.</summary>
    public static Icon Window => _window ??= Load();

    /// <summary>트레이 아이콘: 현재 시스템 작은 아이콘 크기에 맞는 이미지를 고른다.</summary>
    public static Icon CreateTrayIcon()
    {
        using var stream = OpenStream();
        return new Icon(stream, SystemInformation.SmallIconSize);
    }

    /// <summary>지정한 픽셀 크기의 비트맵(정보 대화 상자 등).</summary>
    public static Bitmap CreateBitmap(int size)
    {
        using var stream = OpenStream();
        using var icon = new Icon(stream, size, size);
        return icon.ToBitmap();
    }

    private static Icon Load()
    {
        using var stream = OpenStream();
        return new Icon(stream);
    }

    private static Stream OpenStream() =>
        typeof(AppIcons).Assembly.GetManifestResourceStream(ResourceName)
        ?? throw new InvalidOperationException($"리소스를 찾을 수 없습니다: {ResourceName}");
}
