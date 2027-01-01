namespace Lyra;

internal static class Motion
{
    // A damped oscillator starting at rest. The final sample is normalized so
    // removing the animation clock does not move the element by a fraction.
    private sealed class SpringCurve : EasingFunctionBase
    {
        public SpringCurve() => EasingMode = EasingMode.EaseIn;
        protected override Freezable CreateInstanceCore() => new SpringCurve();
        private static double Offset(double t) =>
            Math.Exp(-6.5 * t) * (Math.Cos(9.8 * t) + 6.5 / 9.8 * Math.Sin(9.8 * t));
        protected override double EaseInCore(double t) => (1 - Offset(t)) / (1 - Offset(1));
    }

    public static bool Enabled => SystemParameters.ClientAreaAnimation;

    public static void Move(DependencyObject target, DependencyProperty property, double to,
        int ms, double? from = null, int delay = 0, bool spring = true, Action? finished = null)
    {
        var owner = (IAnimatable)target;
        double start = from ?? (double)target.GetValue(property);
        owner.BeginAnimation(property, null);
        target.SetValue(property, to);
        if (!Enabled || ms < 1)
        {
            finished?.Invoke();
            return;
        }
        IEasingFunction curve = spring ? new SpringCurve() : new CubicEase { EasingMode = EasingMode.EaseOut };
        var frames = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        if (delay > 0)
            frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
        frames.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + ms)), curve));
        if (finished != null) frames.Completed += (_, _) => finished();
        owner.BeginAnimation(property, frames);
    }

    public static void Fade(UIElement item, double value, int ms, double? from = null, int delay = 0, Action? finished = null)
        => Move(item, UIElement.OpacityProperty, value, ms, from, delay, false, finished);

    public static void Rise(FrameworkElement item, double y, int delay = 0)
    {
        var translate = new TranslateTransform();
        item.RenderTransform = translate;
        Move(translate, TranslateTransform.YProperty, 0, 490, y, delay);
        Fade(item, 1, 260, 0, delay);
    }
}
