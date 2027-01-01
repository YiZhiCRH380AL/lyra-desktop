namespace Lyra;

internal sealed class Dock : Grid
{
    public const int PanelHeight = 88;
    private const int Step = 70, Gutter = 16, DividerWidth = 24;
    // Reserved alongside lyra:edge and lyra:explorer. Always edit by index
    // because there may be more than one divider in the saved list.
    private const string Divider = "lyra:divider";
    private static List<string> Items => App.State.DockItems;
    private readonly StackPanel _icons = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock _hint = Design.Label("拖入应用", 13);
    private readonly ScrollViewer _scroll;
    private readonly DispatcherTimer _edgeScroll = new() { Interval = TimeSpan.FromMilliseconds(20) };
    private FrameworkElement? _pressed;
    private Point _down;
    private double _grabOffset;
    private bool _sorting;
    private int _from, _to;

    public static int WidthFor(int workPixels, double dpi, double scale)
    {
        int available = (int)Math.Floor((workPixels / dpi - 56) / Math.Clamp(scale, .65, 1.5));
        int width = 2 * Gutter;
        foreach (string item in Items)
        {
            width += item == Divider ? DividerWidth : Step;
            if (width >= available) break;
        }
        return Math.Max(2 * Step + 2 * Gutter, Math.Min(available, width));
    }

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
            for (int i = 0; i < added.Length; i++)
            {
                Items.Add(added[i]);
                AddVisual(Items.Count - 1, added[i], (added.Length - i - 1) * Step < ActualWidth ? 0 : -1);
            }
            UpdateStrip();
            _scroll.ScrollToRightEnd();
        };

        for (int i = 0; i < Items.Count; i++) AddVisual(i, Items[i], i * 45 + 160);
        _hint.Visibility = Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        PreviewMouseRightButtonUp += OpenMenu;
        PreviewMouseLeftButtonDown += Press;
        PreviewMouseMove += Drag;
        PreviewMouseLeftButtonUp += Release;
        LostMouseCapture += (_, _) => { if (!IsMouseCaptured) Finish(false); };
        PreviewKeyDown += (_, e) =>
        {
            if (_pressed == null || e.Key != Key.Escape) return;
            Finish(false);
            e.Handled = true;
        };
        Unloaded += (_, _) => Finish(false);
        _edgeScroll.Tick += (_, _) =>
        {
            if (!_sorting) return;
            var at = Mouse.GetPosition(this);
            double dx = at.X < Gutter + 18 ? -12 : at.X > ActualWidth - Gutter - 18 ? 12 : 0;
            if (dx != 0) _scroll.ScrollToHorizontalOffset(_scroll.HorizontalOffset + dx);
            PreviewOrder(at);
        };
    }

    private void AddVisual(int index, string item, int delay)
    {
        FrameworkElement element;
        if (item == Divider)
        {
            var line = new Border
            {
                Width = 2, Height = 50, CornerRadius = new(1),
                Background = Design.Gradient(0, ("#65000000", 0), ("#D8FFFFFF", 1)),
                Effect = Design.Shadow(2, 0, .25)
            };
            element = new Border
            {
                Width = DividerWidth, Height = PanelHeight, Background = Brushes.Transparent,
                Child = line, Cursor = Cursors.SizeWE, ToolTip = "拖动调整位置，右键移除分隔符"
            };
            if (delay == 0) Motion.Rise(element, 10);
        }
        else
        {
            var tile = new Tile(Launcher.Icon(item, 54), Launcher.Name(item), Step, PanelHeight,
                () => Launcher.Open(item), showLabel: false);
            if (delay >= 0 && delay < 850) tile.Arrive(delay);
            element = tile;
        }
        if (element.RenderTransform is not TranslateTransform) element.RenderTransform = new TranslateTransform();
        _icons.Children.Insert(index, element);
    }

    private void UpdateStrip()
    {
        _hint.Visibility = Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (!((GlassWindow)Window.GetWindow(this)).FitDock()) App.State.Save();
    }

    private FrameworkElement? ItemAt(MouseEventArgs e)
    {
        DependencyObject? node = e.OriginalSource as Visual;
        while (node is Visual && node != this)
        {
            var parent = VisualTreeHelper.GetParent(node);
            if (parent == _icons && node is FrameworkElement child)
            {
                var p = e.GetPosition(child);
                // Gaps around the icons also count as empty glass.
                if (child is Tile && (Math.Abs(p.X - Step / 2) > 29 || Math.Abs(p.Y - PanelHeight / 2) > 33))
                    return null;
                return child;
            }
            node = parent;
        }
        return null;
    }

    // Child layout offsets exclude the animated preview transforms.
    private int Slot(double x)
    {
        int lo = 0, hi = _icons.Children.Count;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            var child = (FrameworkElement)_icons.Children[mid];
            if (x < VisualTreeHelper.GetOffset(child).X + child.Width / 2) hi = mid;
            else lo = mid + 1;
        }
        return lo;
    }

    private void OpenMenu(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_pressed != null) { Finish(false); return; }
        var child = ItemAt(e);
        var menu = new ContextMenu { PlacementTarget = this, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        if (child != null)
        {
            var remove = new MenuItem { Header = child is Tile ? "从 Dock 移除" : "移除分隔符" };
            remove.Click += (_, _) =>
            {
                int index = _icons.Children.IndexOf(child);
                if (index < 0) return;
                _icons.Children.RemoveAt(index);
                Items.RemoveAt(index);
                UpdateStrip();
            };
            menu.Items.Add(remove);
        }
        else
        {
            int slot = Slot(e.GetPosition(_icons).X);
            var insert = new MenuItem { Header = "添加分隔符" };
            insert.Click += (_, _) =>
            {
                int index = Math.Min(slot, Items.Count);
                Items.Insert(index, Divider);
                AddVisual(index, Divider, 0);
                UpdateStrip();
                ((FrameworkElement)_icons.Children[index]).BringIntoView();
            };
            menu.Items.Add(insert);
        }
        menu.IsOpen = true;
    }

    private void Press(object sender, MouseButtonEventArgs e)
    {
        if (ItemAt(e) is not { } child || !CaptureMouse()) return;
        e.Handled = true;
        _pressed = child;
        _down = e.GetPosition(this);
        _grabOffset = e.GetPosition(child).X;
        _from = _to = _icons.Children.IndexOf(child);
        Focusable = true;
        Focus();
        if (child is Tile tile) tile.DockPress(true);
    }

    private void Drag(object sender, MouseEventArgs e)
    {
        if (_pressed == null) return;
        if (e.LeftButton != MouseButtonState.Pressed) { Finish(false); return; }
        var at = e.GetPosition(this);
        if (!_sorting)
        {
            var movement = at - _down;
            if (Math.Abs(movement.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(movement.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _sorting = true;
            Cursor = Cursors.SizeWE;
            SetZIndex(_pressed, 1);
            ((TranslateTransform)_pressed.RenderTransform).BeginAnimation(TranslateTransform.XProperty, null);
            if (_pressed is Tile tile) tile.DockPress(false, lifting: true);
            if (_scroll.ScrollableWidth > 0) _edgeScroll.Start();
        }
        PreviewOrder(at);
        e.Handled = true;
    }

    private void PreviewOrder(Point at)
    {
        if (_pressed == null) return;
        var move = (TranslateTransform)_pressed.RenderTransform;
        double x = Math.Clamp(at.X, Gutter, Math.Max(Gutter, ActualWidth - Gutter));
        double local = TranslatePoint(new Point(x, at.Y), _icons).X;
        move.X = local - VisualTreeHelper.GetOffset(_pressed).X - _grabOffset;
        int slot = Slot(local);
        int next = slot > _from ? slot - 1 : slot;
        if (_to == next) return;
        int first = Math.Min(_to, next), last = Math.Max(_to, next);
        _to = next;
        for (int i = first; i <= last; i++)
        {
            if (i == _from) continue;
            double offset = i >= next && i < _from ? _pressed.Width :
                i <= next && i > _from ? -_pressed.Width : 0;
            Motion.Move((TranslateTransform)_icons.Children[i].RenderTransform,
                TranslateTransform.XProperty, offset, 240);
        }
    }

    private void Release(object sender, MouseButtonEventArgs e)
    {
        if (_pressed == null) return;
        e.Handled = true;
        var at = e.GetPosition(this);
        bool inside = new Rect(RenderSize).Contains(at);
        bool launch = !_sorting && inside && _pressed is Tile &&
            Math.Abs(at.X - _down.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(at.Y - _down.Y) < SystemParameters.MinimumVerticalDragDistance;
        if (_sorting && inside) PreviewOrder(at);
        var path = Items[_from];
        Finish(inside);
        if (launch) Launcher.Open(path);
    }

    private void Finish(bool commit)
    {
        if (_pressed is not { } child) return;
        _pressed = null;
        _edgeScroll.Stop();
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (!_sorting)
        {
            if (child is Tile clicked) clicked.DockPress(false);
            return;
        }
        _sorting = false;
        Cursor = null;
        SetZIndex(child, 0);
        int destination = commit ? _to : _from;
        double travel = 0;
        for (int i = Math.Min(_from, _to); i <= Math.Max(_from, _to); i++)
        {
            if (i == _from) continue;
            var neighbor = (FrameworkElement)_icons.Children[i];
            var shift = (TranslateTransform)neighbor.RenderTransform;
            int direction = Math.Sign(destination - _from);
            travel += direction * neighbor.Width;
            Motion.Move(shift, TranslateTransform.XProperty, 0, 260, shift.X + direction * child.Width);
        }
        var move = (TranslateTransform)child.RenderTransform;
        Motion.Move(move, TranslateTransform.XProperty, 0, 300, move.X - travel);
        if (destination != _from)
        {
            var path = Items[_from];
            Items.RemoveAt(_from);
            Items.Insert(destination, path);
            _icons.Children.RemoveAt(_from);
            _icons.Children.Insert(destination, child);
            App.State.Save();
        }
        if (child is Tile moved) moved.DockPress(false);
    }
}
