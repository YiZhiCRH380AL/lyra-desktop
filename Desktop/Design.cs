using System.Windows.Media.Effects;

namespace Lyra;

internal static class Design
{
    public static Color ColorOf(string value) => (Color)ColorConverter.ConvertFromString(value);
    public static SolidColorBrush Brush(string value)
    {
        var brush = new SolidColorBrush(ColorOf(value));
        brush.Freeze();
        return brush;
    }

    public static LinearGradientBrush Gradient(double angle, params (string color, double at)[] stops)
    {
        var result = new LinearGradientBrush { StartPoint = new(.5 - .5 * Math.Cos(angle), .5 - .5 * Math.Sin(angle)),
                                               EndPoint = new(.5 + .5 * Math.Cos(angle), .5 + .5 * Math.Sin(angle)) };
        foreach (var (color, at) in stops) result.GradientStops.Add(new(ColorOf(color), at));
        result.Freeze();
        return result;
    }

    public static DropShadowEffect Shadow(double blur = 6, double depth = 2, double opacity = .38)
        => new() { BlurRadius = blur, Direction = 270, ShadowDepth = depth, Opacity = opacity, Color = Colors.Black };

    public static TextBlock Label(string text, double size, bool bold = false)
        => new()
        {
            Text = text, FontSize = size, Style = (Style)Application.Current.FindResource("LyraText"),
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Medium,
            TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
            Effect = Shadow(5, 1.2, .48), VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };

    public static void Ease(Animatable target, DependencyProperty property, double to, int ms, double? from = null)
    {
        if (!SystemParameters.ClientAreaAnimation) ms = 0;
        var motion = new DoubleAnimation
        {
            From = from ?? (double)target.GetValue(property), To = to,
            Duration = TimeSpan.FromMilliseconds(ms), FillBehavior = FillBehavior.Stop,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        target.SetValue(property, to);
        target.BeginAnimation(property, motion);
    }

    public static void Fade(UIElement target, int ms = 240)
    {
        if (!SystemParameters.ClientAreaAnimation) return;
        target.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, target.Opacity,
            TimeSpan.FromMilliseconds(ms)) { FillBehavior = FillBehavior.Stop });
    }
}
