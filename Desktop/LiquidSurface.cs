using ShapePath = System.Windows.Shapes.Path;

namespace Lyra;

// All folder lenses share the containing pane's live texture.
internal sealed class LiquidSurface : Grid
{
    private readonly MatrixTransform _projection = new();
    private readonly ImageBrush _map = new() { ViewportUnits = BrushMappingMode.Absolute };
    private Backdrop? _source;
    internal bool HasBackdrop => _source != null;
    private Matrix _toPixels;
    private readonly GlassEffect? _effect;
    private readonly Grid _face;
    private readonly ShapePath? _fallbackRim;
    private readonly double _radius;
    private readonly Border _image;
    private readonly TranslateTransform _parallax = new();
    private readonly Border _halo;
    private readonly TranslateTransform _sweep = new();
    private readonly RadialGradientBrush _light = new(Design.ColorOf("#48FFFFFF"), Colors.Transparent);
    private readonly bool _small;
    private bool _folderTransition;
    private LiquidSurface? _parent;
    internal event Action? ViewChanged;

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
        _map.Transform = _projection;
        _image = new Border { Background = Design.Brush("#01000000"), IsHitTestVisible = false };
        if (_effect != null) _image.Effect = _effect;
        face.Children.Add(_image);
        // Very low-alpha glints keep the shape draggable on flat backgrounds,
        // even while an image is loading or GPU effects are unavailable.
        face.Children.Add(new Border
        {
            Background = Design.Gradient(1.22, (small ? "#1CFFFFFF" : "#0EFFFFFF", 0),
                ("#01FFFFFF", .32), ("#01FFFFFF", .77), ("#08FFFFFF", 1)),
            IsHitTestVisible = false
        });
        _halo = new Border { Background = _light, Opacity = 0, IsHitTestVisible = false };
        face.Children.Add(_halo);
        if (!small)
        {
            var sheen = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0), EndPoint = height > width ? new Point(.24, 1) : new Point(1, .24),
                RelativeTransform = _sweep,
                GradientStops =
                {
                    new(Colors.Transparent, .27), new(Design.ColorOf("#29FFFFFF"), .46),
                    new(Design.ColorOf("#06FFFFFF"), .52), new(Colors.Transparent, .71)
                }
            };
            _sweep.X = _sweep.Y = 1;
            face.Children.Add(new Border { Background = sheen, IsHitTestVisible = false });
        }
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
        MouseEnter += (_, _) => { Highlight(true); Sweep(); };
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

    // Keep the background projected live while the flyout scales. Sample
    // caption contrast on the first texture and again at rest, not at every
    // transient position along the spring.
    public void BeginFolderTransition() => _folderTransition = true;

    public void EndFolderTransition()
    {
        _folderTransition = false;
        ViewChanged?.Invoke();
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

    private void Sweep(int delay = 0)
    {
        if (!Motion.Enabled || _small) return;
        var axis = Height > Width ? TranslateTransform.YProperty : TranslateTransform.XProperty;
        _sweep.X = _sweep.Y = 0;
        Motion.Move(_sweep, axis, 1, 970, -.82, delay, spring: false);
    }

    public void Form(bool opening, int delay = 0)
    {
        _effect?.Form(opening, delay);
        if (opening) Sweep(delay + 110);
    }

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
        region.Transform(_toPixels);
        return _source?.LightUnder(region);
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
        if (_parent?._source is { } source && _parent.RestingPosition(this) is { } pos &&
            pos.Y + Height >= 0 && pos.Y <= _parent.Height) Project(source);
        else ClearBackdrop();
    }

    public void Highlight(bool on)
    {
        _effect?.Highlight(on);
        Motion.Fade(_halo, on ? (_effect == null ? .46 : .25) : 0, on ? 155 : 410);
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
        double amount = _small ? 8 : 9;
        if (!_small && Height != Width) return;
        _parallax.BeginAnimation(TranslateTransform.XProperty, null);
        _parallax.BeginAnimation(TranslateTransform.YProperty, null);
        _parallax.X = (at.X - .5) * amount;
        _parallax.Y = (at.Y - .5) * amount;
    }

    public void Press(bool held) => _effect?.Press(held);
    public void Ripple(Point p) => _effect?.Ripple(Normalize(p));

    public void ClearBackdrop()
    {
        if (_source == null) return;
        _source = null;
        _map.ImageSource = null;
        _image.Background = Design.Brush("#01000000");
        ViewChanged?.Invoke();
    }

    // Invert the full visual-to-desktop transform. This includes DPI, the
    // Viewbox, animated rotation/stretch, and scroll offsets in folder tiles.
    public void Project(Backdrop source, bool changed = false)
    {
        if (source.Texture is not { } texture || !IsLoaded || PresentationSource.FromVisual(this) == null) return;
        var p = PointToScreen(default);
        var x = (PointToScreen(new Point(Width, 0)) - p) / Width;
        var y = (PointToScreen(new Point(0, Height)) - p) / Height;
        var matrix = new Matrix(x.X, x.Y, y.X, y.Y, p.X - source.Area.X, p.Y - source.Area.Y);
        if (!matrix.HasInverse) return;
        bool newTexture = _map.ImageSource != texture;
        if (newTexture || matrix != _toPixels)
        {
            _source = source;
            _toPixels = matrix;
            matrix.Invert();
            _projection.Matrix = matrix;
            if (newTexture)
            {
                _map.Viewport = new Rect(0, 0, texture.PixelWidth, texture.PixelHeight);
                _map.ImageSource = texture;
                _image.Background = _map;
                if (_effect == null) ApplyFinish(false);
            }
            changed = true;
        }
        if (changed && (!_folderTransition || newTexture)) ViewChanged?.Invoke();
    }
}
