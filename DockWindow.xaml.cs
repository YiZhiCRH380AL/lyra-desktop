using System.ComponentModel;
using System.Windows.Controls.Primitives;
namespace Lyra;

internal partial class DockWindow : Window
{
    private readonly DockModel _model;
    private readonly GlassBackdrop _backdrop = new();
    private readonly RadialGradientBrush _shine = new(Color.FromArgb(102, 224, 255, 249),
        Color.FromArgb(0, 231, 255, 246)) { RadiusX = .36, RadiusY = 1.15 };
    private readonly List<DockIcon> _icons = [];
    private Popup? _folder;
    private int _page;
    private int _pages;
    private int _capacity;
    private int _size;
    private bool _refreshQueued;
    private bool _animating;
    private double _pointer = double.NaN;
    private TimeSpan _lastFrame;

    internal DockWindow(DockModel model)
    {
        _model = model;
        InitializeComponent();
        Light.Background = _shine;
        _model.Changed += Sync;
        SystemParameters.StaticPropertyChanged += SystemChanged;
        DpiChanged += (_, _) => QueueRefresh();
        Loaded += (_, _) => PositionGlass();
        LocationChanged += (_, _) => PositionGlass();
        Closed += (_, _) => {
            _model.Changed -= Sync;
            SystemParameters.StaticPropertyChanged -= SystemChanged;
            StopMotion();
            CloseFolder();
            _backdrop.Dispose();
        };
    }

    private void SystemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SystemParameters.WorkArea) or nameof(SystemParameters.ClientAreaAnimation)
            or nameof(SystemParameters.HighContrast)) QueueRefresh();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Alt+F4 on the floating window should leave it available from the tray.
        if (!App.Host.Exiting)
        {
            e.Cancel = true;
            Dispatcher.InvokeAsync(() => _model.SetVisible(false));
        }
        base.OnClosing(e);
    }

    private void QueueRefresh()
    {
        if (_refreshQueued) return;
        _refreshQueued = true;
        Dispatcher.InvokeAsync(() => {
            _refreshQueued = false;
            if (IsVisible) Sync(Change.Layout);
        }, DispatcherPriority.Loaded);
    }

    internal void Sync(Change change)
    {
        var state = _model.State;
        CloseFolder();
        StopMotion();
        if (!state.Enabled)
        {
            _backdrop.Dispose();
            if (IsVisible) Hide();
            return;
        }

        var area = SystemParameters.WorkArea;
        if (change != Change.Appearance || _size != state.Size)
        {
            _size = state.Size;
            BuildRow(area.Width);
        }

        bool liquid = state.Surface == Material.Liquid;
        Glass.Visibility = liquid ? Visibility.Visible : Visibility.Collapsed;
        Shell.Background = state.Surface switch {
            Material.Clear => Brushes.Transparent,
            Material.Graphite => Ui.Brush("#FF151A19"),
            Material.Liquid => Ui.Brush("#57213A32"),
            _ => Ui.Brush("#940F1F1B")
        };
        Shell.BorderBrush = state.Surface switch {
            Material.Clear => Brushes.Transparent,
            Material.Liquid => Ui.Brush("#91E8FFF7"),
            _ => Ui.Brush("#46D4E9E1")
        };
        Shell.Height = Items.Height = _size + 20;
        Height = Shell.Height + _size * .61 + 12;
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Bottom - Height - state.Gap;
        if (!IsVisible) Show();
        Dispatcher.InvokeAsync(PositionGlass, DispatcherPriority.Loaded);
    }

    private void PositionGlass()
    {
        if (!IsVisible || !_model.State.Enabled || SystemParameters.HighContrast ||
            _model.State.Surface is Material.Graphite or Material.Clear)
        {
            _backdrop.Dispose();
            return;
        }
        _backdrop.Position(this, Shell);
    }

    private void BuildRow(double workWidth)
    {
        var entries = _model.State.Items;
        double step = _size + 14;
        const double arrowWidth = 34;
        double sideRoom = _size * .64;
        double available = workWidth - 42 - 2 * sideRoom - step;
        bool paging = entries.Count * step > available;
        _capacity = Math.Max(1, (int)((available - (paging ? 2 * arrowWidth : 0)) / step));
        _pages = Math.Max(1, (entries.Count + _capacity - 1) / _capacity);
        _page = Math.Clamp(_page, 0, _pages - 1);
        Items.Children.Clear();
        _icons.Clear();

        Button Arrow(int delta)
        {
            var arrow = Ui.Button(Ui.Glyph(delta < 0 ? "\uE76B" : "\uE76C", 14),
                $"{(delta < 0 ? "上一页" : "下一页")}  {_page + 1} / {_pages}", () => Page(delta));
            arrow.Padding = new Thickness(0);
            arrow.Width = arrowWidth;
            arrow.Height = _size;
            return arrow;
        }

        if (paging) Items.Children.Add(Arrow(-1));
        foreach (var entry in entries.Skip(_page * _capacity).Take(_capacity))
        {
            var icon = new DockIcon(entry, _size, step, (paging ? arrowWidth : 0) + (_icons.Count + .5) * step);
            icon.Button.Click += (_, _) => {
                if (entry.IsFolder) Expand(entry, icon.Button);
                else
                {
                    if (_model.Motion) icon.Bounce();
                    DockModel.Launch(entry);
                }
            };
            Ui.AttachEditing(icon.Button, entry, _model, this);
            _icons.Add(icon);
            Items.Children.Add(icon.Button);
        }

        if (paging) Items.Children.Add(Arrow(1));
        var plate = new Border {
            Width = _size * .8, Height = _size * .8, Background = Ui.Brush("#8E26332F"),
            BorderBrush = Ui.Brush("#66D1FFEF"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(_size * .22), Child = Ui.Glyph("\uE710", _size * .39)
        };
        var plus = Ui.Button(plate, "添加应用", () => _model.Pick(this));
        plus.Width = step;
        plus.Height = _size;
        plus.Padding = new Thickness(0);
        var menu = new ContextMenu();
        Ui.MenuItem(menu, "整理应用", () => App.Host.ShowStudio(apps: true));
        Ui.MenuItem(menu, "隐藏 Dock", () => _model.SetVisible(false));
        Ui.MenuItem(menu, "退出 Lyra", App.Host.Quit);
        plus.ContextMenu = menu;
        Items.Children.Add(plus);
        Shell.Width = (_icons.Count + 1) * step + (paging ? 2 * arrowWidth : 0) + 14;
        Width = Shell.Width + 2 * sideRoom;
    }

    private void Page(int direction)
    {
        if (_pages <= 1) return;
        _page = (_page + direction + _pages) % _pages;
        Sync(Change.Layout);
        Ui.Fade(Items, _model.Motion);
    }

    private void Wheel(object sender, MouseWheelEventArgs e)
    {
        if (_pages > 1) Page(e.Delta < 0 ? 1 : -1);
    }

    private void Expand(Entry folder, Button anchor)
    {
        CloseFolder();
        StopMotion();
        var popup = FolderFlyout.Create(folder, anchor, _model);
        _folder = popup;
        popup.Closed += (_, _) => { if (_folder == popup) _folder = null; };
        popup.IsOpen = true;
    }

    private void CloseFolder()
    {
        if (_folder != null) _folder.IsOpen = false;
        _folder = null;
    }

    private void DragFiles(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void DropFiles(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files) _model.Add(files);
        e.Handled = true;
    }

    private void TrackPointer(object sender, MouseEventArgs e)
    {
        if (!_model.Motion || _folder != null) return;
        var pos = e.GetPosition(Items);
        if (_model.State.Surface == Material.Liquid)
            _shine.Center = _shine.GradientOrigin = new Point(pos.X / Math.Max(1, Items.ActualWidth), .03);
        if (_model.State.Zoom == 100) return;
        _pointer = pos.X;
        BeginMotion();
    }

    private void LeaveIcons(object sender, MouseEventArgs e)
    {
        if (double.IsNaN(_pointer)) return;
        _pointer = double.NaN;
        BeginMotion();
    }

    private void BeginMotion()
    {
        if (_animating) return;
        _lastFrame = TimeSpan.Zero;
        _animating = true;
        CompositionTarget.Rendering += Frame;
    }

    // Ease in screen time, then unsubscribe entirely, including under a stationary cursor.
    private void Frame(object? sender, EventArgs args)
    {
        var now = ((RenderingEventArgs)args).RenderingTime;
        double elapsed = _lastFrame == TimeSpan.Zero ? 1d / 90 : (now - _lastFrame).TotalSeconds;
        if (elapsed <= 0) return;
        _lastFrame = now;
        double blend = 1 - Math.Exp(-elapsed * 24);
        bool moving = false;
        double amount = _model.State.Zoom / 100d - 1;
        foreach (var icon in _icons)
        {
            double distance = double.IsNaN(_pointer) ? 10 : (icon.Center - _pointer) / (_size + 14);
            double gain = amount * Math.Exp(-1.55 * distance * distance);
            double shift = Math.Sign(distance) * _size * amount * .42 *
                Math.Min(1, Math.Abs(distance) * 1.7) * Math.Clamp((3 - Math.Abs(distance)) / 2, 0, 1);
            moving |= icon.Move(1 + gain, shift, blend);
        }
        if (!moving) EndMotion();
    }

    private void EndMotion()
    {
        if (_animating) CompositionTarget.Rendering -= Frame;
        _animating = false;
    }

    private void StopMotion()
    {
        EndMotion();
        _pointer = double.NaN;
        foreach (var icon in _icons) icon.Move(1, 0, 1);
        _shine.Center = _shine.GradientOrigin = new Point(.28, .03);
    }
}

internal sealed class DockIcon
{
    private readonly ScaleTransform _scale = new();
    private readonly TranslateTransform _offset = new();
    private readonly TranslateTransform _bounce = new();
    public double Center { get; }
    public Button Button { get; }

    public DockIcon(Entry entry, int size, double step, double center)
    {
        Center = center;
        var visual = ShellIcons.Create(entry, size);
        visual.RenderTransformOrigin = new Point(.5, 1);
        visual.RenderTransform = new TransformGroup { Children = { _scale, _offset, _bounce } };
        Button = Ui.Button(visual, entry.Name);
        Button.Width = step;
        Button.Height = size + 18;
        Button.Padding = new Thickness(0);
        ToolTipService.SetVerticalOffset(Button, -size * .5);
    }

    public bool Move(double scale, double shift, double blend)
    {
        double next = _scale.ScaleX + (scale - _scale.ScaleX) * blend;
        double x = _offset.X + (shift - _offset.X) * blend;
        bool moving = Math.Abs(scale - next) > .0008 || Math.Abs(x - shift) > .05;
        _scale.ScaleX = _scale.ScaleY = moving ? next : scale;
        _offset.X = moving ? x : shift;
        _offset.Y = -(next - 1) * 12;
        return moving;
    }

    public void Bounce()
    {
        _bounce.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(0, -9, TimeSpan.FromMilliseconds(125)) {
                AutoReverse = true, FillBehavior = FillBehavior.Stop,
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
    }
}
