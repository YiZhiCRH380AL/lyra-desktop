using System.Windows.Shapes;
namespace Lyra;

// The filaments are drawn once. Only the placement of each cached layer animates.
public sealed class Aurora : Viewbox
{
    private readonly Canvas _scene = new() { Width = 1000, Height = 640, ClipToBounds = true };
    private readonly List<TranslateTransform> _layers = [];
    private bool _moving;

    public Aurora()
    {
        IsHitTestVisible = false;
        Stretch = Stretch.UniformToFill;
        Child = _scene;
        var sky = new DrawingGroup();
        using (var dc = sky.Open())
        {
            dc.DrawRectangle(Ui.Brush("#020605"), null, new Rect(0, 0, 1000, 640));
            Glow(dc, new Point(620, 615), 630, 235, "#8410503C");
            Glow(dc, new Point(100, 215), 340, 275, "#50115F49");
            Glow(dc, new Point(875, 350), 256, 350, "#41087159");
            var stars = new Random(88);
            for (int i = 0; i < 136; i++)
            {
                double x = stars.NextDouble() * 1000, y = stars.NextDouble() * 640;
                if (Math.Abs(x - 500) < 150 && y is > 180 and < 445) continue;
                double radius = .27 + stars.NextDouble() * .64;
                dc.DrawEllipse(i % 4 == 0 ? Ui.Brush("#A2CCFFE7") : Ui.Brush("#54DFFFF3"),
                    null, new Point(x, y), radius, radius);
            }
        }
        AddDrawing(sky, false);
        AddDrawing(Flow(false), true);
        AddDrawing(Flow(true), true);
        var veil = new DrawingGroup();
        using (var dc = veil.Open())
        {
            Glow(dc, new Point(500, 289), 344, 224, "#DB020706");
            var fade = new LinearGradientBrush { StartPoint = new(.5, 0), EndPoint = new(.5, 1) };
            fade.GradientStops.Add(new(Color.FromArgb(128, 0, 0, 0), 0));
            fade.GradientStops.Add(new(Color.FromArgb(0, 0, 0, 0), .18));
            fade.GradientStops.Add(new(Color.FromArgb(0, 0, 0, 0), .81));
            fade.GradientStops.Add(new(Color.FromArgb(150, 0, 0, 0), 1));
            dc.DrawRectangle(fade, null, new Rect(0, 0, 1000, 640));
        }
        AddDrawing(veil, false);
    }

    private static void Glow(DrawingContext dc, Point center, double w, double h, string color)
    {
        var source = Ui.Brush(color).Color;
        var shade = new RadialGradientBrush(source, Color.FromArgb(0, source.R, source.G, source.B));
        dc.DrawEllipse(shade, null, center, w, h);
    }

    private static DrawingGroup Flow(bool reverse)
    {
        var group = new DrawingGroup();
        using var dc = group.Open();
        if (reverse) dc.PushTransform(new MatrixTransform(-1, 0, 0, 1, 1000, 0));
        double bias = reverse ? 120 : 0;
        for (int i = 0; i < 72; i++)
        {
            double t = i / 71d;
            var path = new StreamGeometry();
            using (var p = path.Open())
            {
                p.BeginFigure(new(-80, 52 + 285 * t + bias), false, false);
                p.BezierTo(new(252, 98 + 42 * t + bias), new(112 + t * 160, 545 - 135 * t),
                    new(476, 536 + 69 * t - bias * .5), true, false);
                p.BezierTo(new(710, 530 + t * 155), new(882, 300 + 170 * t + bias),
                    new(1080, 198 + 412 * t + bias), true, false);
            }
            path.Freeze();
            double weight = Math.Pow(Math.Sin(Math.PI * t), 3);
            var stops = new GradientStopCollection();
            void Stop(double offset, double alpha) => stops.Add(new(
                Color.FromArgb((byte)(weight * alpha), 58, 230, (byte)(reverse ? 179 : 162)), offset));
            Stop(0, 12); Stop(.2, 54); Stop(.43, 10); Stop(.6, 6); Stop(.82, 32); Stop(1, 14);
            var stroke = new LinearGradientBrush(stops, 0);
            dc.DrawGeometry(null, new Pen(stroke, i % 5 == 0 ? 1.2 : .58), path);
            if (i % 3 == 0)
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(14 * weight), 6, 156, 114)), 34), path);
        }
        if (reverse) dc.Pop();
        return group;
    }

    private void AddDrawing(DrawingGroup group, bool moves)
    {
        group.Freeze();
        var layer = new DrawingLayer(group) { Width = 1000, Height = 640 };
        if (moves)
        {
            var transform = new TranslateTransform();
            layer.RenderTransform = transform;
            _layers.Add(transform);
            if (RenderCapability.Tier > 0) layer.CacheMode = new BitmapCache();
        }
        _scene.Children.Add(layer);
    }

    public void Animate(bool run)
    {
        if (_moving == run) return;
        _moving = run;
        for (int i = 0; i < _layers.Count; i++)
        {
            var translation = _layers[i];
            void Drift(DependencyProperty property, double end, double seconds)
            {
                DoubleAnimation? animation = run ? new DoubleAnimation(0, end, TimeSpan.FromSeconds(seconds)) {
                    AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase {
                        EasingMode = EasingMode.EaseInOut }
                } : null;
                if (animation != null) Timeline.SetDesiredFrameRate(animation, 24);
                translation.BeginAnimation(property, animation);
            }
            Drift(TranslateTransform.XProperty, i == 0 ? 48 : -44, 9 + 4 * i);
            Drift(TranslateTransform.YProperty, i == 0 ? -39 : 46, 7 + 3 * i);
        }
    }

    private sealed class DrawingLayer(DrawingGroup drawing) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc) => dc.DrawDrawing(drawing);
    }
}
