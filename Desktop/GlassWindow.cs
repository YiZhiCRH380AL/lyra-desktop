using System.Runtime.InteropServices;
using System.Windows.Interop;
using Bounds = System.Drawing.Rectangle;
using PixelPoint = System.Drawing.Point;

namespace Lyra;

internal sealed class GlassWindow : Window
{
    private const int Pad = 18;
    private readonly LiquidSurface _surface;
    private readonly Placement? _placement;
    private readonly Viewbox _frame;
    private readonly DispatcherTimer _redraw;
    private readonly int _width, _height;
    private double _scale;
    private bool _shown;
    private nint Hwnd => new WindowInteropHelper(this).Handle;
    public event Action? Moving;
    public double Scale => _scale;

    public GlassWindow(int width, int height, UIElement content, Placement? placement = null, double scale = 1)
    {
        _width = width;
        _height = height;
        _placement = placement;
        _scale = Math.Clamp(placement?.Scale ?? scale, .65, 1.5);
        Title = "Lyra";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = placement == null;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = 0;
        Top = 0;
        Opacity = 0;
        _surface = new LiquidSurface(width, height, placement == null ? 30 : 39, content);
        _frame = new Viewbox { Child = _surface, Margin = new(Pad), Stretch = Stretch.Fill };
        Content = _frame;
        _redraw = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(24) };
        _redraw.Tick += (_, _) => { _redraw.Stop(); RefreshGlass(); };
        LocationChanged += (_, _) => ScheduleRedraw();
        SizeChanged += (_, _) => ScheduleRedraw();
        DpiChanged += (_, _) => ScheduleRedraw();
        Loaded += (_, _) => ScheduleRedraw();
        Closed += (_, _) => { _shown = false; _redraw.Stop(); };
        if (placement != null) MouseLeftButtonDown += Drag;
        ApplyScale();
    }

    public Bounds Pane
    {
        get
        {
            GetWindowRect(Hwnd, out var bounds);
            var inset = (int)Math.Round(Pad * VisualTreeHelper.GetDpi(this).DpiScaleX);
            return Bounds.FromLTRB(bounds.Left + inset, bounds.Top + inset, bounds.Right - inset, bounds.Bottom - inset);
        }
    }

    public void ShowWidget(PixelPoint initial)
    {
        var origin = _placement is { X: int x, Y: int y } ? new PixelPoint(x, y) : initial;
        Show();
        _shown = true;
        Position(origin);
        Reveal(.94, .5);
    }

    public void ShowBeside(Bounds parent, int rowCenter)
    {
        Show();
        _shown = true;
        Position(new PixelPoint(parent.X, parent.Y));
        var area = Forms.Screen.FromRectangle(parent).WorkingArea;
        int gap = Pixels(14);
        int left = parent.Left - area.Left, right = area.Right - parent.Right;
        bool openRight = right >= left;
        bool beside = Math.Max(left, right) >= Pane.Width + gap;
        int x = openRight ? parent.Right + gap : parent.Left - gap - Pane.Width;
        int y = rowCenter - Pane.Height / 2;
        double pivot = openRight ? 0 : 1;
        if (!beside)
        {
            x = parent.Left + (parent.Width - Pane.Width) / 2;
            y = area.Bottom - parent.Bottom >= parent.Top - area.Top ?
                parent.Bottom + gap : parent.Top - gap - Pane.Height;
            pivot = .5;
        }
        Position(new PixelPoint(x, y), area);
        Reveal(.82, pivot);
    }

    private void Reveal(double start, double pivot)
    {
        var transform = new ScaleTransform();
        _frame.RenderTransform = transform;
        _frame.RenderTransformOrigin = new(pivot, .5);
        Design.Ease(transform, ScaleTransform.ScaleXProperty, 1, 300, start);
        Design.Ease(transform, ScaleTransform.ScaleYProperty, 1, 300, start);
        Opacity = 1;
        Design.Fade(this, 185);
        RefreshGlass(true);
    }

    private void Drag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed || e.Handled) return;
        e.Handled = true;
        Moving?.Invoke();
        try { DragMove(); }
        catch (InvalidOperationException) { return; }
        if (_shown) Position(Pane.Location);
    }

    public void ResizeTo(double factor)
    {
        Moving?.Invoke();
        var old = Pane;
        _scale = factor;
        ApplyScale();
        var center = new PixelPoint(old.X + (old.Width - Pixels(_width * factor)) / 2,
                                    old.Y + (old.Height - Pixels(_height * factor)) / 2);
        Position(center, Forms.Screen.FromRectangle(old).WorkingArea);
    }

    private void ApplyScale()
    {
        Width = _width * _scale + 2 * Pad;
        Height = _height * _scale + 2 * Pad;
        UpdateLayout();
    }

    private int Pixels(double dips) => (int)Math.Round(dips * VisualTreeHelper.GetDpi(this).DpiScaleX);

    public void Constrain()
    {
        if (_shown) Position(Pane.Location, Forms.Screen.FromRectangle(Pane).WorkingArea);
    }

    private void Position(PixelPoint origin, Bounds? onScreen = null)
    {
        var area = onScreen ?? Forms.Screen.FromPoint(origin).WorkingArea;
        // Moving across DPI boundaries changes the actual pixel dimensions.
        for (int pass = 0; pass < 2; pass++)
        {
            int x = Math.Clamp(origin.X, area.Left, Math.Max(area.Left, area.Right - Pixels(_width * _scale)));
            int y = Math.Clamp(origin.Y, area.Top, Math.Max(area.Top, area.Bottom - Pixels(_height * _scale)));
            int padding = Pixels(Pad);
            SetWindowPos(Hwnd, 0, x - padding, y - padding, Pixels(Width), Pixels(Height), 0x0014);
            if (padding == Pixels(Pad)) break;
        }
        if (_placement != null)
        {
            _placement.X = Pane.X;
            _placement.Y = Pane.Y;
            _placement.Scale = _scale;
            App.State.Save();
        }
        ScheduleRedraw();
    }

    private void ScheduleRedraw()
    {
        if (_shown && !_redraw.IsEnabled) _redraw.Start();
    }

    public void RefreshGlass(bool force = false)
    {
        if (!_shown || !_surface.IsLoaded) return;
        var pane = Pane;
        _surface.Refract(Forms.Screen.FromRectangle(pane).Bounds, pane, force);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hwnd, out NativeRect rect);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
}
