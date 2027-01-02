namespace Lyra;

// Use pixel offsets for both the shelf and the virtualized app grid.
internal sealed class FolderScroll : ScrollViewer
{
    private readonly double _row;
    private double _target;
    private bool _scrolling;
    private int _generation;
    private static readonly DependencyProperty OffsetProperty =
        DependencyProperty.Register("AnimatedOffset", typeof(double), typeof(FolderScroll),
            new PropertyMetadata(0d, (owner, e) =>
            {
                var view = (FolderScroll)owner;
                if (view._scrolling) view.ScrollToVerticalOffset((double)e.NewValue);
            }));

    public FolderScroll(FrameworkElement tiles, double rowHeight)
    {
        _row = rowHeight;
        Content = tiles;
        MaxHeight = rowHeight * 3;
        VerticalAlignment = VerticalAlignment.Center;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        PanningMode = PanningMode.VerticalOnly;
        Focusable = false;
        Template = (ControlTemplate)Application.Current.FindResource("FolderViewport");
        PreviewMouseDown += (_, _) => Stop();
        PreviewTouchDown += (_, _) => Stop();
        Unloaded += (_, _) => Stop();
    }

    public void Stop()
    {
        if (!_scrolling) return;
        _scrolling = false;
        _generation++;
        BeginAnimation(OffsetProperty, null);
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if (e.Handled || ScrollableHeight <= 0) return;
        e.Handled = true;
        double from = VerticalOffset;
        _target = Math.Clamp((_scrolling ? _target : from) - e.Delta / 120d * _row, 0, ScrollableHeight);
        Stop();
        if (!Motion.Enabled || Math.Abs(_target - from) < .5)
        {
            ScrollToVerticalOffset(_target);
            return;
        }
        // Set an explicit start without assigning the destination to the
        // base property first. That would enqueue an immediate jump.
        var glide = new DoubleAnimation(from, _target, TimeSpan.FromMilliseconds(205))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        int generation = _generation;
        glide.Completed += (_, _) =>
        {
            if (!_scrolling || generation != _generation) return;
            ScrollToVerticalOffset(_target);
            Stop();
        };
        _scrolling = true;
        BeginAnimation(OffsetProperty, glide);
    }
}
