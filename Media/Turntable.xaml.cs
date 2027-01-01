namespace Lyra;

internal partial class Turntable : Canvas
{
    private readonly Brush _standby;
    private readonly GlassInk _titleInk, _artistInk;
    private bool _playing, _spinning, _hasCover;

    public Turntable()
    {
        InitializeComponent();
        _titleInk = GlassInk.Attach(TitleLine);
        _artistInk = GlassInk.Attach(ArtistLine);
        _standby = Label.Fill;
        IsVisibleChanged += (_, _) => UpdateMotion(false);
        Loaded += (_, _) => Unveil();
    }

    public void ShowTrack(Track song)
    {
        bool change = song.Title != TitleLine.Text || song.Artist != ArtistLine.Text;
        if (change)
        {
            TitleLine.Text = song.Title;
            ArtistLine.Text = song.Artist;
            SetTop(TitleLine, string.IsNullOrWhiteSpace(song.Artist) ? 244 : 232);
            _ = Dispatcher.InvokeAsync(() =>
            {
                _titleInk.Update();
                _artistInk.Update();
            }, DispatcherPriority.Loaded);
            Motion.Rise(TitleLine, 14, 55);
            Motion.Rise(ArtistLine, 11, 125);
        }

        // Playback status events often repeat the same artwork. Keep the
        // label steady on pause and resume, but allow late artwork to arrive.
        if (change || _hasCover != (song.Cover != null))
        {
            Previous.Fill = Label.Fill;
            Label.Fill = song.Cover == null ? _standby : new ImageBrush(song.Cover) { Stretch = Stretch.UniformToFill };
            _hasCover = song.Cover != null;
            var oldSpin = new RotateTransform();
            Previous.RenderTransform = oldSpin;
            Motion.Move(oldSpin, RotateTransform.AngleProperty, 22, 360, 0, spring: false);
            Motion.Fade(Previous, 0, 380, 1, finished: () => Previous.Fill = null);
            var scale = new ScaleTransform();
            var turn = new RotateTransform();
            Label.RenderTransform = new TransformGroup { Children = { scale, turn } };
            Motion.Move(scale, ScaleTransform.ScaleXProperty, 1, 660, .68, 40);
            Motion.Move(scale, ScaleTransform.ScaleYProperty, 1, 660, .68, 40);
            Motion.Move(turn, RotateTransform.AngleProperty, 0, 740, -32, 40);
            Motion.Fade(Label, 1, 335, 0, 40);
            Unveil();
        }
        _playing = song.Playing;
        UpdateMotion(change);
    }

    public void SetRhythm(double strength)
    {
        if (!_playing || !IsVisible || !Motion.Enabled) return;
        double expansion = 1 + .112 * strength;
        Motion.Move(Wave, ScaleTransform.ScaleXProperty, expansion, 370, 1, spring: false);
        Motion.Move(Wave, ScaleTransform.ScaleYProperty, expansion, 370, 1, spring: false);
        Motion.Fade(Pulse, 0, 420, strength);
        double peak = 1 + .032 * strength;
        var recoil = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        recoil.KeyFrames.Add(new LinearDoubleKeyFrame(peak, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(44))));
        recoil.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(260)),
            new CubicEase { EasingMode = EasingMode.EaseOut }));
        BeatScale.BeginAnimation(ScaleTransform.ScaleXProperty, recoil);
        BeatScale.BeginAnimation(ScaleTransform.ScaleYProperty, recoil);
    }

    private void Unveil()
    {
        if (!Motion.Enabled) return;
        Motion.Move(Reflection, TranslateTransform.XProperty, .98, 1000, -.92, 80, spring: false);
        Motion.Fade(Sweep, 0, 1350, 1, 145);
    }

    private void UpdateMotion(bool changedTrack)
    {
        bool running = _playing && IsVisible;
        if (!Motion.Enabled)
        {
            Spin.BeginAnimation(RotateTransform.AngleProperty, null);
            Arm.BeginAnimation(RotateTransform.AngleProperty, null);
            Arm.Angle = running ? 11 : -10;
            _spinning = false;
            return;
        }
        if (changedTrack && running && _spinning)
        {
            // Lift to the outer groove before setting down on the new record.
            Motion.Move(Arm, RotateTransform.AngleProperty, -3, 235, spring: false, finished: () =>
            {
                if (_spinning) Motion.Move(Arm, RotateTransform.AngleProperty, 11, 700, delay: 60);
            });
        }
        if (_spinning == running) return;
        _spinning = running;
        Motion.Move(Arm, RotateTransform.AngleProperty, running ? 11 : -10, 780, delay: running ? 115 : 0);
        double angle = Spin.Angle % 360;
        Spin.BeginAnimation(RotateTransform.AngleProperty, null);
        Spin.Angle = angle;
        const double speed = 360d / 13;
        const double ramp = .84;
        double coast = angle + speed * ramp / 2;
        Spin.Angle = coast;
        var ease = new DoubleAnimation(angle, coast, TimeSpan.FromSeconds(ramp))
        {
            FillBehavior = FillBehavior.Stop,
            EasingFunction = new QuadraticEase { EasingMode = running ? EasingMode.EaseIn : EasingMode.EaseOut }
        };
        if (running)
        {
            ease.Completed += (_, _) =>
            {
                if (!_spinning || !IsVisible) return;
                var spin = new DoubleAnimation(coast, coast + 360, TimeSpan.FromSeconds(13))
                    { RepeatBehavior = RepeatBehavior.Forever };
                Timeline.SetDesiredFrameRate(spin, 60);
                Spin.BeginAnimation(RotateTransform.AngleProperty, spin);
            };
        }
        Spin.BeginAnimation(RotateTransform.AngleProperty, ease);
    }
}
