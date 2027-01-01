using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Lyra;

internal static class Launcher
{
    public const string Edge = "lyra:edge";
    public const string Explorer = "lyra:explorer";
    private static readonly string[] Allowed = [".exe", ".lnk", ".url", ".appref-ms", ".msc"];
    private static readonly string? EdgePath = new[]
    {
        Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles,
        Environment.SpecialFolder.LocalApplicationData
    }.Select(folder => Path.Combine(Environment.GetFolderPath(folder), @"Microsoft\Edge\Application\msedge.exe"))
     .FirstOrDefault(File.Exists);

    public static string Name(string item) => item switch
    {
        Edge => "Microsoft Edge", Explorer => "文件资源管理器", _ => Path.GetFileNameWithoutExtension(item)
    };

    private static string Resolve(string item) => item switch
    {
        Explorer => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
        Edge => EdgePath ?? "microsoft-edge:",
        _ => item
    };

    public static string[] Dropped(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.FileDrop) || data.GetData(DataFormats.FileDrop) is not string[] files) return [];
        return files.Where(IsApp).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static bool IsApp(string item) =>
        Path.IsPathFullyQualified(item) && Allowed.Contains(Path.GetExtension(item), StringComparer.OrdinalIgnoreCase);

    public static async void Open(string item)
    {
        string target = Resolve(item);
        try
        {
            await Task.Run(() =>
            {
                if (item != Edge && item != Explorer && !IsApp(item)) throw new InvalidOperationException();
                using var process = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            });
        }
        catch { App.Notify($"无法启动 {Name(item)}，请确认应用或快捷方式仍然存在。"); }
    }

    private static readonly BlockingCollection<Action> IconQueue = new();
    private static readonly ConcurrentDictionary<string, WeakReference<BitmapSource>> Cache = new(StringComparer.OrdinalIgnoreCase);

    static Launcher()
    {
        var worker = new Thread(() =>
        {
            foreach (var job in IconQueue.GetConsumingEnumerable()) job();
        }) { Name = "Lyra · Shell icons", IsBackground = true };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }

    public static FrameworkElement Icon(string item, double size)
    {
        var grid = new Grid { Width = size, Height = size, IsHitTestVisible = false };
        var image = new Image { Stretch = Stretch.Uniform, Effect = size > 30 ? Design.Shadow(4, 1, .22) : null };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        grid.Children.Add(image);
        // Folder previews keep frozen Shell bitmaps alive. Reuse those on
        // first layout instead of queuing another placeholder and UI update.
        if (Cache.TryGetValue(item, out var cached) && cached.TryGetTarget(out var bitmap))
        {
            image.Source = bitmap;
            return grid;
        }
        var fallback = new Border
        {
            Background = Design.Gradient(1.3, ("#D2E5EBF6", 0), ("#74677587", 1)),
            CornerRadius = new(size * .22),
            Child = Design.Label(Name(item).FirstOrDefault().ToString().ToUpperInvariant(), size * .5, true)
        };
        grid.Children.Add(fallback);
        var dispatcher = grid.Dispatcher;
        IconQueue.Add(() =>
        {
            try
            {
                if (!Cache.TryGetValue(item, out var weak) || !weak.TryGetTarget(out var icon))
                {
                    icon = ShellIcon(Resolve(item));
                    if (icon == null) return;
                    Cache[item] = new(icon);
                }
                dispatcher.InvokeAsync(() =>
                {
                    image.Source = icon;
                    grid.Children.Remove(fallback);
                }, DispatcherPriority.Background);
            }
            catch (Exception e) { Trace.WriteLine(e); }
        });
        return grid;
    }

    private static BitmapSource? ShellIcon(string file)
    {
        Guid iid = typeof(IImageFactory).GUID;
        if (SHCreateItemFromParsingName(file, 0, ref iid, out var factory) < 0) return null;
        nint bitmap = 0;
        try
        {
            if (factory.GetImage(new System.Drawing.Size(96, 96), 0x5, out bitmap) < 0 || bitmap == 0) return null;
            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally
        {
            if (bitmap != 0) DeleteObject(bitmap);
            Marshal.FinalReleaseComObject(factory);
        }
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B")]
    private interface IImageFactory
    {
        [PreserveSig] int GetImage(System.Drawing.Size size, uint flags, out nint image);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHCreateItemFromParsingName(string name, nint context, ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IImageFactory factory);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
}
