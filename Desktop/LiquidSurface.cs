using Bounds = System.Drawing.Rectangle;
using ShapePath = System.Windows.Shapes.Path;

namespace Lyra;

// The main pane and small folder lenses sample one frozen monitor texture.
// Altering the crop is sufficient for a drag. No screen capture or per-frame
// CPU pixel buffer is involved.
internal sealed class LiquidSurface : Grid
{
    private readonly ImageBrush _map = new() { Stretch = Stretch.Fill };
    private readonly GlassEffect? _effect;
    private readonly Border _image;
    private readonly TranslateTransform _parallax = new();
    private readonly Border _halo;
    private readonly RadialGradientBrush _light = new(Design.ColorOf("#48FFFFFF"), Colors.Transparent);
    private readonly bool _small;
    private LiquidSurface? _parent;
    private event Action? ViewChanged;
    private (Bounds screen, Bounds pane)? _last;
    private int _request;

    public LiquidSurface(int width, int height, double radius, UIElement content, bool small = false)
    {
        Width = width;
        Height = height;
        _small = small;
        var shape = GlassContour.Make(width, height, radius);
        _effect = GlassEffect.Create(new Size(width, height), radius, small);
        Children.Add(new ShapePath
        {
            Data = shape, Fill = Design.Brush(small ? "#51121C28" : "#78122030"),
            Effect = small ? Design.Shadow(7, 3, .52) : Design.Shadow(17, 6, .63),
            IsHitTestVisible = false
        });
        var face = new Grid { Clip = shape, Background = Brushes.Transparent };
        Children.Add(face);
        _image = new Border { Background = _map, IsHitTestVisible = false };
        if (_effect != null) _image.Effect = _effect;
        else _image.Opacity = .64;
        face.Children.Add(_image);
        face.Children.Add(new Border
        {
            Background = Design.Gradient(1.3, (small ? "#5CFFFFFF" : "#20FFFFFF", 0),
                ("#02FFFFFF", .4), ("#0A06182C", .76), ("#25324668", 1)),
            IsHitTestVisible = false
        });
        _halo = new Border { Background = _light, Opacity = 0, IsHitTestVisible = false };
        face.Children.Add(_halo);
        face.Children.Add(new Grid { RenderTransform = _parallax, Children = { content } });
        face.Children.Add(new ShapePath
        {
            Data = shape, StrokeThickness = _effect == null ? 2.6 : 1.65,
            Stroke = Design.Gradient(.83, ("#CFFFFFFF", 0), ("#18FFFFFF", .34),
                ("#03FFFFFF", .47), ("#32FFFFFF", .73), ("#CAFFFFFF", 1)), IsHitTestVisible = false
        });
        if (small)
        {
            Loaded += Connect;
            Unloaded += Disconnect;
            return;
        }
        MouseEnter += (_, _) => Highlight(true);
        MouseLeave += (_, _) => { Highlight(false); if (Mouse.LeftButton != MouseButtonState.Pressed) Press(false); };
        MouseMove += (_, e) => Follow(e.GetPosition(this));
        PreviewMouseLeftButtonDown += (_, e) => { Ripple(e.GetPosition(this)); Press(true); };
        LostMouseCapture += (_, _) => Press(false);
        PreviewMouseLeftButtonUp += (_, _) => Press(false);
        PreviewDragEnter += (_, _) => Highlight(true);
        PreviewDragLeave += (_, _) => Highlight(false);
        PreviewDragOver += (_, e) => Follow(e.GetPosition(this));
        PreviewDrop += (_, e) => { Highlight(false); Ripple(e.GetPosition(this)); };
    }

    private void Connect(object sender, RoutedEventArgs e)
    {
        DependencyObject? node = VisualTreeHelper.GetParent(this);
        while (node != null && node is not LiquidSurface) node = VisualTreeHelper.GetParent(node);
        if (node is not LiquidSurface parent || parent == _parent) return;
        _parent = parent;
        parent.ViewChanged += CropFolder;
        LayoutUpdated += OnLayout;
        CropFolder();
    }

    private void OnLayout(object? sender, EventArgs e) => CropFolder();

    private void Disconnect(object sender, RoutedEventArgs e)
    {
        LayoutUpdated -= OnLayout;
        if (_parent != null) _parent.ViewChanged -= CropFolder;
        _parent = null;
    }

    private void CropFolder()
    {
        if (_parent == null || _parent._map.ImageSource == null || !_parent.IsAncestorOf(this)) return;
        var origin = TranslatePoint(new Point(), _parent);
        var box = _parent._map.Viewbox;
        var dx = box.Width / _parent.Width;
        var dy = box.Height / _parent.Height;
        SetCrop(_parent._map.ImageSource, new Rect(box.X + origin.X * dx, box.Y + origin.Y * dy, Width * dx, Height * dy));
    }

    public void Highlight(bool on)
    {
        _effect?.Highlight(on);
        Motion.Fade(_halo, on ? (_effect == null ? .68 : .21) : 0, on ? 180 : 370);
        if (on) return;
        Motion.Move(_parallax, TranslateTransform.XProperty, 0, 460);
        Motion.Move(_parallax, TranslateTransform.YProperty, 0, 460);
    }

    private Point Normalize(Point p) => new(Math.Clamp(p.X / Width, 0, 1), Math.Clamp(p.Y / Height, 0, 1));

    public void Follow(Point p)
    {
        if (!Motion.Enabled) return;
        var at = Normalize(p);
        _light.Center = _light.GradientOrigin = at;
        _effect?.PointAt(at);
        double amount = _small ? 6 : 4;
        if (!_small && Height != Width) return;
        _parallax.BeginAnimation(TranslateTransform.XProperty, null);
        _parallax.BeginAnimation(TranslateTransform.YProperty, null);
        _parallax.X = (at.X - .5) * amount;
        _parallax.Y = (at.Y - .5) * amount;
    }

    public void Press(bool held) => _effect?.Press(held);
    public void Ripple(Point p) => _effect?.Ripple(Normalize(p));

    private void SetCrop(ImageSource texture, Rect box)
    {
        if (_map.ImageSource == texture && _map.Viewbox == box) return;
        _map.ImageSource = texture;
        _map.Viewbox = box;
        ViewChanged?.Invoke();
    }

    public async void Refract(Bounds monitor, Bounds pane, bool force)
    {
        if (!force && _last == (monitor, pane)) return;
        bool reload = force || _last?.screen != monitor || _texture == null;
        _last = (monitor, pane);
        if (reload && (!_loading || force || _target != monitor))
        {
            int request = ++_request;
            _target = monitor;
            _loading = true;
            try
            {
                var texture = await Task.Run(() => Wallpaper.For(monitor));
                if (request != _request) return;
                _texture = texture;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                System.Diagnostics.Trace.WriteLine(e);
                return;
            }
            finally { if (request == _request) _loading = false; }
        }
        if (_loading || _texture == null || !IsLoaded || _last is not { } current) return;
        var pos = current.pane;
        double w = _texture.Width, h = _texture.Height;
        SetCrop(_texture.Texture, new Rect((pos.Left - current.screen.Left) / w,
            (pos.Top - current.screen.Top) / h, pos.Width / w, pos.Height / h));
    }

    private Bounds _target;
    private Wallpaper? _texture;
    private bool _loading;
}
