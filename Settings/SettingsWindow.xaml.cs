using System.Reflection;
using System.Windows.Automation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Lyra;

internal partial class SettingsWindow : Window
{
    private static readonly int[] Percentages = [70, 85, 100, 115, 130, 150];
    private static readonly (TaskbarMaterial Mode, string Name, string Hint)[] Options =
    [
        (TaskbarMaterial.System, "默认", "沿用 Windows 外观"),
        (TaskbarMaterial.LiquidGlass, "液态玻璃", "圆角玻璃与边缘高光"),
        (TaskbarMaterial.Frosted, "毛玻璃", "模糊任务栏后的画面"),
        (TaskbarMaterial.Acrylic, "亚克力", "模糊并叠加主题底色"),
        (TaskbarMaterial.Transparent, "透明", "保留通知区的对比底色"),
        (TaskbarMaterial.Hidden, "隐藏", "移到屏幕边缘可唤回任务栏")
    ];
    private readonly GlassEffect? _glass;
    private readonly TaskbarStyler _taskbar;
    private readonly DispatcherTimer _notice = new() { Interval = TimeSpan.FromSeconds(6) };

    public SettingsWindow(GlassWindow player, GlassWindow shelf, GlassWindow dock, TaskbarStyler taskbar)
    {
        InitializeComponent();
        _taskbar = taskbar;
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
            ReflectTaskbar();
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

        foreach (var (mode, name, hint) in Options)
        {
            var button = new RadioButton
            {
                Style = (Style)FindResource("Choice"), Tag = mode, ToolTip = hint,
                Content = MaterialSample(mode, name)
            };
            AutomationProperties.SetName(button, name);
            button.Checked += (_, _) =>
            {
                if (App.State.Taskbar == mode) return;
                taskbar.Select(mode);
                // Windows may decline auto-hide and keep the previous mode.
                ReflectTaskbar();
            };
            Materials.Children.Add(button);
        }
        ReflectTaskbar();
        taskbar.SelectionChanged += ReflectTaskbar;
        Closed += (_, _) =>
        {
            _notice.Stop();
            taskbar.SelectionChanged -= ReflectTaskbar;
        };
    }

    public void ShowNotice(string message)
    {
        StatusIcon.Visibility = Visibility.Collapsed;
        Status.Text = message;
        _notice.Stop();
        _notice.Start();
    }

    private void ReflectTaskbar()
    {
        foreach (RadioButton button in Materials.Children)
            button.IsChecked = (TaskbarMaterial)button.Tag == App.State.Taskbar;
        bool material = App.State.Taskbar is not (TaskbarMaterial.System or TaskbarMaterial.Hidden);
        TaskbarHint.Text = material && SystemParameters.HighContrast ? "高对比度模式下暂停材质"
            : material && TaskbarStyler.ModernTaskbar && !App.State.LiveGlass ? "开启实时折射以启用兼容显示"
            : Options.First(o => o.Mode == App.State.Taskbar).Hint;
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

    private StackPanel MaterialSample(TaskbarMaterial mode, string title)
    {
        var sample = new Grid
        {
            Width = 54, Height = 37, Clip = new RectangleGeometry(new Rect(0, 0, 54, 37), 6, 6)
        };
        var silk = (ImageSource)FindResource("Silk");
        sample.Children.Add(new Image { Source = silk, Stretch = Stretch.Fill });
        if (mode != TaskbarMaterial.Hidden)
        {
            var bar = new Border
            {
                Height = 14, VerticalAlignment = VerticalAlignment.Bottom,
                Background = mode switch
                {
                    TaskbarMaterial.System => Design.Brush("#FF36373A"),
                    TaskbarMaterial.Acrylic => Design.Brush("#CF849C9B"),
                    TaskbarMaterial.Frosted => Design.Brush("#55EBFFFC"),
                    TaskbarMaterial.LiquidGlass => Design.Brush("#2FFFFFFF"),
                    _ => Brushes.Transparent
                }
            };
            if (mode == TaskbarMaterial.LiquidGlass)
            {
                bar.CornerRadius = new(6);
                bar.BorderThickness = new(1);
                bar.BorderBrush = Design.Brush("#B2FFFFFF");
                bar.Margin = new(2, 0, 2, 2);
            }
            if (mode is TaskbarMaterial.Frosted or TaskbarMaterial.Acrylic)
                sample.Children.Add(new Image
                {
                    Source = silk, Stretch = Stretch.Fill, Effect = new BlurEffect { Radius = 7 },
                    Clip = new RectangleGeometry(new Rect(0, 23, 54, 14))
                });
            var icons = new StackPanel { Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < 4; i++)
                icons.Children.Add(new Border { Background = Brushes.White, Width = 4, Height = 4,
                    Margin = new(1.5, 0, 1.5, 0), CornerRadius = new(1) });
            bar.Child = icons;
            sample.Children.Add(bar);
        }
        else sample.Children.Add(new Border { Height = 2, Width = 21, Background = Brushes.White,
            CornerRadius = new(1), VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 2) });
        return new StackPanel { Children = { sample, new TextBlock
            { Text = title, TextAlignment = TextAlignment.Center, Margin = new(0, 7, 0, 0), FontSize = 12 } } };
    }

    public void ShowTrack(Track track) => Record.ShowTrack(track with { Playing = false });
    private void MinimizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
