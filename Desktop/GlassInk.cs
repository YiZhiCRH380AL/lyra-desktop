using System.Windows.Media.Effects;

namespace Lyra;

// Give each caption its own contrast. A light patch below a single caption
// should never require darkening the entire widget.
internal sealed class GlassInk
{
    private static readonly Brush Ink = Design.Brush("#FF161719");
    private static readonly DropShadowEffect Black = Shadow(false, false);
    private static readonly DropShadowEffect White = Shadow(true, false);
    private static readonly DropShadowEffect StrongBlack = Shadow(false, true);
    private static readonly DropShadowEffect StrongWhite = Shadow(true, true);

    private readonly FrameworkElement _label;
    private LiquidSurface? _surface;
    private bool? _dark;
    private bool _busy;

    private static DropShadowEffect Shadow(bool white, bool busy)
    {
        var effect = Design.Shadow(busy ? 3.5 : 4.5, busy ? .4 : 1, busy ? .92 : .46);
        effect.Color = white ? Colors.White : Colors.Black;
        effect.Freeze();
        return effect;
    }

    public static GlassInk Attach(FrameworkElement label) => new(label);

    private GlassInk(FrameworkElement label)
    {
        _label = label;
        label.Loaded += Connect;
        label.Unloaded += Disconnect;
        label.SizeChanged += (_, _) => Update();
    }

    private void Connect(object sender, RoutedEventArgs e)
    {
        DependencyObject? parent = _label;
        while (parent != null && parent is not LiquidSurface) parent = VisualTreeHelper.GetParent(parent);
        if (parent is not LiquidSurface owner || _surface == owner) return;
        _surface = owner;
        owner.ViewChanged += Update;
        Update();
    }

    private void Disconnect(object sender, RoutedEventArgs e)
    {
        if (_surface != null) _surface.ViewChanged -= Update;
        _surface = null;
    }

    public void Update()
    {
        if (_surface == null || !_label.IsVisible || _label.ActualWidth < 1 || _label.ActualHeight < 1) return;
        if (_surface.RestingPosition(_label) is not { } origin) return;
        var offset = origin + new Vector(_label.ActualWidth / 2, _label.ActualHeight / 2);
        if (offset.Y < 0 || offset.Y > _surface.Height) return;
        double span = _label.ActualWidth;
        if (_label is TextBlock block)
            span = Math.Min(span, Math.Max(32, block.Text.Length * block.FontSize * .83));
        var region = new Rect(offset.X - span * .5, offset.Y - 7, span, 14);
        var light = _surface.LightUnder(region) ?? (average: 0d, range: 255);

        // Use different entry/exit thresholds to avoid flicker while dragging.
        bool dark = light.average > (_dark switch { true => 110, false => 139, null => 124 });
        bool busy = light.range > (_busy ? 84 : 118);
        if (dark == _dark && busy == _busy) return;
        _dark = dark;
        _busy = busy;
        Brush brush = dark ? Ink : Brushes.White;
        if (_label is TextBlock caption) caption.Foreground = brush;
        if (_label is TextBox editor) editor.Foreground = editor.CaretBrush = brush;
        _label.Effect = dark ? (busy ? StrongWhite : White) : (busy ? StrongBlack : Black);
    }
}
