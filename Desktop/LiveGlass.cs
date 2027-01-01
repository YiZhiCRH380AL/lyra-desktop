using System.Runtime.InteropServices;
using System.Diagnostics;
using Bounds = System.Drawing.Rectangle;

namespace Lyra;

// One capture in flight per pane. While active, request frames on WPF's
// render clock. Stop driving the compositor when the scene goes still.
internal sealed class LiveGlass(GlassWindow host, LiquidSurface surface)
{
    private readonly DispatcherTimer _idle = new(DispatcherPriority.Background);
    private Backdrop? _source;
    private bool _rendering, _busy, _closed, _unavailable;
    private long _activeUntil, _lastRequest, _movingUntil;
    private Bounds _target;
    private nint _hwnd;
    private static readonly HashSet<LiveGlass> Windows = [];
    private static bool _warned;
    private static nint[] _excluded = [];
    private int _unchanged;

    public void Attach(nint hwnd)
    {
        _hwnd = hwnd;
        _idle.Interval = TimeSpan.FromMilliseconds(250);
        _idle.Tick += OnIdle;
        Windows.Add(this);
        ConfigureAll();
    }

    public static void ConfigureAll()
    {
        _excluded = Windows.Select(v => v._hwnd).ToArray();
        _warned = false;
        foreach (var view in Windows)
        {
            if (!App.State.LiveGlass) view.Stop();
            else if (view._source == null)
            {
                view._source = new();
                view.Wake();
            }
        }
    }

    public void Close()
    {
        _closed = true;
        Windows.Remove(this);
        Stop();
        if (!host.Dispatcher.HasShutdownStarted)
            ConfigureAll();
    }

    private void Stop()
    {
        _idle.Stop();
        Rendering(false);
        if (!_busy) _source?.Dispose();
        _source = null;
        _target = default;
        surface.ClearBackdrop();
    }

    // Rendering handlers run in subscription order. Move the HWND before
    // taking this frame's projection, even when the live feed is already hot.
    public void AfterDragHandler()
    {
        Rendering(false);
        Wake();
    }

    public void Wake(bool reset = false, bool layout = true)
    {
        if (_closed || _source == null) return;
        if (!host.IsVisible)
        {
            Rendering(false);
            _idle.Stop();
            return;
        }
        if (reset) _target = default;
        if (layout) _movingUntil = Environment.TickCount64 + 790;
        _activeUntil = Environment.TickCount64 + 620;
        _idle.Stop();
        Rendering(true);
    }

    private void Rendering(bool enabled)
    {
        if (enabled == _rendering) return;
        _rendering = enabled;
        if (enabled) CompositionTarget.Rendering += OnFrame;
        else CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        if (Environment.TickCount64 >= Math.Max(_activeUntil, _movingUntil) && (!host.Dragging || _unavailable))
        {
            Rendering(false);
            _idle.Start();
        }
        Refresh();
    }

    private void OnIdle(object? sender, EventArgs e) => Refresh();

    private async void Refresh()
    {
        if (_source is not { } source || !host.IsVisible || !surface.IsLoaded) return;
        var pane = host.Pane;
        if (pane.Width <= 0 || pane.Height <= 0) return;
        if (!host.Topmost && !host.Dragging && Covered(pane))
        {
            _activeUntil = 0;
            _unavailable = true;
            surface.ClearBackdrop();
            return;
        }
        if (_rendering && !_unavailable && (host.Dragging || Environment.TickCount64 < _movingUntil))
            surface.Project(source);
        long now = Stopwatch.GetTimestamp();
        if (_busy || Stopwatch.GetElapsedTime(_lastRequest, now).TotalMilliseconds < (host.InMotion ? 14 : 25)) return;

        // During drags a larger neighbourhood lets us move the brush even
        // before the next read completes. Never stretch an old crop to fit.
        int margin = host.InMotion ? 108 : 5;
        var target = Bounds.Inflate(pane, margin, margin);
        if (host.InMotion && _target.Size == target.Size && _target.Contains(Bounds.Inflate(pane, 48, 48)))
            target = _target;
        _target = target;
        // Slide the overscan region back inside the desktop at its edges.
        // Clipping it instead would resize two buffers on every mouse move.
        var screen = Forms.SystemInformation.VirtualScreen;
        if (!screen.IntersectsWith(pane)) return;
        var area = new Bounds(0, 0, Math.Min(screen.Width, target.Width), Math.Min(screen.Height, target.Height));
        area.X = Math.Clamp(target.Left, screen.Left, screen.Right - area.Width);
        area.Y = Math.Clamp(target.Top, screen.Top, screen.Bottom - area.Height);
        if (area.Width <= 0 || area.Height <= 0) return;
        _busy = true;
        _lastRequest = now;
        try
        {
            var excluded = _excluded;
            var result = await ScreenSampler.Read(source, area, excluded);
            if (excluded != _excluded) return;
            if (source != _source || _closed || !host.IsVisible) return;
            if (!host.Topmost && !host.Dragging && Covered(host.Pane)) return;
            _unavailable = result == Backdrop.Result.Failed;
            if (_unavailable)
            {
                surface.ClearBackdrop();
                _activeUntil = _movingUntil = 0;
                _idle.Interval = TimeSpan.FromSeconds(2);
                if (!_warned)
                {
                    _warned = true;
                    App.Notify("Windows 暂时无法提供实时画面，已保留透明高光。截图和录屏仍可用。");
                }
                return;
            }
            if (result == Backdrop.Result.Changed)
            {
                if (!area.IntersectsWith(host.Pane) || !source.Present(area)) return;
                _unchanged = 0;
                _idle.Interval = TimeSpan.FromMilliseconds(180);
                Wake(layout: false);
                surface.Project(source, true);
            }
            else
            {
                if (++_unchanged == 16) _idle.Interval = TimeSpan.FromMilliseconds(360);
                if (!_rendering && !surface.HasBackdrop) surface.Project(source, true);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            System.Diagnostics.Trace.WriteLine(ex);
            if (source == _source) Stop();
        }
        finally
        {
            if (source != _source) source.Dispose();
            _busy = false;
        }
    }

    // Stop sampling a maximized app when this widget sits entirely behind it.
    private bool Covered(Bounds pane)
    {
        var front = GetForegroundWindow();
        if (front == 0 || front == _hwnd || !IsZoomed(front) || !GetWindowRect(front, out var rect)) return false;
        return rect.Left <= pane.Left && rect.Top <= pane.Top && rect.Right >= pane.Right &&
               rect.Bottom >= pane.Bottom && (GetWindowLongW(front, -20) & 0x80000) == 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out NativeRect rect);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint hwnd, int index);
}
