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
    private readonly Grid _face;
    private readonly ShapePath? _fallbackRim;
    private readonly double _radius;
    private readonly Border _image;
    private readonly TranslateTransform _parallax = new();
    private readonly Border _halo;
    private readonly RadialGradientBrush _light = new(Design.ColorOf("#48FFFFFF"), Colors.Transparent);
    private readonly bool _small;
    private LiquidSurface? _parent;
    internal event Action? ViewChanged;
    private (Bounds screen, Bounds pane)? _last;
    private int _request;

    public LiquidSurface(int width, int height, double radius, UIElement content, bool small = false)
    {
        Width = width;
        Height = height;
        _small = small;
        _radius = radius;
        var shape = GlassContour.Make(width, height, radius);
        _effect = GlassEffect.Create(new Size(width, height), radius, small);
        Children.Add(GlassContour.OuterShadow(shape, small));
        var face = _face = new Grid { Clip = shape, Background = Brushes.Transparent };
        Children.Add(face);
        _image = new Border { Background = _map, IsHitTestVisible = false, Opacity = 0 };
        if (_effect != null) _image.Effect = _effect;
        face.Children.Add(_image);
        // Very low-alpha glints keep the shape draggable on flat wallpapers,
        // even while an image is loading or GPU effects are unavailable.
        face.Children.Add(new Border
        {
            Background = Design.Gradient(1.22, (small ? "#1CFFFFFF" : "#0EFFFFFF", 0),
                ("#01FFFFFF", .32), ("#01FFFFFF", .77), ("#08FFFFFF", 1)),
            IsHitTestVisible = false
        });
        _halo = new Border { Background = _light, Opacity = 0, IsHitTestVisible = false };
        face.Children.Add(_halo);
        face.Children.Add(new Grid { RenderTransform = _parallax, Children = { content } });
        if (_effect == null) face.Children.Add(_fallbackRim = new ShapePath
        {
            Data = shape, StrokeThickness = 1.95,
            Stroke = Design.Gradient(.83, ("#E0FFFFFF", 0), ("#47FFFFFF", .34),
                ("#16000000", .52), ("#32FFFFFF", .73), ("#C5FFFFFF", 1)), IsHitTestVisible = false
        });
        Loaded += (_, _) =>
        {
            ApplyFinish(false);
            App.State.FinishChanged += FinishChanged;
        };
        Unloaded += (_, _) => App.State.FinishChanged -= FinishChanged;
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
        AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => ViewChanged?.Invoke()));
    }

    public void SetWidth(int width)
    {
        if (Width == width) return;
        Width = width;
        var shape = GlassContour.Make(width, Height, _radius);
        _face.Clip = shape;
        Children.RemoveAt(0);
        Children.Insert(0, GlassContour.OuterShadow(shape, _small));
        if (_fallbackRim != null) _fallbackRim.Data = shape;
        _effect?.SetSize(width, Height);
    }

    private void FinishChanged() => ApplyFinish(true);

    private void ApplyFinish(bool animate)
    {
        double diffusion = App.State.Finish switch
        {
            GlassFinish.Crystal => .035,
            GlassFinish.Soft => .46,
            _ => .16
        };
        _effect?.SetDiffusion(diffusion, animate);
        if (_map.ImageSource != null && _effect == null)
            Motion.Fade(_image, diffusion, animate ? 330 : 0);
    }

    public void Form(bool opening, int delay = 0) => _effect?.Form(opening, delay);

    // Sample the final layout even while the folder or a label is springing in.
    // TranslatePoint would include the transient animated scale and offset.
    internal Point? RestingPosition(Visual child)
    {
        Point position = new();
        Visual? node = child;
        while (node != this)
        {
            if (node == null) return null;
            position += VisualTreeHelper.GetOffset(node);
            node = VisualTreeHelper.GetParent(node) as Visual;
        }
        return position;
    }

    internal (double average, int range)? LightUnder(Rect region)
    {
        if (_texture == null || _map.ImageSource == null) return null;
        var crop = _map.Viewbox;
        double dx = crop.Width / Width, dy = crop.Height / Height;
        return _texture.LightUnder(new Rect(crop.X + region.X * dx, crop.Y + region.Y * dy,
            region.Width * dx, region.Height * dy));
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
        if (_parent?._map.ImageSource == null || _parent.RestingPosition(this) is not { } origin) return;
        var box = _parent._map.Viewbox;
        var dx = box.Width / _parent.Width;
        var dy = box.Height / _parent.Height;
        SetCrop(_parent._map.ImageSource, new Rect(box.X + origin.X * dx, box.Y + origin.Y * dy, Width * dx, Height * dy));
    }

    public void Highlight(bool on)
    {
        _effect?.Highlight(on);
        Motion.Fade(_halo, on ? (_effect == null ? .29 : .095) : 0, on ? 180 : 370);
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
        bool first = _map.ImageSource == null;
        _map.ImageSource = texture;
        _map.Viewbox = box;
        if (first)
        {
            if (_effect != null) Motion.Fade(_image, 1, 190);
            else ApplyFinish(true);
        }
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
