using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Effects;
using Bounds = System.Drawing.Rectangle;

namespace Lyra;

// Classic taskbars use a native accent with a glass underlay. On XAML
// taskbars the material sits immediately above Explorer, cut out around
// the native controls. Neither path handles clicks or takes focus.
internal sealed class TaskbarLayer : Window
{
    private readonly nint _bar, _handle;
    private readonly TaskbarMaterial _mode;
    private readonly Grid _root = new() { ClipToBounds = true };
    private readonly Border _contrast = new() { CornerRadius = new(10) };
    private readonly Border _rim = new() { IsHitTestVisible = false };
    private readonly Image _base = new() { Stretch = Stretch.Fill };
    private readonly Image _pixels = new() { Stretch = Stretch.Fill };
    private readonly DispatcherTimer _update = new(DispatcherPriority.Background);
    private readonly Backdrop _source = new();
    private readonly Backdrop? _mask;
    private readonly ImageBrush _cutout = new() { Stretch = Stretch.Fill };
    private nint[] _maskFilter = [];
    private GlassEffect? _glass;
    private bool _reported;
    internal bool Overlay => _mask != null;
    private Bounds _bounds;
    private Bounds? _tray;
    private bool _closed, _busy, _light, _positioned;
    private nint[] _filter = [];
    private nint[]? _widgets;
    private int _still;

    public TaskbarLayer(nint bar, TaskbarMaterial mode, bool overlay)
    {
        _bar = bar;
        _mode = mode;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        IsHitTestVisible = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = Height = 1;
        Left = Top = -10000;
        Content = _root;
        _handle = new WindowInteropHelper(this).EnsureHandle();
        MakeClickThrough();
        if (overlay)
        {
            _mask = new Backdrop(new TaskbarMask().Build);
            _root.OpacityMask = _cutout;
            _root.Opacity = 0;
            if (mode is TaskbarMaterial.Frosted or TaskbarMaterial.Acrylic)
                _base.Effect = new BlurEffect { Radius = mode == TaskbarMaterial.Frosted ? 14 : 28 };
            _root.Children.Add(_base);
        }
        _root.Children.Add(_pixels);
        _root.Children.Add(_rim);
        _root.Children.Add(_contrast);
        Closed += (_, _) =>
        {
            _closed = true;
            _update.Stop();
            App.State.LiveGlassChanged -= UpdateFeed;
            if (!_busy) ReleaseFrames();
        };
        _update.Tick += Sample;
        _update.Interval = TimeSpan.FromMilliseconds(80);
        App.State.LiveGlassChanged += UpdateFeed;
    }

    private void MakeClickThrough()
    {
        // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT
        SetWindowLongW(_handle, -20, GetWindowLongW(_handle, -20) | 0x080000A0);
    }

    public void Sync(Bounds rect, Bounds? tray, bool light, bool refresh)
    {
        if (_closed) return;
        const int Previous = 3;
        nint above = GetWindow(_bar, Previous);
        bool placed = Overlay ? above == _handle : GetWindow(_handle, Previous) == _bar;
        if (_positioned && rect == _bounds && _light == light && tray == _tray && !refresh && placed) return;
        _tray = tray;
        bool resized = !_positioned || rect.Size != _bounds.Size;
        if (Overlay && rect != _bounds) _root.Opacity = 0;
        _bounds = rect;
        _light = light;
        if (!IsVisible)
        {
            Show();
            MakeClickThrough();
            above = GetWindow(_bar, Previous);
            placed = Overlay && above == _handle;
        }
        // Keep start, flyouts, fullscreen apps and other windows above the
        // bar in their original z-order. Never move over an unrelated window.
        nint after = Overlay ? above : _bar;
        if (Overlay && !placed && above == 0 && (GetWindowLongW(_bar, -20) & 8) != 0)
            after = -1; // HWND_TOPMOST when the bar is itself first.
        bool previouslyPlaced = _positioned;
        _positioned = SetWindowPos(_handle, placed ? 0 : after, rect.Left, rect.Top,
            rect.Width, rect.Height, placed ? 0x14u : 0x10u);
        if (!_positioned)
        {
            _root.Opacity = 0;
            if (previouslyPlaced || !_reported)
                App.Notify("Windows 未能放置任务栏材质层，正在重试。");
            _reported = true;
            return;
        }
        if (!Overlay) _root.Opacity = 1;
        double dpi = GetDpiForWindow(_bar) / 96d;
        if (dpi <= 0) dpi = 1;
        double w = rect.Width / dpi, h = rect.Height / dpi;
        bool horizontal = w > h;
        bool glass = _mode == TaskbarMaterial.LiquidGlass;
        if (resized && glass)
        {
            double r = Math.Min(18, Math.Min(w,h) * .4);
            _root.Clip = GlassContour.Make(w,h,r);
            _glass = GlassEffect.Create(new Size(w,h), r, false);
            _glass?.SetDiffusion(.21, false);
            _pixels.Effect = _glass;
            _rim.CornerRadius = new(r);
            _rim.BorderThickness = new(1.3);
            _rim.BorderBrush = Design.Gradient(1.25, ("#D6FFFFFF",0), ("#45FFFFFF",.35),
                ("#31000000",.75), ("#A0FFFFFF",1));
        }
        _rim.Background = _mode switch
        {
            TaskbarMaterial.LiquidGlass => Design.Gradient(1.57, ("#4AFFFFFF",0), ("#08FFFFFF",.28), ("#08101010",.8), ("#36FFFFFF",1)),
            TaskbarMaterial.Frosted => Design.Brush(light ? "#60F7F8FA" : "#601D2024"),
            TaskbarMaterial.Acrylic when Overlay => Design.Brush(light ? "#ADF3F4F7" : "#AF13161D"),
            _ => Brushes.Transparent
        };
        double span = horizontal ? w : h;
        double end = Math.Min(span, Math.Max(0, tray == null ? Math.Min(290,span*.29) :
            (horizontal ? rect.Right - tray.Value.Left : rect.Bottom - tray.Value.Top)/dpi + 4));
        _contrast.Margin = horizontal ? new Thickness(span-end, 3, 2, 3) : new Thickness(3, span-end, 3, 2);
        _contrast.Background = Design.Brush(light ? "#CCFAFAFC" : "#C51C1D20");
        if (Overlay)
        {
            // The notification area remains a native Windows surface even
            // when its clock or overflow glyphs change between samples.
            _contrast.Visibility = Visibility.Collapsed;
            double left = tray is { } t && t.Left < rect.Left + rect.Width / 2 ? (t.Right - rect.Left) / dpi : 0;
            double right = left > 0 ? w : w - end;
            _root.Clip = new RectangleGeometry(new Rect(left, 0, Math.Max(0, right - left), h));
            if (glass) _root.Clip = new CombinedGeometry(GeometryCombineMode.Intersect,
                _root.Clip, GlassContour.Make(w, h, Math.Min(18, h * .4)));
        }
        UpdateFeed();
    }

    private void UpdateFeed()
    {
        if ((Overlay || _glass != null) && App.State.LiveGlass && !_closed)
        {
            if (!_update.IsEnabled)
            {
                _update.Start();
                Sample(null, EventArgs.Empty);
            }
            return;
        }
        _update.Stop();
        if (Overlay) _root.Opacity = 0;
        _pixels.Source = _base.Source = _cutout.ImageSource = null;
        if (!_busy && (_source.Texture != null || _mask?.Texture != null)) ReleaseFrames();
    }

    private void ReleaseFrames()
    {
        _source.Dispose();
        _mask?.Dispose();
    }

    private void NoFrame()
    {
        if (Overlay) _root.Opacity = 0;
        _pixels.Source = _base.Source = null;
        _update.Interval = TimeSpan.FromMilliseconds(500);
        if (_reported) return;
        _reported = true;
        App.Notify("无法取样任务栏，已保留 Windows 原有显示，稍后自动重试。");
    }

    private async void Sample(object? sender, EventArgs e)
    {
        if (_busy || _closed || !_positioned || !_update.IsEnabled) return;
        var rect = _bounds;
        if (!IsWindowVisible(_bar) || !Forms.Screen.FromRectangle(rect).Bounds.Contains(rect))
        {
            if (Overlay) _root.Opacity = 0;
            _update.Interval = TimeSpan.FromMilliseconds(250);
            return;
        }
        var widgets = LiveGlass.Handles;
        if (_widgets != widgets)
        {
            _widgets = widgets;
            _filter = [.. widgets, _bar, _handle];
            _maskFilter = [.. widgets, _handle];
        }
        bool Current() => !_closed && _positioned && _update.IsEnabled && rect == _bounds &&
                          widgets == LiveGlass.Handles && IsWindowVisible(_bar);
        _busy = true;
        try
        {
            var background = await ScreenSampler.Read(_source, rect, _filter);
            if (!Current()) return;
            if (background == Backdrop.Result.Failed) { NoFrame(); return; }
            bool changed = background == Backdrop.Result.Changed;
            if (changed && !_source.Present(rect)) return;
            if (_mask != null)
            {
                var foreground = await ScreenSampler.Read(_mask, rect, _maskFilter);
                if (!Current()) return;
                if (foreground == Backdrop.Result.Failed) { NoFrame(); return; }
                if (foreground == Backdrop.Result.Changed)
                {
                    if (!_mask.Present(rect)) return;
                    changed = true;
                }
                _cutout.ImageSource = _mask.Texture;
                _base.Source = _source.Texture;
                _root.Opacity = 1;
            }
            if (_glass != null) _pixels.Source = _source.Texture;
            _reported = false;
            _still = changed ? 0 : Math.Min(8, _still + 1);
            bool hover = Overlay && rect.Contains(Forms.Cursor.Position);
            _update.Interval = TimeSpan.FromMilliseconds(_still >= 8 ? (hover ? 110 : 250) : (hover ? 50 : 65));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            System.Diagnostics.Trace.WriteLine(ex);
            if (Current()) NoFrame();
        }
        finally
        {
            _busy = false;
            if (_closed || !_update.IsEnabled) ReleaseFrames();
        }
    }

    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, int command);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLongW(nint hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
}
