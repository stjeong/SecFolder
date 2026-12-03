using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace SecFolder;

/// <summary>
/// 보안 폴더의 파일 생성/변경을 감지해 보안 헤더가 없는 파일을 암호화한다.
/// 변경이 연달아 일어나는 동안에는 기다렸다가, 그 보안 폴더(하위 폴더 포함)에서
/// 마지막 변경 후 <see cref="QuietPeriodMs"/> 동안 새 변경이 없을 때 모아 둔 파일을 처리한다.
/// </summary>
internal sealed class FolderWatcherService : IDisposable
{
    /// <summary>보안 폴더가 이 시간 동안 조용해야 암호화를 시작한다.</summary>
    private const long QuietPeriodMs = 500;
    private const long RetryDelayMs = 1000;
    /// <summary>이만큼(약 2분) 재시도해도 열지 못하면 사용자에게 한 번 알린다. 재시도는 계속한다.</summary>
    private const int WarnAfterAttempts = 120;
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;

    /// <param name="Root">파일이 속한 보안 폴더</param>
    /// <param name="NotBeforeMs">재시도 대기: 이 시각(TickCount64) 전에는 처리하지 않는다</param>
    /// <param name="Attempts">파일이 잠겨 있어 다시 시도한 횟수</param>
    /// <param name="Seq">이벤트마다 바뀌는 번호. 처리 중 새 이벤트가 들어왔는지 구별한다.</param>
    private readonly record struct Pending(string Root, long NotBeforeMs, int Attempts, long Seq);

    private enum Outcome { Done, Retry }

    private readonly Dictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Pending> _pending = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>보안 폴더별 마지막 변경 이벤트 시각(Environment.TickCount64).</summary>
    private readonly ConcurrentDictionary<string, long> _lastEventMs = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>
    /// 이 서비스가 방금 암호화해 쓴 파일과 그 시각. 그 쓰기로 생긴 이벤트가
    /// 조용한 시간을 다시 세게 만들지 않도록 한다(대기열에는 들어가지만 헤더가 있어 곧바로 끝난다).
    /// </summary>
    private readonly ConcurrentDictionary<string, long> _selfWrites = new(StringComparer.OrdinalIgnoreCase);
    private const long SelfWriteWindowMs = 1000;
    private readonly System.Threading.Timer _timer;
    private long _seq;
    private int _busy;
    private volatile bool _disposed;

    /// <summary>파일을 암호화했을 때. 백그라운드 스레드에서 호출된다.</summary>
    public event Action<string>? FileEncrypted;

    /// <summary>오류가 났을 때 (대상 경로, 메시지). 백그라운드 스레드에서 호출될 수 있다.</summary>
    public event Action<string, string>? Failed;

    public FolderWatcherService()
    {
        _timer = new System.Threading.Timer(_ => ProcessPending(), null, 100, 100);
    }

    /// <summary>감시 대상 폴더를 주어진 목록과 같게 맞춘다. UI 스레드에서 호출.</summary>
    public void SetFolders(IEnumerable<string> folders)
    {
        var wanted = new HashSet<string>(folders, StringComparer.OrdinalIgnoreCase);

        foreach (string removed in _watchers.Keys.Where(k => !wanted.Contains(k)).ToList())
        {
            _watchers[removed].Dispose();
            _watchers.Remove(removed);
            _lastEventMs.TryRemove(removed, out _);
            foreach (var (path, pending) in _pending)
            {
                if (string.Equals(pending.Root, removed, StringComparison.OrdinalIgnoreCase))
                    _pending.TryRemove(path, out _);
            }
        }

        foreach (string folder in wanted.Where(f => !_watchers.ContainsKey(f)))
        {
            try
            {
                _watchers[folder] = CreateWatcher(folder);
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
            {
                Failed?.Invoke(folder, $"폴더를 감시할 수 없습니다: {ex.Message}");
            }
        }
    }

    private FileSystemWatcher CreateWatcher(string folder)
    {
        var watcher = new FileSystemWatcher(folder)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            InternalBufferSize = 64 * 1024,
        };
        watcher.Created += (_, e) => Enqueue(folder, e.FullPath);
        watcher.Changed += (_, e) => Enqueue(folder, e.FullPath);
        watcher.Renamed += (_, e) => Enqueue(folder, e.FullPath);
        // 삭제는 암호화 대상이 아니지만 "변화"이므로 조용한 시간을 다시 센다.
        watcher.Deleted += (_, _) => Touch(folder);
        watcher.Error += (_, e) =>
        {
            Failed?.Invoke(folder, $"감시 오류: {e.GetException().Message}");
            try
            {
                watcher.EnableRaisingEvents = false;
                watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or ObjectDisposedException)
            {
                // 폴더가 사라진 경우 등: 프로그램 재시작 또는 목록 변경 시 다시 시도된다.
            }
        };
        watcher.EnableRaisingEvents = true;
        return watcher;
    }

    private void Touch(string root) => _lastEventMs[root] = Environment.TickCount64;

    private bool IsSelfWrite(string path) =>
        _selfWrites.TryGetValue(path, out long at) && Environment.TickCount64 - at < SelfWriteWindowMs;

    private void Enqueue(string root, string path)
    {
        if (!IsSelfWrite(path))
            Touch(root);
        long seq = Interlocked.Increment(ref _seq);
        // 새 변경이 오면 재시도 대기는 없애고, 폴더가 조용해지기를 기다리는 것만 남긴다.
        _pending.AddOrUpdate(path,
            _ => new Pending(root, 0, 0, seq),
            (_, p) => p with { NotBeforeMs = 0, Seq = seq });
    }

    /// <summary>보안 폴더에서 마지막 변경 후 QuietPeriodMs 가 지났는지.</summary>
    private bool IsQuiet(string root, long nowMs) =>
        !_lastEventMs.TryGetValue(root, out long last) || nowMs - last >= QuietPeriodMs;

    private void ProcessPending()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1)
            return;
        try
        {
            foreach (var (path, at) in _selfWrites)
            {
                if (Environment.TickCount64 - at >= SelfWriteWindowMs)
                    _selfWrites.TryRemove(new KeyValuePair<string, long>(path, at));
            }

            foreach (var (path, pending) in _pending)
            {
                if (_disposed)
                    return;

                // 파일마다 다시 확인: 처리하는 도중 같은 폴더에 새 변경이 오면 거기서 멈추고 다시 기다린다.
                long now = Environment.TickCount64;
                if (now < pending.NotBeforeMs || !IsQuiet(pending.Root, now))
                    continue;

                Outcome outcome = TryEncrypt(path);

                if (outcome == Outcome.Retry)
                {
                    // 독점으로 열 수 없음: 1초 뒤 다시 시도한다. 성공하거나 파일이 없어질 때까지 계속한다.
                    // 오래 걸리면 한 번만 알린다.
                    int attempts = pending.Attempts + 1;
                    if (attempts == WarnAfterAttempts)
                        Failed?.Invoke(path, "다른 프로그램이 파일을 사용 중이라 아직 암호화하지 못했습니다. 계속 다시 시도합니다.");

                    // 처리 중 새 이벤트가 들어와 값이 바뀌었으면 새 값을 그대로 둔다.
                    _pending.TryUpdate(path,
                        pending with { NotBeforeMs = Environment.TickCount64 + RetryDelayMs, Attempts = attempts },
                        pending);
                }
                else
                {
                    _pending.TryRemove(new KeyValuePair<string, Pending>(path, pending));
                }
            }
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    private Outcome TryEncrypt(string path)
    {
        try
        {
            if (!File.Exists(path))
                return Outcome.Done; // 삭제되었거나 디렉터리

            // 독점으로 연다(FileShare.None): 이 핸들을 닫을 때까지 다른 프로그램은 파일을 열거나
            // 수정·이름 변경·삭제할 수 없다. 이미 다른 프로그램이 열고 있으면 공유 위반으로 실패한다.
            FileStream fs;
            try
            {
                fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException ex) when (IsSharingViolation(ex))
            {
                return Outcome.Retry;
            }
            using var _ = fs;

            // 빈 파일은 보호할 내용이 없다. 내용이 써지면 Changed 이벤트로 다시 들어온다.
            if (fs.Length == 0)
                return Outcome.Done;

            byte[] header = new byte[SecureFile.HeaderLength];
            int read = fs.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            if (read == header.Length && SecureFile.HasHeader(header))
                return Outcome.Done; // 이미 암호화된 파일

            fs.Position = 0;
            byte[] plain = new byte[checked((int)fs.Length)];
            fs.ReadExactly(plain);

            byte[] encrypted = SecureFile.Encrypt(plain);

            _selfWrites[path] = Environment.TickCount64;
            try
            {
                OverwriteAll(fs, encrypted);
            }
            catch (IOException writeError)
            {
                // 디스크 공간 부족 등으로 쓰다가 실패: 아직 핸들을 쥐고 있으므로 원래 내용을 되돌려 놓는다.
                try
                {
                    OverwriteAll(fs, plain);
                    Failed?.Invoke(path, $"암호화한 내용을 쓰지 못해 원래 내용으로 되돌렸습니다: {writeError.Message}");
                }
                catch (IOException)
                {
                    Failed?.Invoke(path, $"암호화한 내용을 쓰지 못했고 원래 내용도 되돌리지 못했습니다: {writeError.Message}");
                }
                return Outcome.Done;
            }

            FileEncrypted?.Invoke(path);
            return Outcome.Done;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return Outcome.Done;
        }
        catch (IOException ex)
        {
            // 공유 위반이 아닌 입출력 오류(장치 오류 등)는 다시 시도해도 같은 결과일 가능성이 높아 알리고 끝낸다.
            Failed?.Invoke(path, ex.Message);
            return Outcome.Done;
        }
        catch (OverflowException)
        {
            Failed?.Invoke(path, "파일이 너무 커서 암호화할 수 없습니다.");
            return Outcome.Done;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or CryptographicException)
        {
            Failed?.Invoke(path, ex.Message);
            return Outcome.Done;
        }
    }

    private static bool IsSharingViolation(IOException ex)
    {
        int code = ex.HResult & 0xFFFF;
        return code is ErrorSharingViolation or ErrorLockViolation;
    }

    private static void OverwriteAll(FileStream fs, byte[] content)
    {
        fs.Position = 0;
        fs.SetLength(0);
        fs.Write(content);
        fs.Flush(flushToDisk: true);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _timer.Dispose();
        foreach (var watcher in _watchers.Values)
            watcher.Dispose();
        _watchers.Clear();
    }
}
