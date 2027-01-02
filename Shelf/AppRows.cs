namespace Lyra;

// Capture on the stable viewport. Rows and the initial tile can be recycled
// while the pointer stays down and the folder scrolls to a distant slot.
internal sealed class AppRows : Grid
{
    public const int Cell = 92;
    private const int Columns = 3, HoldMs = 350;
    private readonly Canvas _canvas = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly FolderScroll _scroll;
    private readonly AppGroup _group;
    private readonly Func<string, Tile> _create;
    private readonly Action _reordered;
    private readonly DispatcherTimer _hold = new() { Interval = TimeSpan.FromMilliseconds(HoldMs) };
    private readonly DispatcherTimer _edge = new() { Interval = TimeSpan.FromMilliseconds(20) };
    private Tile? _pressed;
    private FrameworkElement? _ghost;
    private Point _down, _grab;
    private int _from, _to;
    private long _started;
    private int RowCount => Math.Max(1, (_group.Items.Count + Columns - 1) / Columns);
    public int VisibleHeight { get; }
    private bool Sorting => _ghost != null;

    public AppRows(AppGroup group, Func<string, Tile> create, Action reordered)
    {
        _group = group;
        _create = create;
        _reordered = reordered;
        VisibleHeight = Math.Min(3, RowCount) * Cell;
        _scroll = new FolderScroll(_canvas, Cell);
        Children.Add(_scroll);
        _scroll.ScrollChanged += (_, e) =>
        {
            if (e.OriginalSource != _scroll) return;
            if (Sorting) Preview(Mouse.GetPosition(this));
            else if (_pressed != null && e.VerticalChange != 0) Cancel();
            UpdateRows();
        };
        _hold.Tick += (_, _) => Lift();
        _edge.Tick += (_, _) => ScrollAtEdge();
        PreviewMouseLeftButtonDown += Press;
        PreviewMouseMove += Move;
        PreviewMouseLeftButtonUp += Release;
        PreviewMouseRightButtonDown += (_, e) =>
        {
            if (_pressed == null) return;
            e.Handled = true;
            Cancel();
        };
        PreviewMouseWheel += (_, e) =>
        {
            if (Sorting) e.Handled = true;
            else if (_pressed != null) Cancel();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (_pressed == null) return;
            e.Handled = true;
            if (e.Key == Key.Escape) Cancel();
        };
        LostMouseCapture += (_, _) => { if (!IsMouseCaptured) Cancel(); };
        Unloaded += (_, _) => Cancel();
        Reload();
    }

    public void Reload()
    {
        Cancel();
        _scroll.Stop();
        _canvas.Children.Clear();
        _canvas.Width = Math.Clamp(_group.Items.Count, 1, Columns) * Cell;
        _canvas.Height = RowCount * Cell;
        UpdateRows();
    }

    private void UpdateRows()
    {
        double offset = Math.Clamp(_scroll.VerticalOffset, 0, Math.Max(0, _canvas.Height - VisibleHeight));
        // A neighboring row may have shifted into the viewport during a move.
        int extra = Sorting ? 1 : 0;
        int first = Math.Max(0, (int)(offset / Cell) - extra);
        int end = Math.Min(RowCount, (int)Math.Ceiling((offset + VisibleHeight) / Cell) + extra);
        var rows = _canvas.Children;
        for (int i = rows.Count - 1; i >= 0; i--)
        {
            double top = Canvas.GetTop(rows[i]);
            if (top < first * Cell || top >= end * Cell) rows.RemoveAt(i);
        }
        for (int index = first; index < end; index++)
        {
            int slot = index - first;
            if (slot < rows.Count && Canvas.GetTop(rows[slot]) == index * Cell) continue;
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            Canvas.SetTop(row, index * Cell);
            int limit = Math.Min(_group.Items.Count, (index + 1) * Columns);
            for (int i = index * Columns; i < limit; i++)
            {
                var tile = _create(_group.Items[i]);
                tile.Tag = i;
                tile.RenderTransform = new TranslateTransform();
                row.Children.Add(tile);
                if (Sorting) Shift(tile, false);
            }
            rows.Insert(slot, row);
        }
    }

    public void Reveal()
    {
        for (int i = 0; i < _canvas.Children.Count; i++)
            Motion.Rise((FrameworkElement)_canvas.Children[i], 14, 55 + i * 38);
    }

    private void Press(object sender, MouseButtonEventArgs e)
    {
        DependencyObject? node = e.OriginalSource as Visual;
        while (node is Visual && node != this && node is not Tile)
            node = VisualTreeHelper.GetParent(node);
        if (node is not Tile { Tag: int index } tile || !CaptureMouse()) return;
        e.Handled = true;
        _scroll.Stop();
        _pressed = tile;
        _from = _to = index;
        _started = Environment.TickCount64;
        _down = e.GetPosition(this);
        _grab = e.GetPosition(tile);
        Focusable = true;
        Focus();
        tile.SetHeld(true);
        _hold.Start();
    }

    private void Lift()
    {
        _hold.Stop();
        if (_pressed == null || Sorting) return;
        if (!IsMouseCaptured || Mouse.LeftButton != MouseButtonState.Pressed) { Cancel(); return; }
        _ghost = Launcher.Icon(_group.Items[_from], 60);
        _ghost.HorizontalAlignment = HorizontalAlignment.Left;
        _ghost.VerticalAlignment = VerticalAlignment.Top;
        _ghost.IsHitTestVisible = false;
        _ghost.RenderTransform = new TranslateTransform();
        Children.Add(_ghost);
        Cursor = Cursors.SizeAll;
        _pressed.Opacity = 0;
        UpdateRows();
        Preview(Mouse.GetPosition(this));
    }

    private void Move(object sender, MouseEventArgs e)
    {
        if (_pressed == null) return;
        e.Handled = true;
        if (e.LeftButton != MouseButtonState.Pressed) { Cancel(); return; }
        var point = e.GetPosition(this);
        if (!Sorting && Environment.TickCount64 - _started >= HoldMs) Lift();
        if (Sorting) Preview(point);
        else if ((point - _down).Length > 9) Cancel();
    }

    private bool Inside(Point p) => new Rect(RenderSize).Contains(p);

    private void Preview(Point point)
    {
        if (_ghost == null) return;
        var shift = (TranslateTransform)_ghost.RenderTransform;
        shift.X = point.X - _grab.X + (Cell - _ghost.Width) / 2;
        shift.Y = point.Y - _grab.Y + 4;
        if (!Inside(point)) { _edge.Stop(); return; }
        if (_scroll.ScrollableHeight > 0 && (point - _down).Length > 9 &&
            (point.Y < 24 || point.Y > ActualHeight - 24)) _edge.Start();
        else _edge.Stop();
        var local = TranslatePoint(point, _canvas);
        int column = Math.Clamp((int)(local.X / Cell), 0, Columns - 1);
        int row = Math.Clamp((int)(local.Y / Cell), 0, RowCount - 1);
        int next = Math.Min(_group.Items.Count - 1, row * Columns + column);
        if (next == _to) return;
        _to = next;
        foreach (StackPanel line in _canvas.Children)
        foreach (Tile tile in line.Children) Shift(tile, true);
    }

    private void Shift(Tile tile, bool animate)
    {
        int index = (int)tile.Tag;
        tile.Opacity = Sorting && index == _from ? 0 : 1;
        int slot = index > _from && index <= _to ? index - 1 :
            index < _from && index >= _to ? index + 1 : index;
        var move = (TranslateTransform)tile.RenderTransform;
        int ms = animate ? 190 : 0;
        double x = (slot % Columns - index % Columns) * Cell;
        double y = (slot / Columns - index / Columns) * Cell;
        if ((double)move.GetAnimationBaseValue(TranslateTransform.XProperty) != x)
            Motion.Move(move, TranslateTransform.XProperty, x, ms, spring: false);
        if ((double)move.GetAnimationBaseValue(TranslateTransform.YProperty) != y)
            Motion.Move(move, TranslateTransform.YProperty, y, ms, spring: false);
    }

    private void ScrollAtEdge()
    {
        if (!Sorting || Mouse.LeftButton != MouseButtonState.Pressed) { Cancel(); return; }
        var p = Mouse.GetPosition(this);
        if (!Inside(p)) { _edge.Stop(); return; }
        double change = p.Y < 24 ? -9 : p.Y > ActualHeight - 24 ? 9 : 0;
        double next = Math.Clamp(_scroll.VerticalOffset + change, 0, _scroll.ScrollableHeight);
        if (next == _scroll.VerticalOffset) _edge.Stop();
        else _scroll.ScrollToVerticalOffset(next);
    }

    private void Release(object sender, MouseButtonEventArgs e)
    {
        if (_pressed is not { } tile) return;
        e.Handled = true;
        var point = e.GetPosition(this);
        bool launch = !Sorting && Inside(point) && Environment.TickCount64 - _started < HoldMs &&
                      (point - _down).Length <= 9;
        if (Sorting && Inside(point)) Preview(point);
        bool commit = Sorting && Inside(point) && _from != _to;
        int from = _from, to = _to;
        EndGesture(restore: !commit);
        if (launch) tile.Activate();
        else if (commit)
        {
            string item = _group.Items[from];
            _group.Items.RemoveAt(from);
            _group.Items.Insert(to, item);
            Reload();
            _reordered();
        }
    }

    public void Cancel() => EndGesture(restore: true);

    private void EndGesture(bool restore)
    {
        _hold.Stop();
        _edge.Stop();
        if (_pressed is not { } tile) return;
        _pressed = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        tile.SetHeld(false);
        if (_ghost == null) return;
        Children.Remove(_ghost);
        _ghost = null;
        Cursor = null;
        _to = _from;
        if (!restore) return;
        UpdateRows();
        foreach (StackPanel line in _canvas.Children)
        foreach (Tile child in line.Children) Shift(child, true);
    }
}
