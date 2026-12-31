using System.Runtime.InteropServices;
using Microsoft.Win32;
using Bounds = System.Drawing.Rectangle;

namespace Lyra;

// Read only the OS wallpaper. Desktop windows and their contents are never captured.
internal sealed class Wallpaper
{
    private const int Step = 2;
    // One luminance value per 8x8 desktop pixels is enough to adapt small labels.
    private const int Cell = 4;
    private readonly byte[] _light;
    private readonly int _columns, _rows;
    private readonly int _width;
    private readonly int _height;
    public BitmapSource Texture { get; }
    public int Width => _width * Step;
    public int Height => _height * Step;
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

    private Wallpaper(Bounds monitor)
    {
        _width = Math.Max(2, monitor.Width / Step + 2);
        _height = Math.Max(2, monitor.Height / Step + 2);
        var pixels = new int[_width * _height];
        Read(monitor, pixels);
        Texture = BitmapSource.Create(_width, _height, 96, 96, PixelFormats.Bgr32, null, pixels, _width * 4);
        Texture.Freeze();
        _columns = (_width + Cell - 1) / Cell;
        _rows = (_height + Cell - 1) / Cell;
        _light = new byte[_columns * _rows];
        for (int y = 0; y < _rows; y++)
        for (int x = 0; x < _columns; x++)
        {
            int intensity = 0;
            for (int j = 0; j < Cell; j++)
            for (int i = 0; i < Cell; i++)
            {
                int packed = pixels[Math.Min(y * Cell + j, _height - 1) * _width + Math.Min(x * Cell + i, _width - 1)];
                int r = packed >> 16 & 255, g = packed >> 8 & 255, b = packed & 255;
                intensity += 54 * r * r + 183 * g * g + 19 * b * b;
            }
            _light[y * _columns + x] = (byte)Math.Sqrt(intensity / (256 * Cell * Cell));
        }
    }

    public (double average, int range) LightUnder(System.Windows.Rect area)
    {
        int left = Math.Clamp((int)(area.Left * _width / Cell), 0, _columns - 1);
        int right = Math.Clamp((int)(area.Right * _width / Cell), left, _columns - 1);
        int top = Math.Clamp((int)(area.Top * _height / Cell), 0, _rows - 1);
        int bottom = Math.Clamp((int)(area.Bottom * _height / Cell), top, _rows - 1);
        int sum = 0, low = 255, high = 0;
        for (int row = top; row <= bottom; row++)
        for (int col = left; col <= right; col++)
        {
            int light = _light[row * _columns + col];
            sum += light;
            low = Math.Min(low, light);
            high = Math.Max(high, light);
        }
        return ((double)sum / ((bottom - top + 1) * (right - left + 1)), high - low);
    }

    private void Read(Bounds monitor, int[] pixels)
    {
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

        Array.Fill(pixels, (int)((solid & 255) << 16 | (solid & 0xff00) | (solid >> 16 & 255)));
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
                    if (i >= 0 && i < width) pixels[y * _width + x] = data[(j * h / height) * w + i * w / width];
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or COMException)
        { /* Keep the system background colour for unavailable wallpapers. */ }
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
