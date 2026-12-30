namespace Lyra;

// A click target without the platform button chrome.
internal sealed class Tile : Border
{
    private readonly ScaleTransform _scale = new();
    private readonly Border _highlight;
    private readonly Action _select;

    public Tile(FrameworkElement icon, string text, double width, double height, Action select)
    {
        _select = select;
        Width = width;
        Height = height;
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;
        Focusable = true;
        RenderTransformOrigin = new(.5, .5);
        RenderTransform = _scale;
        ToolTip = text;
        ToolTipService.SetInitialShowDelay(this, 900);
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(icon);
        var caption = Design.Label(text, 12.5);
        caption.Margin = new(4, 6, 4, 0);
        panel.Children.Add(caption);
        _highlight = new Border
        {
            Background = Design.Brush("#38FFFFFF"), CornerRadius = new(21),
            Margin = new(3, 0, 3, 0), Opacity = 0, IsHitTestVisible = false
        };
        Child = new Grid { Children = { _highlight, panel } };
        MouseEnter += (_, _) => Zoom(IsMouseCaptured ? .94 : 1.045);
        MouseLeave += (_, _) => Zoom(1);
        MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            CaptureMouse();
            Zoom(.93);
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (!IsMouseCaptured) return;
            e.Handled = true;
            ReleaseMouseCapture();
            if (!IsMouseOver) return;
            Zoom(1.045);
            _select();
        };
        LostMouseCapture += (_, _) => Zoom(1);
        KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Space) { e.Handled = true; _select(); }
        };
    }

    private void Zoom(double value)
    {
        Design.Ease(_scale, ScaleTransform.ScaleXProperty, value, 180);
        Design.Ease(_scale, ScaleTransform.ScaleYProperty, value, 180);
    }

    public void AcceptApps(Action<string[]> drop)
    {
        AllowDrop = true;
        DragOver += (_, e) =>
        {
            e.Handled = true;
            e.Effects = Launcher.Dropped(e.Data).Length > 0 ? DragDropEffects.Copy : DragDropEffects.None;
            _highlight.Opacity = e.Effects == DragDropEffects.None ? 0 : 1;
        };
        DragLeave += (_, _) => _highlight.Opacity = 0;
        Drop += (_, e) =>
        {
            e.Handled = true;
            _highlight.Opacity = 0;
            string[] files = Launcher.Dropped(e.Data);
            e.Effects = files.Length == 0 ? DragDropEffects.None : DragDropEffects.Copy;
            if (files.Length > 0) drop(files);
        };
    }

    public static FrameworkElement FolderIcon(AppGroup group)
    {
        var view = new Grid { Width = 71, Height = 71 };
        view.Children.Add(new Border
        {
            CornerRadius = new(19),
            Background = Design.Gradient(1.39, ("#9DDDEBFE", 0), ("#6BBBC6DA", .5), ("#739DA7BC", 1)),
            BorderThickness = new(1),
            BorderBrush = Design.Gradient(1.16, ("#ECFFFFFF", 0), ("#4AFFFFFF", .55), ("#93FFFFFF", 1)),
            Effect = Design.Shadow(8, 3, .32)
        });
        int columns = group.Items.Count <= 4 ? 2 : 3;
        double cell = 57d / columns;
        var panel = new WrapPanel
        {
            Width = 57, Height = 57, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, ItemWidth = cell, ItemHeight = cell
        };
        foreach (var item in group.Items.Take(columns * columns))
            panel.Children.Add(Launcher.Icon(item, cell - 2.4));
        view.Children.Add(panel);
        return view;
    }
}
