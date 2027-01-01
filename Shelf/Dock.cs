namespace Lyra;

// The dock only holds launch targets. It never reads or writes any app group.
internal sealed class Dock : Grid
{
    public const int PanelHeight = 88;
    private const int Step = 70, Gutter = 16, MaxVisible = 8;
    private static List<string> Items => App.State.DockItems;
    public static int PanelWidth => Math.Clamp(Items.Count, 2, MaxVisible) * Step + 2 * Gutter;
    private readonly StackPanel _icons = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock _hint = Design.Label("拖入应用", 13);
    private readonly ScrollViewer _scroll;

    public Dock()
    {
        Height = PanelHeight;
        Background = Brushes.Transparent;
        _scroll = new ScrollViewer
        {
            Content = _icons,
            Margin = new(Gutter, 0, Gutter, 0),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            PanningMode = PanningMode.HorizontalOnly,
            Focusable = false
        };
        PreviewMouseWheel += (_, e) =>
        {
            if (_scroll.ScrollableWidth <= 0) return;
            _scroll.ScrollToHorizontalOffset(_scroll.HorizontalOffset - Math.Sign(e.Delta) * Step);
            e.Handled = true;
        };
        GlassInk.Attach(_hint);
        Children.Add(_scroll);
        Children.Add(_hint);
        AllowDrop = true;
        DragOver += (_, e) =>
        {
            e.Handled = true;
            e.Effects = Launcher.Dropped(e.Data).Length == 0 ? DragDropEffects.None : DragDropEffects.Copy;
        };
        Drop += (_, e) =>
        {
            e.Handled = true;
            var files = Launcher.Dropped(e.Data);
            var added = files.Except(Items, StringComparer.OrdinalIgnoreCase).ToArray();
            e.Effects = files.Length == 0 ? DragDropEffects.None : DragDropEffects.Copy;
            if (added.Length == 0) return;
            Items.AddRange(added);
            for (int i = 0; i < added.Length; i++)
                AddTile(added[i], 45 * Math.Max(0, i - Math.Max(0, added.Length - MaxVisible)));
            UpdateStrip();
            _scroll.ScrollToRightEnd();
        };
        foreach (var item in Items)
            AddTile(item, _icons.Children.Count < MaxVisible ? 190 + _icons.Children.Count * 48 : -1);
        _hint.Visibility = Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddTile(string item, int delay)
    {
        var tile = new Tile(Launcher.Icon(item, 54), Launcher.Name(item), Step, PanelHeight,
            () => Launcher.Open(item), showLabel: false);
        var remove = new MenuItem { Header = "从 Dock 移除" };
        remove.Click += (_, _) =>
        {
            _icons.Children.Remove(tile);
            Items.Remove(item);
            UpdateStrip();
        };
        tile.ContextMenu = new ContextMenu { Items = { remove } };
        _icons.Children.Add(tile);
        if (delay >= 0) tile.Arrive(delay);
    }

    private void UpdateStrip()
    {
        _hint.Visibility = Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var host = (GlassWindow)Window.GetWindow(this);
        // FitWidth persists the new placement and list together if the panel grew.
        if (!host.FitWidth(PanelWidth)) App.State.Save();
    }
}
