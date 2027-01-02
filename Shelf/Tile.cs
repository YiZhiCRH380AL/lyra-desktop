namespace Lyra;

internal sealed class Tile : Border
{
    private readonly ScaleTransform _scale = new();
    private readonly RotateTransform _angle = new();
    private readonly TranslateTransform _lift = new();
    private readonly LiquidSurface? _folder;
    private readonly Border _highlight;
    private readonly bool _dock;
    private bool _receiving;
    private bool _held;
    private readonly Action _select;

    public Tile(FrameworkElement icon, string text, double width, double height,
        Action select, bool showLabel = true)
    {
        _folder = icon as LiquidSurface;
        _select = select;
        _dock = !showLabel;
        Width = width;
        Height = height;
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;
        Focusable = true;
        icon.RenderTransformOrigin = new(.5, .64);
        icon.RenderTransform = new TransformGroup { Children = { _scale, _angle, _lift } };
        ToolTip = text;
        ToolTipService.SetInitialShowDelay(this, showLabel ? 900 : 360);
        if (!showLabel) ToolTipService.SetPlacement(this, System.Windows.Controls.Primitives.PlacementMode.Top);
        System.Windows.Automation.AutomationProperties.SetName(this, text);
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(icon);
        if (showLabel)
        {
            var caption = Design.Label(text, 12.5);
            GlassInk.Attach(caption);
            caption.Margin = new(4, 6, 4, 0);
            panel.Children.Add(caption);
        }
        _highlight = new Border
        {
            Background = Design.Gradient(1.34, ("#66FFFFFF", 0), ("#26E2F7FF", 1)),
            BorderBrush = Design.Brush("#70FFFFFF"), BorderThickness = new(.85), CornerRadius = new(21),
            Margin = new(3, _dock ? 8 : 0, 3, _dock ? 8 : 0), Opacity = 0, IsHitTestVisible = false
        };
        Child = new Grid { Children = { _highlight, panel } };
        MouseEnter += (_, _) => Hover(true);
        MouseLeave += (_, _) => Hover(false);
        MouseMove += (_, e) =>
        {
            if (_folder != null && IsMouseOver) _folder.Follow(e.GetPosition(_folder));
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (_dock) return; // Dock owns click, drag and blank-glass hit testing.
            e.Handled = true;
            CaptureMouse();
            _folder?.Press(true);
            if (_folder != null) _folder.Ripple(e.GetPosition(_folder));
            Pose(.86, .78, 4, 0, 150);
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (!IsMouseCaptured) return;
            e.Handled = true;
            ReleaseMouseCapture();
            if (!IsMouseOver) return;
            Activate();
        };
        LostMouseCapture += (_, _) =>
        {
            _folder?.Press(false);
            Hover(IsMouseOver);
        };
        KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Space) { e.Handled = true; Activate(); }
        };
    }

    public void Activate() => _select();

    public void SetHeld(bool held, bool lifting = false)
    {
        if (held) Hover(false);
        _held = held || lifting;
        if (lifting) Pose(1.15, 1.15, -4, -3, 240);
        else if (held) Pose(.86, .78, 4, 0, 150);
        else Hover(IsMouseOver);
    }

    private void Hover(bool active)
    {
        if (_held) return;
        if (_dock && Parent is StackPanel strip && strip.Children.Contains(this))
        {
            int index = strip.Children.IndexOf(this);
            Nudge(index - 1, -1);
            Nudge(index + 1, 1);
            void Nudge(int i, int direction)
            {
                if (i < 0 || i >= strip.Children.Count || strip.Children[i] is not Tile neighbor) return;
                Motion.Move(neighbor._lift, TranslateTransform.XProperty, active ? 3 * direction : 0, 340);
                if (!neighbor.IsMouseOver && !neighbor.IsMouseCaptured)
                {
                    double zoom = active ? 1.065 : 1;
                    neighbor.Pose(zoom, zoom, active ? -1.7 : 0, 0, 380);
                }
            }
        }
        _folder?.Highlight(active);
        Motion.Fade(_highlight, active && _folder == null ? .76 : 0, active ? 150 : 230);
        if (IsMouseCaptured && active) Pose(.86, .78, 4, 0, 150);
        else if (active && _dock) Pose(1.235, 1.235, -4.5, 0, 420);
        else if (active && _folder != null) Pose(1.115, 1.115, -2, -3.8, 370);
        else if (active) Pose(1.17, 1.17, -3.5, 0, 390);
        else Pose(1, 1, 0, 0, 460);
    }

    private void Pose(double x, double y, double lift, double tilt, int ms)
    {
        Motion.Move(_scale, ScaleTransform.ScaleXProperty, x, ms);
        Motion.Move(_scale, ScaleTransform.ScaleYProperty, y, ms + 30);
        Motion.Move(_angle, RotateTransform.AngleProperty, tilt, ms + 30);
        Motion.Move(_lift, TranslateTransform.YProperty, lift, ms);
    }

    public void Arrive(int delay)
    {
        Motion.Rise(this, 17, delay);
        Motion.Move(_scale, ScaleTransform.ScaleXProperty, 1, 490, .48, delay);
        Motion.Move(_scale, ScaleTransform.ScaleYProperty, 1, 560, .4, delay);
        Motion.Move(_angle, RotateTransform.AngleProperty, 0, 520, -7, delay);
    }

    private void Receive(bool receiving)
    {
        if (_receiving == receiving) return;
        _receiving = receiving;
        _folder?.Press(receiving);
        _folder?.Highlight(receiving);
        Motion.Fade(_highlight, receiving ? 1 : 0, 165);
        if (receiving) Pose(1.12, 1.12, -2, 2.8, 350);
        else Pose(1, 1, 0, 0, 480);
    }

    public void AcceptApps(Action<string[]> drop)
    {
        AllowDrop = true;
        DragOver += (_, e) =>
        {
            e.Handled = true;
            e.Effects = Launcher.Dropped(e.Data).Length > 0 ? DragDropEffects.Copy : DragDropEffects.None;
            Receive(e.Effects != DragDropEffects.None);
            if (_folder != null) _folder.Follow(e.GetPosition(_folder));
        };
        DragLeave += (_, _) => Receive(false);
        Drop += (_, e) =>
        {
            e.Handled = true;
            Receive(false);
            string[] files = Launcher.Dropped(e.Data);
            e.Effects = files.Length == 0 ? DragDropEffects.None : DragDropEffects.Copy;
            if (files.Length > 0) drop(files);
        };
    }

    public static FrameworkElement FolderIcon(AppGroup group)
    {
        int columns = group.Items.Count <= 4 ? 2 : 3;
        const int side = 60, inner = 48;
        double cell = (double)inner / columns;
        var panel = new WrapPanel
        {
            Width = inner, Height = inner, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, ItemWidth = cell, ItemHeight = cell
        };
        foreach (var item in group.Items.Take(columns * columns))
            panel.Children.Add(Launcher.Icon(item, cell - 2.4));
        return new LiquidSurface(side, side, 20, panel, small: true);
    }
}
