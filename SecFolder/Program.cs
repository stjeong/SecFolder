namespace SecFolder;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // 사용자 세션당 하나만 실행
        using var mutex = new Mutex(true, @"Local\SecFolder-{05856347-7325-4F42-B30F-ACD28D185801}", out bool createdNew);
        if (!createdNew)
            return;

        // csproj 의 ApplicationHighDpiMode(PerMonitorV2), 비주얼 스타일, 기본 글꼴을 적용한다.
        ApplicationConfiguration.Initialize();

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
            MessageBox.Show(e.Exception.Message, "보안 폴더 - 오류", MessageBoxButtons.OK, MessageBoxIcon.Error);

        using var context = new TrayAppContext();
        Application.Run(context);
    }
}
