using Bounds = System.Drawing.Rectangle;

namespace Lyra;

internal sealed class LiquidSurface : Grid
{
    private readonly Image _lens = new() { Stretch = Stretch.Fill, Opacity = .92, IsHitTestVisible = false };
    private readonly RadialGradientBrush _glint = new(Design.ColorOf("#2CFFFFFF"), Colors.Transparent)
    {
        RadiusX = .50, RadiusY = .52
    };
    private readonly int _width, _height;
    private readonly WriteableBitmap _glass;
    private readonly int[] _pixels;
    private readonly double _radius;
    private readonly Border _reflection;
    private LensPoint[]? _profile;
    private bool _drawing;
    private (Bounds screen, Bounds pane)? _next;
    private (Bounds screen, Bounds pane)? _last;
    private readonly record struct LensPoint(float U, float V, float Light);

    public LiquidSurface(int width, int height, double radius, UIElement content)
    {
        Width = width;
        Height = height;
        _width = (int)(width * 1.5);
        _height = (int)(height * 1.5);
        _glass = new WriteableBitmap(_width, _height, 96, 96, PixelFormats.Bgr32, null);
        _pixels = new int[_width * _height];
        _radius = radius * 1.5;
        var corners = new CornerRadius(radius);
        Children.Add(new Border
        {
            CornerRadius = corners, Background = Design.Brush("#A5253039"),
            Effect = Design.Shadow(17, 5, .44), IsHitTestVisible = false
        });
        var face = new Grid
        {
            Clip = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius),
            Background = Brushes.Transparent
        };
        Children.Add(face);
        face.Children.Add(_lens);
        face.Children.Add(new Border
        {
            Background = Design.Gradient(1.12, ("#3AFFFFFF", 0), ("#04FFFFFF", .37),
                ("#03000814", .6), ("#20071521", 1)), IsHitTestVisible = false
        });
        _reflection = new Border { Background = _glint, Opacity = 0, IsHitTestVisible = false };
        face.Children.Add(_reflection);
        face.Children.Add(content);
        face.Children.Add(new Border
        {
            BorderThickness = new(1.35), CornerRadius = corners,
            BorderBrush = Design.Gradient(.91, ("#F5FFFFFF", 0), ("#8AFFFFFF", .22),
                ("#25FFFFFF", .48), ("#47FFFFFF", .68), ("#CEFFFFFF", 1)),
            IsHitTestVisible = false
        });
        face.Children.Add(new Border
        {
            Margin = new(1.6), BorderThickness = new(.8), CornerRadius = new(radius - 1.6),
            BorderBrush = Design.Gradient(1.45, ("#48FFFFFF", 0), ("#00FFFFFF", .52), ("#38091622", 1)),
            IsHitTestVisible = false
        });
        MouseEnter += (_, _) => Shine(1);
        MouseLeave += (_, _) => Shine(0);
        MouseMove += (_, e) =>
        {
            var p = e.GetPosition(this);
            _glint.Center = _glint.GradientOrigin = new(p.X / width, p.Y / height);
        };
    }

    private void Shine(double to)
    {
        var motion = new DoubleAnimation(_reflection.Opacity, to, TimeSpan.FromMilliseconds(210))
            { FillBehavior = FillBehavior.Stop };
        _reflection.Opacity = to;
        _reflection.BeginAnimation(OpacityProperty, motion);
    }

    // Keep at most one render in flight and one pending rectangle during a drag.
    public async void Refract(Bounds monitor, Bounds pane, bool force)
    {
        if (!force && _last == (monitor, pane)) return;
        _next = _last = (monitor, pane);
        if (_drawing) return;
        _drawing = true;
        try
        {
            while (_next is { } request && IsLoaded)
            {
                _next = null;
                await Task.Run(() => Draw(request.screen, request.pane));
                if (!IsLoaded) return;
                _glass.WritePixels(new Int32Rect(0, 0, _width, _height), _pixels, _width * 4, 0);
                _lens.Source ??= _glass;
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            System.Diagnostics.Trace.WriteLine(e);
        }
        finally { _drawing = false; }
    }

    private void Draw(Bounds monitor, Bounds pane)
    {
        var texture = Wallpaper.For(monitor);
        _profile ??= BuildLens();
        for (int i = 0; i < _profile.Length; i++)
        {
            var point = _profile[i];
            int color = texture.At(pane.X + point.U * pane.Width, pane.Y + point.V * pane.Height);
            int r = color >> 16, g = (color >> 8) & 255, b = color & 255;
            float luma = .21f * r + .72f * g + .07f * b;
            float baseTone = point.Light + 32 - luma * .145f;
            int Channel(float c) => Math.Clamp((int)(baseTone + .65f * c), 0, 255);
            _pixels[i] = (Channel(r) << 16) | (Channel(g + 7) << 8) | Channel(b + 16);
        }
    }

    // A rounded-rectangle distance field supplies the local normal. The curved lip
    // bends the wallpaper most strongly near the rim and catches two grazing lights.
    private LensPoint[] BuildLens()
    {
        var map = new LensPoint[_width * _height];
        for (int y = 0; y < _height; y++)
        for (int x = 0; x < _width; x++)
        {
            double dx = x + .5 - _width * .5, dy = y + .5 - _height * .5;
            double u = Math.Abs(dx) - _width * .5 + _radius;
            double v = Math.Abs(dy) - _height * .5 + _radius;
            double ox = Math.Max(u, 0), oy = Math.Max(v, 0);
            double length = Math.Sqrt(ox * ox + oy * oy);
            double depth = Math.Max(0, _radius - length - Math.Min(Math.Max(u, v), 0));
            double nx = Math.Sign(dx) * (length > 0 ? ox / length : u > v ? 1 : 0);
            double ny = Math.Sign(dy) * (length > 0 ? oy / length : u > v ? 0 : 1);
            double t = Math.Clamp(1 - depth / 25, 0, 1);
            double bend = 42 * t * t;
            double specular = Math.Pow(Math.Abs(.56 * nx + .828 * ny), 3);
            double light = (45 + 85 * specular) * Math.Exp(-depth / 3.6) -
                           (13 + 22 * specular) * Math.Exp(-Math.Pow((depth - 7) / 4.8, 2)) +
                           (5 + 9 * specular) * Math.Exp(-Math.Pow((depth - 14) / 8, 2));
            map[y * _width + x] = new((float)((x + .5 - bend * nx) / _width),
                                       (float)((y + .5 - bend * ny) / _height), (float)light);
        }
        return map;
    }
}
