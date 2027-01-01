using System.Runtime.InteropServices;
using System.Text;
using System.Diagnostics;
using Microsoft.Win32;
using Bounds = System.Drawing.Rectangle;

namespace Lyra;

internal enum TaskbarMaterial { System, LiquidGlass, Frosted, Acrylic, Transparent, Hidden }

// Mutate only shell windows. Keep each window's previous accent and restore
// it when leaving the mode. No Explorer restart or global theme change.
internal sealed class TaskbarStyler : IDisposable
{
    private readonly DispatcherTimer _watch = new(DispatcherPriority.Background);
    private readonly Dictionary<nint, Original> _original = [];
    private readonly Dictionary<nint, TaskbarLayer> _layers = [];
    private readonly HashSet<nint> _bars = [];
    private TaskbarMaterial _mode;
    private bool _changedHide, _light, _warned;
    private long _nextAccent;
    internal event Action? SelectionChanged;
    internal static bool ModernTaskbar => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621);
    private readonly record struct Original(uint Process, string Class, Accent Accent, int? Backdrop);

    public TaskbarStyler()
    {
        _watch.Interval = TimeSpan.FromMilliseconds(450);
        _watch.Tick += (_, _) => Update();
    }

    public void Select(TaskbarMaterial mode)
    {
        if (!Enum.IsDefined(mode)) mode = TaskbarMaterial.System;
        Restore();
        _mode = mode;
        _warned = false;
        if (mode == TaskbarMaterial.Hidden)
        {
            if (!AutoHide())
            {
                SetAutoHide(true);
                _changedHide = AutoHide();
                if (!_changedHide)
                {
                    _mode = TaskbarMaterial.System;
                    App.Notify("Windows 未能开启任务栏自动隐藏，已保留系统设置。");
                }
            }
        }
        else if (mode != TaskbarMaterial.System)
        {
            _light = LightTheme();
            App.State.LiveGlassChanged += Refresh;
            _watch.Start();
            Update();
        }
        SaveSelection();
    }

    private void SaveSelection()
    {
        if (App.State.Taskbar == _mode) return;
        App.State.Taskbar = _mode;
        App.State.Save();
        SelectionChanged?.Invoke();
    }

    public void Refresh()
    {
        if (!_watch.IsEnabled) return;
        _nextAccent = 0;
        Update();
    }

    private void Update()
    {
        try
        {
            if (SystemParameters.HighContrast)
            {
                RestoreWindows();
                return;
            }
            var now = Environment.TickCount64;
            bool refresh = now >= _nextAccent;
            if (refresh)
            {
                _nextAccent = now + 3200;
                _light = LightTheme();
            }

            var seen = new HashSet<nint>();
            nint primary = FindWindowExW(0, 0, "Shell_TrayWnd", null);
            if (primary != 0) seen.Add(primary);
            for (nint next = 0; (next = FindWindowExW(0, next, "Shell_SecondaryTrayWnd", null)) != 0;)
                if (!seen.Add(next)) break;
            foreach (var hwnd in _bars.Except(seen).ToArray())
            {
                if (_layers.Remove(hwnd, out var layer)) layer.Close();
                RestoreWindow(hwnd);
                _bars.Remove(hwnd);
            }
            foreach (var hwnd in seen)
            {
                if ((!_bars.Contains(hwnd) || refresh) && !ShellProcess(hwnd, "explorer")) continue;
                if (!IsWindowVisible(hwnd) || !GetWindowRect(hwnd, out var r) || !r.Valid)
                {
                    if (_layers.Remove(hwnd, out var invisible)) invisible.Close();
                    continue;
                }
                bool first = _bars.Add(hwnd);
                bool overlay = ModernTaskbar && App.State.LiveGlass && r.Bounds.Width > r.Bounds.Height;
                if (overlay && _original.ContainsKey(hwnd)) RestoreWindow(hwnd);
                if (_layers.TryGetValue(hwnd, out var layer) && layer.Overlay != overlay)
                {
                    _layers.Remove(hwnd);
                    layer.Close();
                    layer = null;
                }
                // Do not change the native backdrop under a foreground mask.
                // Its unmodified colors are needed for reliable icon cutouts.
                if (!overlay && (first || refresh || layer == null)) ApplyAccent(hwnd, _mode, false);
                if (layer == null)
                    _layers.Add(hwnd, layer = new TaskbarLayer(hwnd, _mode, overlay));
                var tray = FindWindowExW(hwnd, 0, "TrayNotifyWnd", null);
                Bounds? icons = tray != 0 && IsWindowVisible(tray) && GetWindowRect(tray, out var tr) && tr.Valid &&
                    tr.Bounds.IntersectsWith(r.Bounds) && tr.Bounds.Width < r.Bounds.Width * .65 ? tr.Bounds : null;
                layer.Sync(r.Bounds, icons, _light, first || refresh);
            }

            // Modern quick settings and the overflow menu are separate HWNDs.
            foreach (var name in FlyoutClasses)
            {
                for (nint hwnd = 0; (hwnd = FindWindowExW(0, hwnd, name, null)) != 0;)
                {
                    if (!IsWindowVisible(hwnd) || (!refresh && _original.ContainsKey(hwnd))) continue;
                    if (name == "Windows.UI.Core.CoreWindow" ? !ShellProcess(hwnd, "ShellExperienceHost", "ShellHost")
                        : !ShellProcess(hwnd, "explorer", "ShellExperienceHost", "ShellHost")) continue;
                    ApplyAccent(hwnd, _mode, true);
                }
            }
            foreach (var hwnd in _original.Keys.Where(h => !_bars.Contains(h) && !IsWindowVisible(h)).ToArray())
                RestoreWindow(hwnd);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Trace.WriteLine(e);
            Restore();
            _mode = TaskbarMaterial.System;
            SaveSelection();
            App.Notify("当前 Windows 版本未能应用任务栏外观，已尝试还原。");
        }
    }

    private static bool LightTheme()
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "SystemUsesLightTheme", 1) is 1;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return false; }
    }

    private static readonly string[] FlyoutClasses =
        ["NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland", "ControlCenterWindow", "Windows.UI.Core.CoreWindow"];

    private static bool ShellProcess(nint hwnd, params string[] names)
    {
        GetWindowThreadProcessId(hwnd, out var pid);
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return names.Contains(process.ProcessName, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { return false; }
    }

    private void ApplyAccent(nint hwnd, TaskbarMaterial mode, bool popup)
    {
        if (!_original.ContainsKey(hwnd))
        {
            GetWindowThreadProcessId(hwnd, out var process);
            Accent previous = default;
            TryAccent(hwnd, ref previous, read: true);
            int? backdrop = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621) &&
                DwmGetWindowAttribute(hwnd, 38, out int value, 4) == 0 ? value : null;
            _original[hwnd] = new(process, ClassOf(hwnd), previous, backdrop);
        }
        // Popup surfaces must remain readable even in fully transparent mode.
        bool light = _light;
        uint tint = light ? 0x00FAFAFAu : 0x00221F1Du;
        var policy = popup ? new Accent(4, 2, 0xEA000000 | tint) : mode switch
        {
            TaskbarMaterial.Frosted => new Accent(3, 2, 0x74000000 | tint),
            TaskbarMaterial.Acrylic => new Accent(4, 2, 0xBA000000 | tint),
            _ => new Accent(2, 2, 0)
        };
        if (_original[hwnd].Backdrop.HasValue)
        {
            int type = popup || mode == TaskbarMaterial.Acrylic ? 3 : 1;
            DwmSetWindowAttribute(hwnd, 38, ref type, 4);
        }
        if (!TryAccent(hwnd, ref policy, read: false) && !_warned && !popup)
        {
            _warned = true;
            App.Notify("系统未接受任务栏材质请求，部分效果可能仍显示 Windows 默认背景。");
        }
    }

    private void RestoreWindow(nint hwnd)
    {
        if (!_original.Remove(hwnd, out var previous)) return;
        GetWindowThreadProcessId(hwnd, out var pid);
        if (previous.Process != pid || previous.Class != ClassOf(hwnd)) return;
        if (previous.Backdrop is int type) DwmSetWindowAttribute(hwnd, 38, ref type, 4);
        var accent = previous.Accent;
        TryAccent(hwnd, ref accent, read: false);
        PostMessageW(hwnd, 0x031E, 0, 0); // WM_DWMCOMPOSITIONCHANGED
    }

    private void RestoreWindows()
    {
        foreach (var layer in _layers.Values) if (layer.IsVisible) layer.Close();
        _layers.Clear();
        foreach (var hwnd in _original.Keys.ToArray()) RestoreWindow(hwnd);
        _bars.Clear();
        _nextAccent = 0;
    }

    private void Restore()
    {
        App.State.LiveGlassChanged -= Refresh;
        _watch.Stop();
        RestoreWindows();
        if (_changedHide && AutoHide()) SetAutoHide(false);
        _changedHide = false;
    }

    public void Dispose() => Restore();

    private static string ClassOf(nint hwnd)
    {
        var buffer = new StringBuilder(96);
        GetClassNameW(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    private static bool AutoHide()
    {
        var data = new BarData { Size = Marshal.SizeOf<BarData>() };
        return (SHAppBarMessage(4, ref data) & 1) != 0;
    }

    private static void SetAutoHide(bool enabled)
    {
        var data = new BarData { Size = Marshal.SizeOf<BarData>(), Window = FindWindowExW(0, 0, "Shell_TrayWnd", null) };
        nint state = (nint)SHAppBarMessage(4, ref data);
        data.Parameter = enabled ? state | 1 : state & ~1;
        SHAppBarMessage(10, ref data);
    }

    private static unsafe bool TryAccent(nint hwnd, ref Accent policy, bool read)
    {
        try
        {
            fixed (Accent* p = &policy)
            {
                var data = new Attribute { Key = 19, Pointer = (nint)p, Size = (nuint)sizeof(Accent) };
                return read ? GetWindowCompositionAttribute(hwnd, ref data) : SetWindowCompositionAttribute(hwnd, ref data);
            }
        }
        catch (EntryPointNotFoundException) { return false; }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Accent(int state, int flags, uint color)
    {
        public int State = state, Flags = flags;
        public uint Color = color;
        public int Animation = 0;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Attribute { public int Key; public nint Pointer; public nuint Size; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
        public bool Valid => Right > Left && Bottom > Top;
        public Bounds Bounds => Bounds.FromLTRB(Left, Top, Right, Bottom);
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct BarData
    {
        public int Size;
        public nint Window;
        public uint Message, Edge;
        public NativeRect Rectangle;
        public nint Parameter;
    }

    [DllImport("shell32.dll")] private static extern nuint SHAppBarMessage(uint message, ref BarData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint FindWindowExW(nint parent, nint after, string type, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetClassNameW(nint hwnd, StringBuilder name, int size);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out NativeRect rect);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool GetWindowCompositionAttribute(nint hwnd, ref Attribute data);
    [DllImport("user32.dll")] private static extern bool SetWindowCompositionAttribute(nint hwnd, ref Attribute data);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint hwnd, int message, nint wparam, nint lparam);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
