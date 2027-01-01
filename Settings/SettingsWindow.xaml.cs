using System.Reflection;
using System.Windows.Shapes;

namespace Lyra;

internal partial class SettingsWindow : Window
{
    private static readonly int[] Percentages = [70, 85, 100, 115, 130, 150];
    private readonly GlassEffect? _glass;
    private readonly DispatcherTimer _notice = new() { Interval = TimeSpan.FromSeconds(6) };

    public SettingsWindow(GlassWindow player, GlassWindow shelf, GlassWindow dock,
        GlassWindow memo, Action toggleMemo, Action updateRhythm)
    {
        InitializeComponent();
        // Fit shorter work areas and high scaling without cutting off controls.
        var area = SystemParameters.WorkArea;
        double fit = Math.Min(1, Math.Min(area.Width / Width, area.Height / Height));
        Width *= fit;
        Height *= fit;
        var version = typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        VersionLabel.Text = "v" + version?.InformationalVersion.Split('+')[0];
        _notice.Tick += (_, _) =>
        {
            _notice.Stop();
            StatusIcon.Visibility = Visibility.Visible;
            Status.Text = "更改自动保存";
        };
        Activated += (_, _) =>
        {
            AutoStart.IsChecked = Startup.Enabled;
            Topmost = App.State.AlwaysOnTop;
        };
        Deactivated += (_, _) => Topmost = false;
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Loaded += (_, _) => Motion.Rise(Lens, 12);

        _glass = SetupLens();
        foreach (RadioButton option in Finishes.Children)
        {
            var finish = Enum.Parse<GlassFinish>((string)option.Tag);
            option.IsChecked = finish == App.State.Finish;
            option.Checked += (_, _) =>
            {
                App.State.ChangeFinish(finish);
                UpdateLens(true);
            };
        }
        WireSwitch(Live, () => App.State.LiveGlass, enabled =>
        {
            App.State.ChangeLiveGlass(enabled);
            UpdateLens(true);
        });
        WireSwitch(Pin, () => App.State.AlwaysOnTop, enabled =>
        {
            App.State.ChangeAlwaysOnTop(enabled);
            Topmost = enabled && IsActive;
        });
        WireSwitch(AutoStart, () => Startup.Enabled, Startup.Change);
        UpdateLens(false);

        BindSize(RecordSize, RecordValue, player);
        BindSize(ShelfSize, ShelfValue, shelf);
        BindSize(DockSize, DockValue, dock);
        AlignShelf.Click += (_, _) =>
        {
            shelf.AlignTo(player);
            ShelfSize.Value = RecordSize.Value;
            Motion.Rise(ShelfValue, 4);
        };

        BindSize(MemoSize, MemoValue, memo);
        WireSwitch(MemoVisible, () => App.State.ShowMemo, _ => toggleMemo());
        UpdateMemoState(App.State.ShowMemo);
        WireSwitch(Beat, () => App.State.Rhythm, enabled =>
        {
            App.State.Rhythm = enabled;
            updateRhythm();
            App.State.Save();
        });
        Closed += (_, _) => _notice.Stop();
    }

    public void ShowNotice(string message)
    {
        StatusIcon.Visibility = Visibility.Collapsed;
        Status.Text = message;
        _notice.Stop();
        _notice.Start();
    }

    public void UpdateMemoState(bool visible)
    {
        MemoVisible.IsChecked = visible;
        MemoSize.IsEnabled = visible;
        MemoSize.Opacity = MemoValue.Opacity = visible ? 1 : .4;
    }

    private static void WireSwitch(CheckBox control, Func<bool> read, Action<bool> apply)
    {
        control.IsChecked = read();
        control.Click += (_, _) =>
        {
            bool desired = control.IsChecked == true;
            apply(desired);
            control.IsChecked = read();
            if (control.IsChecked == desired && control.Template.FindName("Thumb", control) is Ellipse thumb)
            {
                var shift = new TranslateTransform();
                thumb.RenderTransform = shift;
                Motion.Move(shift, TranslateTransform.XProperty, 0, 185, desired ? -22 : 22, spring: false);
            }
        };
    }

    private static void BindSize(Slider slider, TextBlock label, GlassWindow widget)
    {
        int percent = (int)Math.Round(widget.Scale * 100);
        slider.Maximum = Percentages.Length - 1;
        slider.Value = Array.IndexOf(Percentages, Percentages.MinBy(v => Math.Abs(v - percent)));
        label.Text = $"{percent}%";
        slider.ValueChanged += (_, e) =>
        {
            int next = Percentages[(int)Math.Round(e.NewValue)];
            label.Text = $"{next}%";
            if (Math.Abs(widget.Scale - next / 100d) > .001) widget.ResizeTo(next / 100d);
        };
    }

    // Both layers use exactly the same crop of the bundled artwork. The
    // shader transmits the first layer wherever refraction is transparent.
    private GlassEffect? SetupLens()
    {
        var shape = GlassContour.Make(300, 300, 56);
        Caster.Data = GlassFace.Clip = Outline.Data = shape;
        double fraction = Lens.Width / Preview.Width;
        double inset = (1 - fraction) / 2;
        var crop = new ImageBrush((ImageSource)FindResource("Silk"))
        {
            Viewbox = new Rect(inset, inset, fraction, fraction), Stretch = Stretch.Fill
        };
        crop.Freeze();
        Sample.Background = Refraction.Background = crop;
        var effect = GlassEffect.Create(new Size(300, 300), 56, false);
        if (effect == null)
        {
            Refraction.Visibility = Visibility.Collapsed;
            Outline.Stroke = Design.Brush("#A0FFFFFF");
            return null;
        }
        Refraction.Effect = effect;
        Lens.MouseEnter += (_, _) => effect.Highlight(true);
        Lens.MouseLeave += (_, _) => effect.Highlight(false);
        Lens.MouseMove += (_, e) =>
        {
            var p = e.GetPosition(GlassFace);
            effect.PointAt(new Point(p.X / 300, p.Y / 300));
        };
        return effect;
    }

    private void UpdateLens(bool animate)
    {
        double diffusion = GlassEffect.DiffusionFor(App.State.Finish);
        _glass?.SetDiffusion(diffusion, animate);
        if (_glass != null)
        {
            Refraction.Background = App.State.LiveGlass ? Sample.Background : Brushes.Transparent;
            if (animate) _glass.Ripple(new Point(.5, .58));
        }
        // Give the small preview enough contrast to distinguish the finishes.
        Motion.Fade(Gloss, .38 + diffusion * 1.3, animate ? 220 : 0);
    }

    public void ShowTrack(Track track) => Record.ShowTrack(track with { Playing = false });
    private void MinimizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
