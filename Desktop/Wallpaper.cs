using System.Runtime.InteropServices;
using Microsoft.Win32;
using Bounds = System.Drawing.Rectangle;

namespace Lyra;

// Read only the OS wallpaper. Desktop windows and their contents are never captured.
internal sealed class Wallpaper
{
    private const int Step = 5;
    private readonly int[] _pixels;
    private readonly int _width;
    private readonly int _height;
    private readonly Bounds _bounds;
    private static readonly Dictionary<Bounds, Wallpaper> Cache = [];

    public static Wallpaper For(Bounds monitor)
    {
        lock (Cache)
        {
            if (!Cache.TryGetValue(monitor, out var wallpaper))
                Cache[monitor] = wallpaper = new(monitor);
            return wallpaper;
        }
    }

    public static void Invalidate()
    {
        lock (Cache) Cache.Clear();
    }

    public int At(double x, double y)
    {
        double u = Math.Clamp((x - _bounds.X) / Step, 0, _width - 1.001);
        double v = Math.Clamp((y - _bounds.Y) / Step, 0, _height - 1.001);
        int i = (int)v * _width + (int)u;
        int fx = (int)((u - (int)u) * 256);
        int fy = (int)((v - (int)v) * 256);
        return Mix(Mix(_pixels[i], _pixels[i + 1], fx), Mix(_pixels[i + _width], _pixels[i + _width + 1], fx), fy);
    }

    private static int Mix(int a, int b, int f)
    {
        int rb = (a & 0xff00ff) * (256 - f) + (b & 0xff00ff) * f;
        int g = (a & 0xff00) * (256 - f) + (b & 0xff00) * f;
        return ((rb >> 8) & 0xff00ff) | ((g >> 8) & 0xff00);
    }

    private Wallpaper(Bounds monitor)
    {
        _bounds = monitor;
        _width = Math.Max(2, monitor.Width / Step + 2);
        _height = Math.Max(2, monitor.Height / Step + 2);
        _pixels = new int[_width * _height];
        uint mode = 4;
        uint solid = 0x55422d;
        string? path = null;
        IDesktopWallpaper? source = null;
        try
        {
            source = (IDesktopWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(
                new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"), true)!)!;
            solid = source.GetBackgroundColor();
            mode = source.GetPosition();
            uint count = source.GetMonitorDevicePathCount();
            for (uint i = 0; i < count; i++)
            {
                var id = source.GetMonitorDevicePathAt(i);
                var rect = source.GetMonitorRect(id);
                if (rect.Left != monitor.Left || rect.Top != monitor.Top) continue;
                path = source.GetWallpaper(id);
                break;
            }
        }
        catch (COMException) { }
        finally { if (source != null) Marshal.FinalReleaseComObject(source); }

        Array.Fill(_pixels, (int)((solid & 255) << 16 | (solid & 0xff00) | (solid >> 16 & 255)));
        try
        {
            path ??= Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "WallPaper", "") as string;
            if (string.IsNullOrEmpty(path)) return;
            if (!File.Exists(path))
                path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Microsoft", "Windows", "Themes", "TranscodedWallpaper");
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var frame = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            int width = frame.PixelWidth, height = frame.PixelHeight;
            if (width < 1 || height < 1) return;
            var span = mode == 5 ? Forms.SystemInformation.VirtualScreen : monitor;
            double sx = (double)span.Width / width, sy = (double)span.Height / height;
            if (mode == 3) sx = sy = Math.Min(sx, sy);
            if (mode >= 4) sx = sy = Math.Max(sx, sy);
            if (mode <= 1) sx = sy = 1;
            var small = new TransformedBitmap(frame, new ScaleTransform(
                Math.Clamp(sx / Step, 1d / width, 1), Math.Clamp(sy / Step, 1d / height, 1)));
            var bitmap = new FormatConvertedBitmap(small, PixelFormats.Bgr32, null, 0);
            int w = bitmap.PixelWidth, h = bitmap.PixelHeight;
            var data = new int[w * h];
            bitmap.CopyPixels(data, w * 4, 0);
            double x0 = (span.Width - width * sx) / 2 + span.Left - monitor.Left;
            double y0 = (span.Height - height * sy) / 2 + span.Top - monitor.Top;
            for (int y = 0; y < _height; y++)
            {
                int j = mode == 1 ? y * Step % height : (int)((y * Step - y0) / sy);
                if (j < 0 || j >= height) continue;
                for (int x = 0; x < _width; x++)
                {
                    int i = mode == 1 ? x * Step % width : (int)((x * Step - x0) / sx);
                    if (i >= 0 && i < width) _pixels[y * _width + x] = data[(j * h / height) * w + i * w / width];
                }
            }
            var scratch = new int[_pixels.Length];
            for (int pass = 0; pass < 3; pass++)
            {
                Blur(_pixels, scratch, _width, _height);
                Blur(scratch, _pixels, _height, _width);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or COMException)
        { /* Keep the system background colour for unavailable wallpapers. */ }
    }

    // Each horizontal pass transposes the output for the next vertical pass.
    private static void Blur(int[] input, int[] output, int w, int h)
    {
        const int radius = 2, count = radius * 2 + 1;
        for (int y = 0; y < h; y++)
        {
            int r = 0, g = 0, b = 0;
            for (int x = -radius; x < w + radius; x++)
            {
                int c = input[y * w + Math.Clamp(x, 0, w - 1)];
                r += (c >> 16) & 255; g += (c >> 8) & 255; b += c & 255;
                if (x < radius) continue;
                output[(x - radius) * h + y] = (r / count << 16) | (g / count << 8) | (b / count);
                c = input[y * w + Math.Max(0, x - radius * 2)];
                r -= (c >> 16) & 255; g -= (c >> 8) & 255; b -= c & 255;
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] string path);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string id);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
        Rect GetMonitorRect([MarshalAs(UnmanagedType.LPWStr)] string id);
        void SetBackgroundColor(uint value);
        uint GetBackgroundColor();
        void SetPosition(uint value);
        uint GetPosition();
    }
}
