using System.Windows.Controls.Primitives;
using System.Windows.Documents;
namespace Lyra;

internal static class FolderFlyout
{
    public static Popup Create(Entry folder, Button anchor, DockModel model)
    {
        var popup = new Popup {
            AllowsTransparency = true, StaysOpen = false, PlacementTarget = anchor,
            Placement = PlacementMode.Custom,
            CustomPopupPlacementCallback = (size, target, offset) => [
                new CustomPopupPlacement(new Point((target.Width - size.Width) / 2, -size.Height - 10),
                    PopupPrimaryAxis.Horizontal)
            ]
        };
        var frame = new Border {
            Background = Ui.Brush("#F914201D"), BorderBrush = Ui.Brush("#60C8E7DB"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(18), Padding = new Thickness(14),
            Width = Math.Min(SystemParameters.WorkArea.Width - 20, 4 * 92 + 50),
            Focusable = true, AllowDrop = true
        };
        TextElement.SetForeground(frame, Ui.Brush("#F1FFF8"));
        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(5, 0, 0, 8) };
        var edit = Ui.Button(Ui.Glyph("\uE70F", 15), "整理文件夹", () => {
            popup.IsOpen = false;
            App.Host.ShowStudio(folder: folder);
        });
        DockPanel.SetDock(edit, Dock.Right);
        header.Children.Add(edit);
        header.Children.Add(new TextBlock {
            Text = folder.Name, FontSize = 17, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold
        });
        stack.Children.Add(header);
        var tiles = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var item in folder.Children)
        {
            tiles.Children.Add(Ui.Tile(item, 92, () => {
                popup.IsOpen = false;
                DockModel.Launch(item);
            }));
        }

        var plus = new Border {
            Child = Ui.Glyph("\uE710", 22), Height = 45, Width = 45,
            BorderThickness = new Thickness(1), BorderBrush = Ui.Brush("#598BF0BC"),
            CornerRadius = new CornerRadius(12)
        };
        tiles.Children.Add(Ui.Tile("添加应用", plus, 92, () => {
            popup.IsOpen = false;
            model.Pick(Window.GetWindow(anchor), folder);
        }));
        stack.Children.Add(new ScrollViewer {
            MaxHeight = Math.Min(320, SystemParameters.WorkArea.Height * .5),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = tiles
        });
        frame.Child = stack;
        popup.Child = frame;
        frame.KeyDown += (_, e) => { if (e.Key == Key.Escape) popup.IsOpen = false; };
        frame.DragOver += (_, e) => {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        frame.Drop += (_, e) => {
            popup.IsOpen = false;
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files) model.Add(files, folder);
            e.Handled = true;
        };
        popup.Opened += (_, _) => {
            frame.Focus();
            Ui.Fade(frame, model.Motion);
            if (!model.Motion) return;
            var transform = new TranslateTransform();
            frame.RenderTransform = transform;
            transform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(9, 0,
                TimeSpan.FromMilliseconds(170)) {
                FillBehavior = FillBehavior.Stop, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        };
        return popup;
    }
}
