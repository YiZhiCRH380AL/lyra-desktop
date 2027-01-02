using Microsoft.Win32;

namespace Lyra;

internal static class Startup
{
    private const string Path = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "Lyra";
    private static string Command => $"\"{Environment.ProcessPath}\"";

    // ZIP upgrades live side by side. Only migrate a plain command for a
    // recognized earlier Lyra release. Never create a new login item here.
    public static void MigrateOlderRelease()
    {
#if !DEBUG
        try
        {
            var current = Environment.ProcessPath;
            if (!string.Equals(System.IO.Path.GetFileName(current), "Lyra.exe", StringComparison.OrdinalIgnoreCase)) return;
            using var key = Registry.CurrentUser.OpenSubKey(Path, writable: true);
            if (key?.GetValue(Name) is not string command || command.Equals(Command, StringComparison.OrdinalIgnoreCase)) return;
            string previous = command.Trim().Trim('"');
            if (!System.IO.Path.IsPathFullyQualified(previous) || previous.StartsWith(@"\\") ||
                !string.Equals(System.IO.Path.GetFileName(previous), "Lyra.exe", StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(previous)) return;
            var old = System.Diagnostics.FileVersionInfo.GetVersionInfo(previous);
            if (old.ProductName != "Lyra" || old.OriginalFilename != "Lyra.dll" ||
                !Version.TryParse(old.FileVersion, out var installed) ||
                !Version.TryParse(System.Diagnostics.FileVersionInfo.GetVersionInfo(current!).FileVersion, out var running) ||
                installed >= running) return;
            if (key.GetValue(Name) as string == command) key.SetValue(Name, Command);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException
            or System.ComponentModel.Win32Exception or ArgumentException)
        {
            App.Notify("无法更新旧版 Lyra 的启动路径，请在设置中重新打开开机自启。");
        }
#endif
    }

    public static bool Enabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(Path);
                return string.Equals(key?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            { return false; }
        }
    }

    public static void Change(bool enabled)
    {
        try
        {
            if (enabled && !string.Equals(System.IO.Path.GetFileName(Environment.ProcessPath), "Lyra.exe",
                StringComparison.OrdinalIgnoreCase)) throw new IOException();
            using var key = Registry.CurrentUser.CreateSubKey(Path);
            if (enabled && key.GetValue(Name) is string previous && !Enabled &&
                !string.Equals(System.IO.Path.GetFileName(previous.Trim('"')), "Lyra.exe", StringComparison.OrdinalIgnoreCase))
            {
                App.Notify("其他程序已占用名为 Lyra 的启动项，未覆盖该项。");
                return;
            }
            if (enabled) key.SetValue(Name, Command);
            else if (Enabled) key.DeleteValue(Name, false);
            if (Enabled != enabled) throw new IOException();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { App.Notify("无法修改开机自启，请从解压目录运行 Lyra.exe 并检查当前用户的启动权限。"); }
    }
}
