using Microsoft.Win32;

namespace SecFolder;

/// <summary>
/// Windows 로그인 시 자동 실행 등록:
/// HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run 에 "SecFolder" 값으로 실행 파일 경로를 기록한다.
/// </summary>
internal static class StartupRegistration
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "SecFolder";

    /// <summary>현재 실행 파일(단일 파일 배포 시 그 exe)의 경로.</summary>
    private static string ExePath => Environment.ProcessPath ?? Application.ExecutablePath;

    /// <summary>등록되어 있고, 그 경로가 지금 실행 중인 exe 를 가리키면 true.</summary>
    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        if (key?.GetValue(ValueName) is not string command)
            return false;
        return string.Equals(command.Trim().Trim('"'), ExePath, StringComparison.OrdinalIgnoreCase);
    }

    public static void Enable()
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        key.SetValue(ValueName, $"\"{ExePath}\"", RegistryValueKind.String);
    }

    public static void Disable()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
