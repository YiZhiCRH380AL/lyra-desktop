using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Windows.Interop;
using Bounds = System.Drawing.Rectangle;
using PixelPoint = System.Drawing.Point;

namespace Lyra;

internal sealed class GlassWindow : Window
{
    private const int Pad = 28;
    private const int ExtendedStyle = -20;
    private const int ToolWindow = 0x00000080; // WS_EX_TOOLWINDOW
    private const int AppWindow = 0x00040000;  // WS_EX_APPWINDOW
    private readonly LiquidSurface _surface;
    private readonly Placement? _placement;
    private readonly Viewbox _frame;
    private readonly LiveGlass _glass;
    private readonly bool _isDock;
    internal bool Dragging => _dragging;
    internal bool InMotion { get; private set; }
    private int _width;
    private readonly int _height;
    private double _scale;
    private bool _shown, _dismissing, _dragging;
    private readonly ScaleTransform _stretch = new();
    private readonly RotateTransform _tilt = new();
    private readonly TranslateTransform _offset = new();
    private PixelPoint _grab, _previous;
    private double _pivot = .5;
    private long _lastMove;
    private nint Hwnd => new WindowInteropHelper(this).Handle;
    public event Action? Moving;
    public double Scale => _scale;

    public GlassWindow(int width, int height, UIElement content, Placement? placement = null, double scale = 1)
    {
        _width = width;
        _isDock = content is Dock;
        _height = height;
        _placement = placement;
        _scale = Math.Clamp(placement?.Scale ?? scale, .65, 1.5);
        // Keep the controls named for assistive technology without publishing
        // identical window titles to the shell.
        System.Windows.Automation.AutomationProperties.SetName(this, content switch
        {
            Turntable => "Lyra 唱片机",
            Library => "Lyra 应用夹",
            Dock => "Lyra Dock",
            MemoPad => "Lyra 备忘录",
            _ => "Lyra 文件夹"
        });
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = placement == null;
        Topmost = App.State.AlwaysOnTop;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = 0;
        Top = 0;
        Opacity = 0;
        double radius = Math.Min(placement == null ? 42 : 56, Math.Min(width, height) * .38);
        _surface = new LiquidSurface(width, height, radius, content);
        _frame = new Viewbox { Child = _surface, Margin = new(Pad), Stretch = Stretch.Fill };
        _frame.RenderTransform = new TransformGroup { Children = { _stretch, _tilt, _offset } };
        Content = _frame;
        _glass = new LiveGlass(this, _surface);
        SourceInitialized += (_, _) =>
        {
            // ShowInTaskbar hides the taskbar button. Mark the HWND as a tool
            // window before first show so it stays out of the shell switchers.
            // Keep activation available for keyboard input and folder renaming.
            var hwnd = Hwnd;
            int style = GetWindowLongW(hwnd, ExtendedStyle);
            SetWindowLongW(hwnd, ExtendedStyle, (style | ToolWindow) & ~AppWindow);
            _glass.Attach(hwnd);
        };
        LocationChanged += (_, _) => _glass.Wake();
        SizeChanged += (_, _) => _glass.Wake();
        DpiChanged += (_, _) =>
        {
            _glass.Wake(true);
            if (_isDock) Dispatcher.InvokeAsync(() => { if (!_dragging) FitDock(); }, DispatcherPriority.Loaded);
        };
        Loaded += (_, _) => _glass.Wake();
        MouseEnter += (_, _) => _glass.Wake();
        IsVisibleChanged += (_, _) => _glass.Wake();
        Closed += (_, _) =>
        {
            _shown = false;
            CompositionTarget.Rendering -= MoveWidget;
            _glass.Close();
            App.State.AlwaysOnTopChanged -= ApplyAlwaysOnTop;
        };
        App.State.AlwaysOnTopChanged += ApplyAlwaysOnTop;
        if (placement != null)
        {
            MouseLeftButtonDown += BeginDrag;
            MouseLeftButtonUp += (_, _) => EndDrag();
            LostMouseCapture += (_, _) => { if (!IsMouseCaptured) EndDrag(); };
        }
        ApplyScale();
    }

    private void ApplyAlwaysOnTop()
    {
        Topmost = App.State.AlwaysOnTop;
        _glass.Wake();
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

    public void ShowWidget(PixelPoint initial, int delay = 0, GlassWindow? beside = null)
    {
        Show();
        _shown = true;
        if (_placement is { X: int x, Y: int y }) Position(new PixelPoint(x, y));
        else if (beside != null) PlaceBy(beside);
        else Position(initial);
        Reveal(.5, delay);
    }

    public void ShowBeside(Bounds parent, int rowCenter)
    {
        Show();
        _shown = true;
        var area = Forms.Screen.FromRectangle(parent).WorkingArea;
        // Only need an intermediate move to establish the other display's DPI.
        if (Forms.Screen.FromHandle(Hwnd).WorkingArea != area)
            Position(new PixelPoint(parent.X, parent.Y), area);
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
        Reveal(pivot, 0, Math.Clamp((rowCenter - Pane.Top) / (double)Pane.Height, .15, .85));
    }

    private void Reveal(double pivot, int delay, double centerY = .5)
    {
        bool folder = _placement == null;
        _pivot = pivot;
        _frame.RenderTransformOrigin = new(pivot, centerY);
        _surface.Form(true, delay);
        if (folder)
        {
            _surface.BeginFolderTransition();
            Motion.Move(_stretch, ScaleTransform.ScaleXProperty, 1, 370, .54);
            Motion.Move(_stretch, ScaleTransform.ScaleYProperty, 1, 410, .74, finished: _surface.EndFolderTransition);
            Motion.Move(_offset, TranslateTransform.XProperty, 0, 360, (pivot - .5) * 32);
        }
        else
        {
            Motion.Move(_stretch, ScaleTransform.ScaleXProperty, 1, 540, .78, delay);
            Motion.Move(_stretch, ScaleTransform.ScaleYProperty, 1, 590, .70, delay);
            Motion.Move(_offset, TranslateTransform.YProperty, 0, 590, 32, delay);
        }
        Motion.Fade(this, 1, folder ? 155 : 210, 0, delay);
        RefreshGlass(true);
    }

    public void Dismiss()
    {
        if (_dismissing || !_shown) return;
        _dismissing = true;
        _surface.BeginFolderTransition();
        _glass.Wake();
        IsHitTestVisible = false;
        _surface.Form(false);
        Motion.Move(_stretch, ScaleTransform.ScaleXProperty, .2, 235, spring: false);
        Motion.Move(_stretch, ScaleTransform.ScaleYProperty, .48, 235, spring: false);
        Motion.Move(_offset, TranslateTransform.XProperty, (_pivot - .5) * 24, 210, spring: false);
        Motion.Fade(this, 0, 155, delay: 30, finished: () => { if (_shown) Close(); });
    }

    private void BeginDrag(object sender, MouseButtonEventArgs e)
    {
        // Text selection and caret placement belong to the editor.
        if (e.OriginalSource is DependencyObject node)
        {
            while (node is Visual && node != this)
            {
                if (node is TextBox) return;
                node = VisualTreeHelper.GetParent(node);
            }
        }
        if (e.Handled || e.ButtonState != MouseButtonState.Pressed || !CaptureMouse()) return;
        Moving?.Invoke();
        _dragging = true;
        CompositionTarget.Rendering += MoveWidget;
        _glass.AfterDragHandler();
        e.Handled = true;
        GetWindowRect(Hwnd, out var rect);
        _previous = Forms.Cursor.Position;
        _grab = new(_previous.X - rect.Left, _previous.Y - rect.Top);
        _lastMove = Stopwatch.GetTimestamp();
        _surface.Press(true);
        Motion.Move(_stretch, ScaleTransform.ScaleXProperty, 1 + Math.Min(.055, 30 / (_width * _scale)), 320);
        Motion.Move(_stretch, ScaleTransform.ScaleYProperty, 1.047, 350);
        _tilt.BeginAnimation(RotateTransform.AngleProperty, null);
        _offset.BeginAnimation(TranslateTransform.XProperty, null);
        _offset.BeginAnimation(TranslateTransform.YProperty, null);
    }

    private void MoveWidget(object? sender, EventArgs e)
    {
        if (!_dragging || !_shown) return;
        UpdatePosition();
        if (Mouse.LeftButton != MouseButtonState.Pressed) EndDrag();
    }

    private void UpdatePosition()
    {
        var mouse = Forms.Cursor.Position;
        if (mouse == _previous)
        {
            if (Motion.Enabled)
            {
                _tilt.Angle *= .8;
                _offset.X *= .8;
                _offset.Y *= .8;
            }
            return;
        }
        long now = Stopwatch.GetTimestamp();
        double dt = Math.Max(4, Stopwatch.GetElapsedTime(_lastMove, now).TotalMilliseconds);
        double vx = Math.Clamp((mouse.X - _previous.X) / dt, -2.5, 2.5);
        double vy = Math.Clamp((mouse.Y - _previous.Y) / dt, -2.5, 2.5);
        _previous = mouse;
        InMotion = true;
        _lastMove = now;
        SetWindowPos(Hwnd, 0, mouse.X - _grab.X, mouse.Y - _grab.Y, 0, 0, 0x0015);
        if (!Motion.Enabled) return;
        double tilt = _width > 400 ? Math.Min(.62, 520 / (_width * _scale)) : 1.35;
        _tilt.Angle = .68 * _tilt.Angle + .32 * vx * tilt;
        _offset.X = .72 * _offset.X - 1.32 * vx;
        _offset.Y = .72 * _offset.Y - 1.32 * vy;
    }

    private void EndDrag()
    {
        if (!_dragging) return;
        CompositionTarget.Rendering -= MoveWidget;
        _dragging = false;
        if (_shown && IsMouseCaptured) UpdatePosition();
        InMotion = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (!_shown) return;
        _surface.Press(false);
        Motion.Move(_stretch, ScaleTransform.ScaleXProperty, 1, 490);
        Motion.Move(_stretch, ScaleTransform.ScaleYProperty, 1, 520);
        Motion.Move(_tilt, RotateTransform.AngleProperty, 0, 580);
        Motion.Move(_offset, TranslateTransform.XProperty, 0, 520);
        Motion.Move(_offset, TranslateTransform.YProperty, 0, 520);
        Position(Pane.Location, Forms.Screen.FromRectangle(Pane).WorkingArea);
    }

    // Grow the dock around its current centre without recreating the window.
    public bool FitDock()
    {
        if (!_shown || !_isDock) return false;
        var old = Pane;
        var area = Forms.Screen.FromRectangle(old).WorkingArea;
        int width = Dock.WidthFor(area.Width, VisualTreeHelper.GetDpi(this).DpiScaleX, _scale);
        if (_width == width) return false;
        double from = Math.Clamp((double)_width / width, .82, 1 + Math.Min(.05, 32 / (width * _scale)));
        _width = width;
        _surface.SetWidth(width);
        ApplyScale();
        Position(new PixelPoint(old.Left + (old.Width - Pixels(width * _scale)) / 2, old.Top), area);
        Motion.Move(_stretch, ScaleTransform.ScaleXProperty, 1, 370, from);
        return true;
    }

    public void ResizeTo(double factor)
    {
        Moving?.Invoke();
        if (!_shown || _scale == factor) return;
        var old = Pane;
        double start = Math.Min(1.07, _scale / factor);
        _scale = factor;
        if (_isDock) SetDockWidth(Forms.Screen.FromRectangle(old).WorkingArea);
        ApplyScale();
        var center = new PixelPoint(old.X + (old.Width - Pixels(_width * factor)) / 2,
                                    old.Y + (old.Height - Pixels(_height * factor)) / 2);
        Position(center, Forms.Screen.FromRectangle(old).WorkingArea);
        Motion.Move(_stretch, ScaleTransform.ScaleXProperty, 1, 550, start);
        Motion.Move(_stretch, ScaleTransform.ScaleYProperty, 1, 600, start);
        _surface.Ripple(new Point(_width / 2d, _height / 2d));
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

    public void AlignTo(GlassWindow other)
    {
        if (!_shown || !other._shown) return;
        Moving?.Invoke();
        _scale = other.Scale;
        ApplyScale();
        PlaceBy(other);
    }

    private void PlaceBy(GlassWindow other)
    {
        var target = other.Pane;
        var area = Forms.Screen.FromRectangle(target).WorkingArea;
        int width = other.Pixels(_width * _scale);
        int height = other.Pixels(_height * _scale);
        int gap = other.Pixels(18 * _scale);
        int left = target.Left - area.Left, right = area.Right - target.Right;
        int x = right >= width + gap || right >= left
            ? target.Right + gap : target.Left - gap - width;
        int y = target.Top + (target.Height - height) / 2;
        if (Math.Max(left, right) < width)
        {
            x = target.Left + (target.Width - width) / 2;
            y = area.Bottom - target.Bottom >= target.Top - area.Top
                ? target.Bottom + gap : target.Top - gap - height;
        }
        Position(new PixelPoint(x, y), area);
    }

    private void SetDockWidth(Bounds area)
    {
        int width = Dock.WidthFor(area.Width, VisualTreeHelper.GetDpi(this).DpiScaleX, _scale);
        if (width == _width) return;
        _width = width;
        _surface.SetWidth(width);
    }

    private void Position(PixelPoint origin, Bounds? onScreen = null)
    {
        var area = onScreen ?? Forms.Screen.FromPoint(origin).WorkingArea;
        // Moving across DPI boundaries changes the actual pixel dimensions.
        for (int pass = 0; pass < 2; pass++)
        {
            if (_isDock)
            {
                int before = _width;
                SetDockWidth(area);
                if (before != _width) ApplyScale();
            }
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
        _glass.Wake();
    }

    public void RefreshGlass(bool force = false) => _glass.Wake(force);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hwnd, out NativeRect rect);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int SetWindowLongW(nint hwnd, int index, int value);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);
}
