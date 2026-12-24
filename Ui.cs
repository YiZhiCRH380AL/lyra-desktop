using System.Windows.Automation;
using System.Windows.Controls.Primitives;
namespace Lyra;

internal static class Ui
{
    private const string ItemFormat = "Lyra.Dock.Entry";
    private static Entry? _dragged;

    public static SolidColorBrush Brush(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }

    public static TextBlock Glyph(string text, double size) => new() {
        Text = text, FontSize = size, Style = (Style)Application.Current.FindResource("Glyph")
    };

    public static Button Button(object content, string label, Action? click = null, string style = "Quiet")
    {
        var button = new Button {
            Content = content, Style = (Style)Application.Current.FindResource(style),
            ToolTip = label
        };
        AutomationProperties.SetName(button, label);
        ToolTipService.SetInitialShowDelay(button, 450);
        ToolTipService.SetPlacement(button, PlacementMode.Top);
        if (click != null) button.Click += (_, _) => click();
        return button;
    }

    public static Button Tile(string name, FrameworkElement icon, double width, Action open)
    {
        var stack = new StackPanel();
        stack.Children.Add(icon);
        stack.Children.Add(new TextBlock {
            Width = width - 12, Text = name, TextAlignment = TextAlignment.Center,
            FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 7, 0, 0)
        });
        var tile = Button(stack, name, open);
        tile.Padding = new Thickness(0);
        tile.Width = width;
        tile.Height = 94;
        return tile;
    }

    public static Button Tile(Entry entry, double width, Action open) =>
        Tile(entry.Name, ShellIcons.Create(entry, 45), width, open);

    public static void MenuItem(ContextMenu menu, string text, Action action)
    {
        var option = new MenuItem { Header = text, Padding = new Thickness(9, 6, 18, 6) };
        option.Click += (_, _) => action();
        menu.Items.Add(option);
    }

    public static string? NameDialog(Window parent, string title, string value)
    {
        var panel = new StackPanel { Margin = new Thickness(22) };
        var box = new TextBox {
            Text = value, Padding = new Thickness(10, 9, 10, 9), MaxLength = 40,
            Foreground = Brushes.White, Background = Brush("#122C21"), CaretBrush = Brushes.White,
            BorderBrush = Brush("#6ACDA5"), Margin = new Thickness(0, 16, 0, 20)
        };
        var window = new Window {
            Style = (Style)Application.Current.FindResource("LyraWindow"),
            Title = title, Owner = parent, Width = 356, SizeToContent = SizeToContent.Height,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = parent is DockWindow ? WindowStartupLocation.CenterScreen :
                WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            Content = new Border { BorderThickness = new Thickness(1), BorderBrush = Brush("#355348"), Child = panel }
        };
        panel.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(box);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = Button("取消", "取消", () => window.DialogResult = false);
        cancel.IsCancel = true;
        var ok = Button("确定", "确定", () => window.DialogResult = true, "Action");
        ok.IsDefault = true;
        ok.Margin = new Thickness(8, 0, 0, 0);
        box.TextChanged += (_, _) => ok.IsEnabled = !string.IsNullOrWhiteSpace(box.Text);
        actions.Children.Add(cancel);
        actions.Children.Add(ok);
        panel.Children.Add(actions);
        window.ContentRendered += (_, _) => { box.Focus(); box.SelectAll(); };
        return window.ShowDialog() == true ? box.Text.Trim() : null;
    }

    public static void AttachEditing(Button button, Entry entry, DockModel model, Window owner)
    {
        var menu = new ContextMenu();
        var parent = model.Parent(entry);
        MenuItem(menu, "重命名", () => {
            if (NameDialog(owner, "重命名", entry.Name) is not { Length: > 0 } name) return;
            entry.Name = name;
            model.Notify(Change.Layout);
        });
        if (entry.IsFolder) MenuItem(menu, "添加应用", () => model.Pick(owner, entry));
        if (parent != null) MenuItem(menu, "移回 Dock", () => model.Extract(entry));
        menu.Items.Add(new Separator());
        MenuItem(menu, entry.IsFolder ? "解散文件夹" : "从 Lyra 移除", () => model.Remove(entry));
        button.ContextMenu = menu;

        Point? down = null;
        button.PreviewMouseLeftButtonDown += (_, e) => down = e.GetPosition(button);
        button.PreviewMouseLeftButtonUp += (_, _) => down = null;
        button.LostMouseCapture += (_, _) => down = null;
        button.PreviewMouseMove += (_, e) => {
            if (down is not Point start || e.LeftButton != MouseButtonState.Pressed) return;
            var delta = e.GetPosition(button) - start;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            down = null;
            button.ReleaseMouseCapture();
            button.Opacity = .45;
            // Keep the entry and its launch path in process. Only a marker crosses the OLE boundary.
            _dragged = entry;
            try { DragDrop.DoDragDrop(button, new DataObject(ItemFormat, "move"), DragDropEffects.Move); }
            finally { _dragged = null; button.Opacity = 1; }
        };

        DropZone Zone(DragEventArgs e, Entry source)
        {
            double position = e.GetPosition(button).X / Math.Max(1, button.ActualWidth);
            if (source.IsFolder || parent != null) return position < .5 ? DropZone.Before : DropZone.After;
            return position < .24 ? DropZone.Before : position > .76 ? DropZone.After : DropZone.Inside;
        }
        void Reset()
        {
            button.ClearValue(Control.BackgroundProperty);
            button.ClearValue(Control.BorderBrushProperty);
            button.ClearValue(Control.BorderThicknessProperty);
        }
        var edge = Brush("#A4F5D3");
        var hint = Brush("#445CD3A1");
        button.AllowDrop = true;
        button.DragOver += (_, e) => {
            if (_dragged is Entry source && e.Data.GetDataPresent(ItemFormat))
            {
                e.Handled = true;
                if (source == entry) { e.Effects = DragDropEffects.None; return; }
                e.Effects = DragDropEffects.Move;
                button.BorderBrush = edge;
                button.BorderThickness = Zone(e, source) switch {
                    DropZone.Before => new Thickness(3, 0, 0, 0),
                    DropZone.After => new Thickness(0, 0, 3, 0),
                    _ => new Thickness(1)
                };
            }
            else if (entry.IsFolder && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Handled = true;
                e.Effects = DragDropEffects.Copy;
            }
            else return;
            button.Background = hint;
        };
        button.DragLeave += (_, _) => Reset();
        button.Drop += (_, e) => {
            Reset();
            if (_dragged is Entry source && e.Data.GetDataPresent(ItemFormat))
            {
                e.Handled = true;
                model.Move(source, entry, Zone(e, source));
            }
            else if (entry.IsFolder && e.Data.GetData(DataFormats.FileDrop) is string[] files)
            {
                e.Handled = true;
                model.Add(files, entry);
            }
        };
    }

    public static void Fade(UIElement target, bool animate)
    {
        if (!animate) return;
        target.BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(.3, 1, TimeSpan.FromMilliseconds(190)) {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            });
    }
}
