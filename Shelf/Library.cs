namespace Lyra;

internal sealed class Library : Grid
{
    public const int PanelWidth = 100, PanelHeight = 300;
    private const int CellWidth = 80, CellHeight = 88;
    private readonly WrapPanel _tiles = new()
    {
        ItemWidth = CellWidth, ItemHeight = CellHeight, HorizontalAlignment = HorizontalAlignment.Center
    };
    private readonly TextBlock _hint = Design.Label("拖入应用", 13);
    private readonly ScrollViewer _scroll;
    private GlassWindow? _flyout;
    private AppGroup? _active;
    private Action? _release;
    private static List<AppGroup> Groups => App.State.Folders;

    public Library()
    {
        Width = PanelWidth;
        Height = PanelHeight;
        Background = Brushes.Transparent;
        _scroll = ListView(_tiles, CellHeight);
        _scroll.ScrollChanged += (_, e) => { if (e.VerticalChange != 0) CloseFolder(); };
        GlassInk.Attach(_hint);
        Children.Add(_scroll);
        Children.Add(_hint);
        AllowDrop = true;
        DragOver += HandleDrag;
        Drop += (_, e) =>
        {
            e.Handled = true;
            var files = Launcher.Dropped(e.Data);
            e.Effects = files.Length == 0 ? DragDropEffects.None : DragDropEffects.Copy;
            if (files.Length == 0) return;
            CloseFolder();
            int index = 1;
            string name = "新建文件夹";
            while (Groups.Any(g => g.Name == name)) name = $"新建文件夹 {++index}";
            var group = new AppGroup { Name = name, Items = [.. files] };
            Groups.Add(group);
            Redraw(save: true, arrival: group);
            _scroll.ScrollToBottom();
        };
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (_active != null && e.OriginalSource is DependencyObject source &&
                !IsInsideTile(source)) CloseFolder();
        };
        Redraw(false);
    }

    private static bool IsInsideTile(DependencyObject? source)
    {
        while (source is Visual)
        {
            if (source is Tile) return true;
            source = VisualTreeHelper.GetParent(source);
        }
        return false;
    }

    private static ScrollViewer ListView(FrameworkElement tiles, double rowHeight)
    {
        var scroll = new ScrollViewer
        {
            Content = tiles, MaxHeight = rowHeight * 3, VerticalAlignment = VerticalAlignment.Center,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            PanningMode = PanningMode.VerticalOnly, Focusable = false
        };
        scroll.PreviewMouseWheel += (_, e) =>
        {
            scroll.ScrollToVerticalOffset(scroll.VerticalOffset - Math.Sign(e.Delta) * rowHeight);
            e.Handled = true;
        };
        return scroll;
    }

    private static void HandleDrag(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = Launcher.Dropped(e.Data).Length > 0 ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void Redraw(bool save, AppGroup? arrival = null)
    {
        _hint.Visibility = Groups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _tiles.Children.Clear();
        _tiles.Width = CellWidth;
        foreach (var group in Groups)
        {
            Tile? tile = null;
            tile = new(Tile.FolderIcon(group), group.Name, CellWidth, CellHeight, () => Toggle(group, tile!));
            tile.AcceptApps(files => Append(group, files));
            var remove = new MenuItem { Header = "从应用区移除文件夹" };
            remove.Click += (_, _) =>
            {
                CloseFolder();
                Groups.Remove(group);
                Redraw(true);
            };
            tile.ContextMenu = new ContextMenu { Items = { remove } };
            _tiles.Children.Add(tile);
            if (group == arrival) tile.Arrive(0);
            else if (!save && _tiles.Children.Count <= 6) tile.Arrive(175 + 47 * _tiles.Children.Count);
        }
        if (save) App.State.Save();
    }

    private void Append(AppGroup group, string[] files)
    {
        group.Items.AddRange(files.Except(group.Items, StringComparer.OrdinalIgnoreCase).ToArray());
        Redraw(true, group);
        if (_active == group) _apps?.Reload();
    }

    private void Toggle(AppGroup group, Tile tile)
    {
        bool same = _active == group;
        var center = tile.PointToScreen(new Point(tile.ActualWidth / 2, tile.ActualHeight / 2));
        CloseFolder();
        if (same) return;
        var host = (GlassWindow)Window.GetWindow(this);
        var body = new Grid { Background = Brushes.Transparent, AllowDrop = true };
        body.DragOver += HandleDrag;
        body.Drop += (_, e) =>
        {
            var files = Launcher.Dropped(e.Data);
            e.Effects = files.Length == 0 ? DragDropEffects.None : DragDropEffects.Copy;
            if (files.Length != 0) Append(group, files);
            e.Handled = true;
        };
        body.RowDefinitions.Add(new() { Height = new(61) });
        body.RowDefinitions.Add(new());
        var editor = new TextBox
        {
            Text = group.Name, FontSize = 17, Foreground = Brushes.White,
            CaretBrush = Brushes.White, Background = Brushes.Transparent, BorderThickness = new(0),
            FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center, Padding = new(3, 4, 3, 4),
            VerticalAlignment = VerticalAlignment.Center, Width = 248, MaxLength = 28,
            ToolTip = "点击修改文件夹名称", Effect = Design.Shadow(5, 1, .35)
        };
        GlassInk.Attach(editor);
        editor.GotKeyboardFocus += (_, _) => editor.SelectAll();
        editor.LostKeyboardFocus += (_, _) => SaveName(group, editor);
        editor.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) editor.Text = group.Name;
            if (e.Key is Key.Enter or Key.Escape)
            {
                e.Handled = true;
                SaveName(group, editor);
                _flyout?.Focus();
                Keyboard.ClearFocus();
            }
        };
        body.Children.Add(editor);
        var apps = new AppRows(group, item => CreateApp(group, item));
        var scroller = apps.Scroller;
        scroller.Margin = new(0, 0, 0, 15);
        SetRow(scroller, 1);
        body.Children.Add(scroller);
        _active = group;
        _apps = apps;
        int height = 76 + apps.VisibleHeight;
        var flyout = new GlassWindow(312, height, body, null, host.Scale) { Owner = host };
        _flyout = flyout;
        flyout.KeyDown += (_, e) => { if (e.Key == Key.Escape) CloseFolder(); };
        flyout.Deactivated += (_, _) =>
        {
            if (_flyout == flyout && !IsMouseOver) CloseFolder();
        };
        void Release()
        {
            if (_flyout != flyout) return;
            SaveName(group, editor);
            _active = null;
            _flyout = null;
            _release = null;
            _apps = null;
        }
        _release = Release;
        flyout.Closing += (_, _) => Release();
        flyout.ShowBeside(host.Pane, (int)center.Y);
        Motion.Rise(editor, 9, 35);
        apps.Reveal();
    }

    private AppRows? _apps;

    private Tile CreateApp(AppGroup group, string item)
    {
        var tile = new Tile(Launcher.Icon(item, 52), Launcher.Name(item), AppRows.Cell, AppRows.Cell, () =>
        {
            CloseFolder();
            Launcher.Open(item);
        });
        var remove = new MenuItem { Header = "从文件夹移除" };
        remove.Click += (_, _) =>
        {
            if (_active != group || !group.Items.Remove(item)) return;
            if (group.Items.Count == 0)
            {
                CloseFolder();
                Groups.Remove(group);
            }
            else _apps?.Reload();
            Redraw(true);
        };
        tile.ContextMenu = new ContextMenu { Items = { remove } };
        return tile;
    }

    // Keep a full scroll extent, but allocate controls and request Shell
    // icons only for rows intersecting the viewport (including partial rows).
    private sealed class AppRows
    {
        public const int Cell = 92;
        private const int Columns = 3;
        private readonly Canvas _canvas = new() { HorizontalAlignment = HorizontalAlignment.Center };
        private readonly AppGroup _group;
        private readonly Func<string, Tile> _create;
        private int RowCount => Math.Max(1, (_group.Items.Count + Columns - 1) / Columns);
        public ScrollViewer Scroller { get; }
        public int VisibleHeight { get; }

        public AppRows(AppGroup group, Func<string, Tile> create)
        {
            _group = group;
            _create = create;
            VisibleHeight = Math.Min(3, RowCount) * Cell;
            Scroller = ListView(_canvas, Cell);
            Scroller.ScrollChanged += (_, e) =>
            {
                if (e.OriginalSource == Scroller) UpdateRows();
            };
            Reload();
        }

        public void Reload()
        {
            _canvas.Children.Clear();
            _canvas.Width = Math.Clamp(_group.Items.Count, 1, Columns) * Cell;
            _canvas.Height = RowCount * Cell;
            UpdateRows();
        }

        private void UpdateRows()
        {
            double offset = Math.Clamp(Scroller.VerticalOffset, 0, Math.Max(0, _canvas.Height - VisibleHeight));
            int first = (int)(offset / Cell);
            int end = Math.Min(RowCount, (int)Math.Ceiling((offset + VisibleHeight) / Cell));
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
                    row.Children.Add(_create(_group.Items[i]));
                rows.Insert(slot, row);
            }
        }

        public void Reveal()
        {
            for (int i = 0; i < _canvas.Children.Count; i++)
                Motion.Rise((FrameworkElement)_canvas.Children[i], 14, 55 + i * 38);
        }
    }

    private void SaveName(AppGroup group, TextBox box)
    {
        var value = box.Text.Trim();
        if (value.Length == 0) box.Text = group.Name;
        else if (value != group.Name)
        {
            group.Name = value;
            Redraw(true);
        }
    }

    public void CloseFolder()
    {
        var closing = _flyout;
        _release?.Invoke();
        closing?.Dismiss();
    }
}
