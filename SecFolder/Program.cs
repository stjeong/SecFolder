namespace SecFolder;

internal static class Program
{
    private const string MutexName = @"Local\SecFolder-{05856347-7325-4F42-B30F-ACD28D185801}";

    [STAThread]
    private static void Main(string[] args)
    {
        bool justUpdated = args.Contains(Updater.UpdatedArgument, StringComparer.OrdinalIgnoreCase);

        // 사용자 세션당 하나만 실행.
        // 업데이트 직후에는 이전 프로세스가 끝날 때까지(최대 30초) 기다린다.
        using var mutex = new Mutex(false, MutexName);
        if (!TryAcquire(mutex, justUpdated ? TimeSpan.FromSeconds(30) : TimeSpan.Zero))
            return;

        try
        {
            Updater.CleanupAfterUpdate(justUpdated);

            // csproj 의 ApplicationHighDpiMode(PerMonitorV2), 비주얼 스타일, 기본 글꼴을 적용한다.
            ApplicationConfiguration.Initialize();

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) =>
                MessageBox.Show(e.Exception.Message, "보안 폴더 - 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);

            using var context = new TrayAppContext(justUpdated);
            Application.Run(context);
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    private static bool TryAcquire(Mutex mutex, TimeSpan timeout)
    {
        try
        {
            return mutex.WaitOne(timeout);
        }
        catch (AbandonedMutexException)
        {
            // 이전 프로세스가 비정상 종료: 소유권은 이 프로세스로 넘어왔다.
            return true;
        }
    }
}
