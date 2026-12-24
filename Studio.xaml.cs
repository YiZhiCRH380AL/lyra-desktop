using System.ComponentModel;
namespace Lyra;

internal partial class Studio : Window
{
    private readonly DockModel _model;
    private Entry? _folder;
    private bool _ready;

    internal Studio(DockModel model)
    {
        _model = model;
        InitializeComponent();
        var area = SystemParameters.WorkArea;
        MinHeight = Math.Min(MinHeight, area.Height);
        MinWidth = Math.Min(MinWidth, area.Width);
        Width = Math.Min(Width, area.Width - 24);
        Height = Math.Min(Height, area.Height - 30);
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + (area.Height - Height) / 2;
        var state = model.State;
        IconSize.Value = state.Size;
        Zoom.Value = state.Zoom;
        Gap.Value = state.Gap;
        var current = state.Surface switch {
            Material.Liquid => Liquid, Material.Clear => Clear, Material.Graphite => Graphite, _ => Acrylic
        };
        current.IsChecked = true;
        _ready = true;
        model.Changed += Update;
        SystemParameters.StaticPropertyChanged += SystemChanged;
        Activated += (_, _) => Animate();
        Deactivated += (_, _) => Animate();
        StateChanged += (_, _) => Animate();
        IsVisibleChanged += (_, _) => Animate();
        Closed += (_, _) => {
            Flow.Animate(false);
            model.Changed -= Update;
            SystemParameters.StaticPropertyChanged -= SystemChanged;
            model.Flush();
        };
        Update(Change.Visibility);
    }

    private void SystemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation)) Update(Change.Appearance);
    }

    private void Animate() => Flow.Animate(IsActive && IsVisible && WindowState != WindowState.Minimized
        && Landing.Visibility == Visibility.Visible && _model.Motion);

    private void Update(Change change)
    {
        var s = _model.State;
        Status.Fill = Ui.Brush(s.Enabled ? "#91EDC4" : "#76837D");
        VisibilityText.Text = s.Enabled ? "隐藏 Dock" : "显示 Dock";
        Footer.Text = s.Enabled ? "更改会自动保存。关闭窗口后，可从系统托盘重新打开 Lyra。" :
            "Dock 已隐藏。点击右上角的「显示 Dock」即可恢复。";
        SizeText.Text = $"{s.Size} px";
        ZoomText.Text = $"{s.Zoom}%";
        GapText.Text = $"{s.Gap} px";
        Zoom.IsEnabled = _model.Motion;
        Switch.Background = Ui.Brush(s.ReduceMotion ? "#95ECC1" : "#43554E");
        Knob.Fill = s.ReduceMotion ? Ui.Brush("#0D3A2A") : Brushes.White;
        Knob.HorizontalAlignment = s.ReduceMotion ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        if (change == Change.Layout && Library.IsVisible) Populate();
        Animate();
    }

    private void Start(object sender, RoutedEventArgs e)
    {
        _model.SetVisible(true);
        Edit();
    }

    internal void Edit()
    {
        if (Editor.Visibility == Visibility.Visible) return;
        Landing.Visibility = Visibility.Collapsed;
        Editor.Visibility = Visibility.Visible;
        var area = SystemParameters.WorkArea;
        if (WindowState == WindowState.Normal && Top + Height > area.Bottom - 120)
        {
            Height = Math.Min(Height, Math.Max(MinHeight, area.Height - 145));
            Top = Math.Max(area.Top, area.Bottom - Height - 132);
        }
        if (AppsTab.IsChecked == true) Populate();
        Animate();
        Ui.Fade(Editor, _model.Motion);
    }

    internal void Organize(Entry? folder)
    {
        Edit();
        _folder = folder;
        if (AppsTab.IsChecked == true) Populate();
        else AppsTab.IsChecked = true;
    }

    private void Home(object sender, RoutedEventArgs e)
    {
        Editor.Visibility = Visibility.Collapsed;
        Landing.Visibility = Visibility.Visible;
        Animate();
    }

    private void TabChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        var apps = sender == AppsTab;
        Library.Visibility = apps ? Visibility.Visible : Visibility.Collapsed;
        Appearance.Visibility = apps ? Visibility.Collapsed : Visibility.Visible;
        if (apps) Populate();
        Ui.Fade(apps ? Library : Appearance, _model.Motion);
    }

    private void Populate()
    {
        if (_folder != null && !_model.State.Items.Contains(_folder)) _folder = null;
        var items = _folder?.Children ?? _model.State.Items;
        Back.Visibility = _folder == null ? Visibility.Collapsed : Visibility.Visible;
        NewFolder.Visibility = _folder == null ? Visibility.Visible : Visibility.Collapsed;
        ListTitle.Text = $"{_folder?.Name ?? "全部项目"}   ·   {items.Count}";
        Hint.Text = _folder == null
            ? "拖到图标中央可合并为文件夹，拖到两侧可排序。右键可重命名、移除或解散。"
            : "单击启动应用，拖动可排序。右键选择「移回 Dock」可将应用移出文件夹。";
        Empty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Tiles.Children.Clear();
        foreach (var item in items)
        {
            var tile = Ui.Tile(item, 97, () => {
                if (item.IsFolder) Organize(item);
                else DockModel.Launch(item);
            });
            Ui.AttachEditing(tile, item, _model, this);
            Tiles.Children.Add(tile);
        }
    }

    private void Choose(object sender, RoutedEventArgs e)
    {
        if (!_ready || sender is not RadioButton { Tag: string tag }) return;
        _model.State.Surface = Enum.Parse<Material>(tag);
        _model.Notify(Change.Appearance);
    }

    private void Slide(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        _model.State.Size = (int)IconSize.Value;
        _model.State.Zoom = (int)Zoom.Value;
        _model.State.Gap = (int)Gap.Value;
        _model.Notify(Change.Appearance);
    }

    private void SwitchMotion(object sender, RoutedEventArgs e)
    {
        _model.State.ReduceMotion = !_model.State.ReduceMotion;
        _model.Notify(Change.Appearance);
    }

    private void CreateFolder(object sender, RoutedEventArgs e)
    {
        if (Ui.NameDialog(this, "新建文件夹", "新建文件夹") is { Length: > 0 } name)
            _model.NewFolder(name);
    }

    private void FilesOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void FilesDropped(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files) _model.Add(files, _folder);
        e.Handled = true;
    }

    private void DragTitle(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void GoBack(object sender, RoutedEventArgs e) => Organize(null);
    private void Pick(object sender, RoutedEventArgs e) => _model.Pick(this, _folder);
    private void ToggleDock(object sender, RoutedEventArgs e) => _model.SetVisible(!_model.State.Enabled);
    private void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Dismiss(object sender, RoutedEventArgs e) => Close();
    private void Exit(object sender, RoutedEventArgs e) => App.Host.Quit();
}
