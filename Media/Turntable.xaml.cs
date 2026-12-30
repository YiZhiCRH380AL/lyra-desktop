namespace Lyra;

internal partial class Turntable : Canvas
{
    private readonly Brush _standby;
    private bool _playing;
    private bool _spinning;

    public Turntable()
    {
        InitializeComponent();
        _standby = Label.Fill;
        IsVisibleChanged += (_, _) => UpdateMotion();
    }

    public void ShowTrack(Track song)
    {
        if (song.Title != TitleLine.Text || song.Artist != ArtistLine.Text)
        {
            Design.Fade(TitleLine);
            Design.Fade(ArtistLine);
        }
        TitleLine.Text = song.Title;
        ArtistLine.Text = song.Artist;
        SetTop(TitleLine, string.IsNullOrWhiteSpace(song.Artist) ? 244 : 232);
        Label.Fill = song.Cover == null ? _standby : new ImageBrush(song.Cover) { Stretch = Stretch.UniformToFill };
        Design.Fade(Label, 320);
        _playing = song.Playing;
        UpdateMotion();
    }

    private void UpdateMotion()
    {
        bool shouldSpin = _playing && IsVisible && SystemParameters.ClientAreaAnimation;
        if (_spinning == shouldSpin) return;
        _spinning = shouldSpin;
        Design.Ease(Arm, RotateTransform.AngleProperty, shouldSpin ? 11 : -10, 640);
        double angle = Spin.Angle % 360;
        Spin.BeginAnimation(RotateTransform.AngleProperty, null);
        Spin.Angle = angle;
        if (!shouldSpin) return;
        var motion = new DoubleAnimation(angle, angle + 360, TimeSpan.FromSeconds(16))
            { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(motion, 60);
        Spin.BeginAnimation(RotateTransform.AngleProperty, motion);
    }
}
