using System.Windows.Media.Effects;

namespace Lyra;

internal sealed class GlassEffect : ShaderEffect
{
    private static readonly Lazy<PixelShader> Program = new(() =>
    {
        var shader = new PixelShader
        {
            UriSource = new Uri("pack://application:,,,/Lyra;component/Assets/Liquid.ps", UriKind.Absolute)
        };
        shader.Freeze();
        return shader;
    });

    private static readonly DependencyProperty InputProperty =
        RegisterPixelShaderSamplerProperty("Input", typeof(GlassEffect), 0, SamplingMode.Bilinear);
    private static readonly DependencyProperty SizeProperty = Constant("Size", 0, new Point(1, 1));
    private static readonly DependencyProperty RadiusProperty = Constant("Radius", 1, 1d);
    private static readonly DependencyProperty PointerProperty = Constant("Pointer", 2, new Point(.5, .5));
    private static readonly DependencyProperty HoverProperty = Constant("Hover", 3, 0d);
    private static readonly DependencyProperty PressureProperty = Constant("Pressure", 4, 0d);
    private static readonly DependencyProperty WaveProperty = Constant("Wave", 5, 1d);
    private static readonly DependencyProperty OriginProperty = Constant("Origin", 6, new Point(.5, .5));
    private static readonly DependencyProperty SmallProperty = Constant("Small", 7, 0d);
    private static readonly DependencyProperty DiffusionProperty = Constant("Diffusion", 8, .16d);
    private static readonly DependencyProperty FormationProperty = Constant("Formation", 9, 1d);

    // A parameterless constructor is needed when WPF clones a Freezable.
    public GlassEffect()
    {
        PixelShader = Program.Value;
        foreach (var property in new[] { InputProperty, SizeProperty, RadiusProperty, PointerProperty,
                     HoverProperty, PressureProperty, WaveProperty, OriginProperty, SmallProperty,
                     DiffusionProperty, FormationProperty })
            UpdateShaderValue(property);
    }

    private static DependencyProperty Constant(string name, int register, object initial)
        => DependencyProperty.Register(name, initial.GetType(), typeof(GlassEffect),
            new UIPropertyMetadata(initial, PixelShaderConstantCallback(register)));

    public static GlassEffect? Create(Size size, double radius, bool compact)
    {
        if (!RenderCapability.IsPixelShaderVersionSupported(3, 0) || RenderCapability.Tier < (2 << 16)) return null;
        var effect = new GlassEffect();
        effect.SetValue(SizeProperty, new Point(size.Width, size.Height));
        effect.SetValue(RadiusProperty, radius);
        effect.SetValue(SmallProperty, compact ? 1d : 0d);
        return effect;
    }

    public void Highlight(bool lit) =>
        Motion.Move(this, HoverProperty, lit ? 1 : 0, lit ? 220 : 410, spring: false);

    public void SetSize(double width, double height) => SetValue(SizeProperty, new Point(width, height));

    internal static double DiffusionFor(GlassFinish finish) => finish switch
    {
        GlassFinish.Crystal => .035,
        GlassFinish.Soft => .46,
        _ => .16
    };

    public void SetDiffusion(double amount, bool animate) =>
        Motion.Move(this, DiffusionProperty, amount, animate ? 330 : 0, spring: false);

    public void Form(bool opening, int delay) =>
        Motion.Move(this, FormationProperty, opening ? 1 : 0, opening ? 470 : 175,
            opening ? 0 : null, delay, spring: false);

    public void PointAt(Point normalized)
    {
        // The shader interpolates in UV space; only the latest input matters.
        SetValue(PointerProperty, normalized);
    }

    public void Press(bool held) =>
        Motion.Move(this, PressureProperty, held ? 1 : 0, held ? 180 : 460);

    public void Ripple(Point normalized)
    {
        if (!Motion.Enabled) return;
        SetValue(OriginProperty, normalized);
        BeginAnimation(WaveProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(610))
            { FillBehavior = FillBehavior.Stop, EasingFunction = new PowerEase { Power = 1.35, EasingMode = EasingMode.EaseOut } });
    }
}
