using System.Threading.Tasks;
namespace Lyra;

internal static class ShellIcons
{
    private static readonly Dictionary<string, Task<BitmapSource?>> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static void Prune(List<Entry> entries)
    {
        var keep = entries.Concat(entries.SelectMany(e => e.Children))
            .Select(e => e.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var key in Cache.Keys.Where(k => !keep.Contains(k)).ToArray()) Cache.Remove(key);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileIcon
    {
        public IntPtr Handle;
        public int Index;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attrs, out FileIcon info, uint size, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);

    private static BitmapSource Copy(IntPtr handle)
    {
        var image = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        image.Freeze();
        return image;
    }

    private static BitmapSource? Read(string path)
    {
        try
        {
            if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                using var icon = System.Drawing.Icon.ExtractIcon(path, 0, 96);
                if (icon != null) return Copy(icon.Handle);
            }
            // Let the shell resolve each shortcut's own icon, including custom icon locations.
            if (SHGetFileInfo(path, 0, out var info, (uint)Marshal.SizeOf<FileIcon>(), 0x100) == IntPtr.Zero ||
                info.Handle == IntPtr.Zero) return null;
            try { return Copy(info.Handle); }
            finally { DestroyIcon(info.Handle); }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or ExternalException or
            InvalidOperationException or NotSupportedException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private static async void Populate(Grid surface, string path)
    {
        if (!Cache.TryGetValue(path, out var loading))
            Cache[path] = loading = Task.Run(() => Read(path));
        if (await loading is not { } image) return;
        var visual = new Image { Source = image, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        surface.Children.Clear();
        surface.Children.Add(visual);
    }

    public static FrameworkElement Create(Entry item, double size)
    {
        var tile = new Grid { Width = size, Height = size, IsHitTestVisible = false };
        var plate = new Border {
            Background = Ui.Brush(item.IsFolder ? "#CC395C53" : "#194838"),
            CornerRadius = new CornerRadius(size * .25),
            BorderBrush = Ui.Brush("#52EAFFF4"), BorderThickness = new Thickness(1)
        };
        tile.Children.Add(plate);
        if (!item.IsFolder)
        {
            plate.Child = new TextBlock {
                Text = System.Globalization.StringInfo.GetNextTextElement(item.Name).ToUpperInvariant(),
                FontSize = size * .46, Foreground = Brushes.Honeydew, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            Populate(tile, item.Target!);
        }
        else if (item.Children.Count == 0)
            plate.Child = Ui.Glyph("\uE8B7", size * .5);
        else
        {
            var grid = new System.Windows.Controls.Primitives.UniformGrid {
                Rows = 2, Columns = 2, Margin = new Thickness(size * .08)
            };
            foreach (var child in item.Children.Take(4)) grid.Children.Add(Create(child, size * .36));
            plate.Child = grid;
        }
        return tile;
    }
}
