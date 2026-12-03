using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace SecFolder;

/// <summary>GitHub Release 의 첨부 파일.</summary>
internal sealed record ReleaseAsset(string Name, string DownloadUrl, long Size, string? Sha256);

/// <summary>GitHub 의 최신 릴리스 정보.</summary>
internal sealed record ReleaseInfo(Version Version, string Tag, string PageUrl, string Notes, ReleaseAsset? Zip, ReleaseAsset? Msix);

internal sealed class UpdateException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// GitHub Releases 에서 최신 버전을 확인하고 내려받아 설치한다.
/// - ZIP 배포(단일 파일 exe): 실행 중인 exe 를 새 exe 로 바꾸고 다시 시작한다.
///   (실행 중인 exe 는 지울 수 없지만 이름은 바꿀 수 있다: 현재 exe → .old, 새 exe → 원래 이름)
/// - MSIX 설치: 새 .msix 를 내려받아 Windows 앱 설치 관리자로 연다.
/// </summary>
internal static class Updater
{
    public const string Repository = "stjeong/SecFolder";
    public const string UpdatedArgument = "--updated";

    public static string LatestReleasePage => $"https://github.com/{Repository}/releases/latest";

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SecFolder-Updater");
        return client;
    }

    /// <summary>현재 실행 중인 버전 (X.Y.Z).</summary>
    public static Version CurrentVersion
    {
        get
        {
            Version v = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
        }
    }

    private static string ExePath => Environment.ProcessPath ?? Application.ExecutablePath;

    private static string BackupPath => ExePath + ".old";

    /// <summary>MSIX 패키지로 설치되어 실행 중인지.</summary>
    public static bool IsPackaged
    {
        get
        {
            int length = 0;
            // 패키지가 없으면 APPMODEL_ERROR_NO_PACKAGE(15700), 있으면 버퍼 부족(122)을 돌려준다.
            return GetCurrentPackageFullName(ref length, IntPtr.Zero) != AppModelErrorNoPackage;
        }
    }

    private const int AppModelErrorNoPackage = 15700;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref int packageFullNameLength, IntPtr packageFullName);

    /// <summary>
    /// exe 를 스스로 바꿀 수 있는 형태(단일 파일 게시본)인지. 개발 빌드(exe + dll)는 exe 만 바꾸면 안 된다.
    /// </summary>
    public static bool IsSingleFileApp =>
        !File.Exists(Path.Combine(AppContext.BaseDirectory, Assembly.GetExecutingAssembly().GetName().Name + ".dll"));

    public static async Task<ReleaseInfo> GetLatestReleaseAsync(CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");

        using var response = await Http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new UpdateException("GitHub에 게시된 릴리스가 아직 없습니다.");
        if (response.StatusCode == HttpStatusCode.Forbidden)
            throw new UpdateException("GitHub API 요청 한도를 넘었습니다. 잠시 후 다시 시도하세요.");
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        JsonElement root = doc.RootElement;

        string tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out Version? version))
            throw new UpdateException($"릴리스 태그에서 버전을 읽을 수 없습니다: {tag}");
        version = new Version(version.Major, version.Minor, Math.Max(version.Build, 0));

        string page = root.TryGetProperty("html_url", out var url) ? url.GetString() ?? LatestReleasePage : LatestReleasePage;
        string notes = root.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "";

        ReleaseAsset? zip = null, msix = null;
        if (root.TryGetProperty("assets", out var assets))
        {
            foreach (JsonElement a in assets.EnumerateArray())
            {
                string name = a.GetProperty("name").GetString() ?? "";
                string? digest = a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
                var asset = new ReleaseAsset(
                    name,
                    a.GetProperty("browser_download_url").GetString() ?? "",
                    a.GetProperty("size").GetInt64(),
                    digest != null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..] : null);

                if (name.EndsWith("-win-x64.zip", StringComparison.OrdinalIgnoreCase))
                    zip = asset;
                else if (name.EndsWith("-x64.msix", StringComparison.OrdinalIgnoreCase))
                    msix = asset;
            }
        }

        return new ReleaseInfo(version, tag, page, notes, zip, msix);
    }

    /// <summary>
    /// 첨부 파일을 임시 폴더로 내려받는다. GitHub 가 SHA-256 다이제스트를 주면 대조한다.
    /// progress: 0~100 (전체 크기를 모르면 -1)
    /// </summary>
    public static async Task<string> DownloadAsync(ReleaseAsset asset, IProgress<int> progress, CancellationToken ct)
    {
        string dir = Path.Combine(Path.GetTempPath(), "SecFolder-update");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, Path.GetFileName(asset.Name));

        using var response = await Http.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        long total = response.Content.Headers.ContentLength ?? asset.Size;

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var source = await response.Content.ReadAsStreamAsync(ct))
        await using (var target = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            byte[] buffer = new byte[81920];
            long done = 0;
            int lastPercent = -2;
            int read;
            // 다운로드가 멈추면 끝없이 기다리지 않도록 읽기마다 제한 시간을 둔다.
            while ((read = await ReadWithTimeoutAsync(source, buffer, ct)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), ct);
                sha.AppendData(buffer, 0, read);
                done += read;
                int percent = total > 0 ? (int)(done * 100 / total) : -1;
                if (percent != lastPercent)
                {
                    lastPercent = percent;
                    progress.Report(percent);
                }
            }
        }

        if (asset.Sha256 != null)
        {
            string actual = Convert.ToHexString(sha.GetHashAndReset());
            if (!actual.Equals(asset.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(path);
                throw new UpdateException("내려받은 파일의 SHA-256 값이 GitHub에 기록된 값과 다릅니다. 설치하지 않았습니다.");
            }
        }
        return path;
    }

    private static async Task<int> ReadWithTimeoutAsync(Stream source, byte[] buffer, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            return await source.ReadAsync(buffer, timeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new UpdateException("다운로드가 60초 동안 진행되지 않아 중단했습니다.");
        }
    }

    /// <summary>
    /// ZIP 의 SecFolder.exe 로 실행 중인 exe 를 바꾼다. 실패하면 원래 exe 를 되돌려 놓는다.
    /// 성공 후에는 <see cref="RestartUpdated"/> 로 새 exe 를 실행하고 이 프로세스를 끝내야 한다.
    /// </summary>
    public static void ReplaceExecutableFromZip(string zipPath, Version expectedVersion)
    {
        string exe = ExePath;
        string newExe = exe + ".new";

        using (ZipArchive zip = ZipFile.OpenRead(zipPath))
        {
            ZipArchiveEntry entry = zip.Entries.FirstOrDefault(e =>
                    e.Name.Equals(Path.GetFileName(exe), StringComparison.OrdinalIgnoreCase))
                ?? zip.Entries.FirstOrDefault(e => e.Name.Equals("SecFolder.exe", StringComparison.OrdinalIgnoreCase))
                ?? throw new UpdateException("ZIP 파일 안에 SecFolder.exe 가 없습니다.");
            entry.ExtractToFile(newExe, overwrite: true);
        }

        // 내려받은 exe 의 버전이 릴리스 버전과 맞는지 확인
        string? productVersion = FileVersionInfo.GetVersionInfo(newExe).ProductVersion;
        if (productVersion == null || !Version.TryParse(productVersion.Split('+')[0], out Version? fileVersion) ||
            new Version(fileVersion.Major, fileVersion.Minor, Math.Max(fileVersion.Build, 0)) != expectedVersion)
        {
            File.Delete(newExe);
            throw new UpdateException($"내려받은 exe 의 버전({productVersion})이 릴리스 버전({expectedVersion})과 다릅니다.");
        }

        File.Move(exe, BackupPath, overwrite: true);
        try
        {
            File.Move(newExe, exe);
        }
        catch
        {
            File.Move(BackupPath, exe, overwrite: true);
            throw;
        }
    }

    /// <summary>바뀐 exe 를 실행한다. 새 프로세스는 이 프로세스가 끝날 때까지 기다렸다가 시작한다.</summary>
    public static void RestartUpdated()
    {
        Process.Start(new ProcessStartInfo(ExePath)
        {
            ArgumentList = { UpdatedArgument },
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(ExePath)!,
        })?.Dispose();
    }

    /// <summary>MSIX 파일을 Windows 앱 설치 관리자로 연다.</summary>
    public static void OpenInstaller(string msixPath) =>
        Process.Start(new ProcessStartInfo(msixPath) { UseShellExecute = true })?.Dispose();

    public static void OpenReleasePage(string url) =>
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();

    /// <summary>
    /// 지난 업데이트에서 남은 이전 exe 를 지운다. justUpdated 이면 내려받은 파일도 지운다.
    /// (MSIX 는 설치 관리자가 파일을 쓰는 중일 수 있어 그 경우엔 임시 폴더를 남겨 둔다.) 실패해도 무시한다.
    /// </summary>
    public static void CleanupAfterUpdate(bool justUpdated)
    {
        try
        {
            if (File.Exists(BackupPath))
                File.Delete(BackupPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        if (!justUpdated)
            return;
        try
        {
            string dir = Path.Combine(Path.GetTempPath(), "SecFolder-update");
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
