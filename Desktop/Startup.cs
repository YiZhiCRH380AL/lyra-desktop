using Microsoft.Win32;

namespace Lyra;

internal static class Startup
{
    private const string Path = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "Lyra";
    private static string Command => $"\"{Environment.ProcessPath}\"";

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
