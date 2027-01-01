using System.Runtime.InteropServices;
using System.Windows.Interop;
using Bounds = System.Drawing.Rectangle;

namespace Lyra;

// A click-through underlay, directly below Explorer. Neither the icons nor
// their hit targets are recreated here. Exclude both HWNDs from the lens.
internal sealed class TaskbarLayer : Window
{
    private readonly nint _bar, _handle;
    private readonly TaskbarMaterial _mode;
    private readonly Grid _root = new() { ClipToBounds = true };
    private readonly Border _contrast = new() { CornerRadius = new(10) };
    private readonly Border _rim = new() { IsHitTestVisible = false };
    private readonly Image _pixels = new() { Stretch = Stretch.Fill };
    private readonly DispatcherTimer _update = new(DispatcherPriority.Background);
    private readonly Backdrop _source = new();
    private GlassEffect? _glass;
    private Bounds _bounds;
    private Bounds? _tray;
    private bool _closed, _busy, _light;
    private nint[] _filter = [];
    private nint[]? _widgets;
    private int _still;

    public TaskbarLayer(nint bar, TaskbarMaterial mode)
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
        SetWindowLongW(_handle, -20, GetWindowLongW(_handle, -20) | 0x080000A0);
        _root.Children.Add(_pixels);
        _root.Children.Add(_rim);
        _root.Children.Add(_contrast);
        Closed += (_, _) =>
        {
            _closed = true;
            _update.Stop();
            App.State.LiveGlassChanged -= UpdateFeed;
            if (!_busy) _source.Dispose();
        };
        _update.Tick += Sample;
        _update.Interval = TimeSpan.FromMilliseconds(80);
        App.State.LiveGlassChanged += UpdateFeed;
    }

    public void Sync(Bounds rect, Bounds? tray, bool light, bool refresh)
    {
        if (_closed) return;
        if (rect == _bounds && _light == light && tray == _tray && !refresh && GetWindow(_handle, 3) == _bar) return;
        _tray = tray;
        bool resized = rect.Size != _bounds.Size;
        _bounds = rect;
        _light = light;
        if (!IsVisible) Show();
        SetWindowPos(_handle, _bar, rect.Left, rect.Top, rect.Width, rect.Height, 0x10);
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
            _ => Brushes.Transparent
        };
        double span = horizontal ? w : h;
        double end = Math.Min(span, Math.Max(0, tray == null ? Math.Min(290,span*.29) :
            (horizontal ? rect.Right - tray.Value.Left : rect.Bottom - tray.Value.Top)/dpi + 4));
        _contrast.Margin = horizontal ? new Thickness(span-end, 3, 2, 3) : new Thickness(3, span-end, 3, 2);
        _contrast.Background = Design.Brush(light ? "#CCFAFAFC" : "#C51C1D20");
        UpdateFeed();
    }

    private void UpdateFeed()
    {
        if (_glass != null && App.State.LiveGlass && !_closed) _update.Start();
        else
        {
            _update.Stop();
            _pixels.Source = null;
            if (!_busy && _source.Texture != null) _source.Dispose();
        }
    }

    private async void Sample(object? sender, EventArgs e)
    {
        if (_busy || _closed || !_update.IsEnabled || !IsWindowVisible(_bar)) return;
        var rect = _bounds;
        if (!Forms.SystemInformation.VirtualScreen.Contains(rect)) return;
        var widgets = LiveGlass.Handles;
        if (_widgets != widgets)
        {
            _widgets = widgets;
            _filter = [.. widgets, _bar, _handle];
        }
        _busy = true;
        try
        {
            var result = await ScreenSampler.Read(_source, rect, _filter);
            if (_closed || !_update.IsEnabled || rect != _bounds) return;
            if (result == Backdrop.Result.Same && _pixels.Source == null) _pixels.Source = _source.Texture;
            if (result == Backdrop.Result.Changed && _source.Present(rect))
            {
                _pixels.Source = _source.Texture;
                _still = 0;
                _update.Interval = TimeSpan.FromMilliseconds(50);
            }
            else if (result == Backdrop.Result.Failed || ++_still >= 6)
            {
                if (result == Backdrop.Result.Failed) _pixels.Source = null;
                _update.Interval = TimeSpan.FromMilliseconds(380);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            System.Diagnostics.Trace.WriteLine(ex);
            _update.Stop();
        }
        finally
        {
            _busy = false;
            if (_closed || !_update.IsEnabled) _source.Dispose();
        }
    }

    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, int command);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLongW(nint hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
}
