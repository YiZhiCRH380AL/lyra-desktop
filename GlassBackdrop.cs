namespace Lyra;

/// <summary>
/// A non-interactive compositor surface beneath the icon window. Windows 11
/// backdrops need a non-layered HWND, whereas the icons need per-pixel alpha.
/// </summary>
internal sealed class GlassBackdrop : IDisposable
{
    private HwndSource? _source;
    private bool _unsupported;

    [StructLayout(LayoutKind.Sequential)]
    private struct Margins { public int Left, Right, Top, Bottom; }
    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr behind, int x, int y, int width, int height, uint flags);

    private bool Create()
    {
        if (_source != null) return true;
        if (_unsupported || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621)) return false;
        var parameters = new HwndSourceParameters("Lyra · Backdrop", 1, 1) {
            WindowStyle = unchecked((int)0x80000000), // WS_POPUP
            ExtendedWindowStyle = 0x08000000 | 0x80 | 0x20 | 0x8 // NOACTIVATE, TOOLWINDOW, TRANSPARENT, TOPMOST
        };
        _source = new HwndSource(parameters);
        _source.CompositionTarget.BackgroundColor = Colors.Transparent;
        var hwnd = _source.Handle;
        var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        int Set(int attribute, int value) => DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));
        Set(20, 1);  // DWMWA_USE_IMMERSIVE_DARK_MODE
        Set(33, 2);  // DWMWCP_ROUND
        Set(34, -2); // DWMWA_COLOR_NONE
        if (DwmExtendFrameIntoClientArea(hwnd, ref margins) >= 0 && Set(38, 3) >= 0)
            return true; // DWMSBT_TRANSIENTWINDOW (Desktop Acrylic)
        _unsupported = true;
        Dispose();
        return false;
    }

    internal void Position(Window dock, FrameworkElement panel)
    {
        if (!dock.IsVisible || !panel.IsLoaded || panel.ActualWidth < 1 || !Create()) return;
        var origin = panel.PointToScreen(new Point(2, 2));
        var end = panel.PointToScreen(new Point(panel.ActualWidth - 2, panel.ActualHeight - 2));
        SetWindowPos(_source!.Handle, new WindowInteropHelper(dock).Handle, (int)origin.X, (int)origin.Y,
            (int)(end.X - origin.X), (int)(end.Y - origin.Y), 0x10 | 0x40); // no activation, show
    }

    public void Dispose()
    {
        _source?.Dispose();
        _source = null;
    }
}
