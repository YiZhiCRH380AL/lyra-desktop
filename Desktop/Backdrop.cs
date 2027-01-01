using System.Runtime.InteropServices;
using Bounds = System.Drawing.Rectangle;

namespace Lyra;

// A top-down, reusable DIB. Only the worker accesses GDI; no desktop DC is
// held across frames. The UI reads the published buffer, never the one in flight.
internal sealed class Backdrop : IDisposable
{
    private nint _dc, _bitmap, _old, _bits;
    private int[] _front = [], _back = [];
    private int _width, _height;
    public Bounds Area { get; private set; }
    public WriteableBitmap? Texture { get; private set; }

    public enum Result { Failed, Same, Changed }

    public Result Read(Bounds area)
    {
        if (area.Width <= 0 || area.Height <= 0) return Result.Failed;
        nint screen = GetDC(0);
        if (screen == 0) return Result.Failed;
        try
        {
            if (!Prepare(screen, area.Width, area.Height)) return Result.Failed;
            // SRCCOPY | CAPTUREBLT includes layered apps. The host must have
            // successfully requested WDA_EXCLUDEFROMCAPTURE before this call.
            if (!BitBlt(_dc, 0, 0, _width, _height, screen, area.X, area.Y, 0x40CC0020) ||
                !GdiFlush()) return Result.Failed;
            Marshal.Copy(_bits, _back, 0, _back.Length);
            return Area == area && _back.AsSpan().SequenceEqual(_front) ? Result.Same : Result.Changed;
        }
        finally { ReleaseDC(0, screen); }
    }

    private bool Prepare(nint screen, int width, int height)
    {
        if (_dc != 0 && _width == width && _height == height) return true;
        Dispose();
        var info = new BitmapHeader { Size = 40, Width = width, Height = -height, Planes = 1, Bits = 32 };
        _dc = CreateCompatibleDC(screen);
        _bitmap = CreateDIBSection(screen, ref info, 0, out _bits, 0, 0);
        if (_dc == 0 || _bitmap == 0 || _bits == 0 || (_old = SelectObject(_dc, _bitmap)) == 0)
        {
            Dispose();
            return false;
        }
        _width = width;
        _height = height;
        if (_back.Length != width * height) _back = new int[width * height];
        return true;
    }

    // Don't wait for the WPF compositor to release the preceding frame.
    public bool Present(Bounds area)
    {
        var texture = Texture;
        if (texture == null || area.Size != Area.Size)
            texture = new WriteableBitmap(area.Width, area.Height, 96, 96, PixelFormats.Bgr32, null);
        if (!texture.TryLock(new Duration(TimeSpan.Zero))) return false;
        try
        {
            Marshal.Copy(_back, 0, texture.BackBuffer, _back.Length);
            texture.AddDirtyRect(new Int32Rect(0, 0, area.Width, area.Height));
        }
        finally { texture.Unlock(); }
        Texture = texture;
        Area = area;
        (_front, _back) = (_back, _front.Length == _back.Length ? _front : new int[_back.Length]);
        return true;
    }

    public (double average, int range)? LightUnder(Rect region)
    {
        int x0 = Math.Max(0, (int)region.Left), x1 = Math.Min(Area.Width, (int)Math.Ceiling(region.Right));
        int y0 = Math.Max(0, (int)region.Top), y1 = Math.Min(Area.Height, (int)Math.Ceiling(region.Bottom));
        int sum = 0, count = 0, low = 255, high = 0;
        for (int y = y0; y < y1; y += 5)
        for (int x = x0; x < x1; x += 5)
        {
            int pixel = _front[y * Area.Width + x];
            int light = (54 * (pixel >> 16 & 255) + 183 * (pixel >> 8 & 255) + 19 * (pixel & 255)) >> 8;
            sum += light;
            low = Math.Min(low, light);
            high = Math.Max(high, light);
            count++;
        }
        return count == 0 ? null : ((double)sum / count, high - low);
    }

    public void Dispose()
    {
        if (_old != 0) SelectObject(_dc, _old);
        if (_bitmap != 0) DeleteObject(_bitmap);
        if (_dc != 0) DeleteDC(_dc);
        _dc = _bitmap = _old = _bits = 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public int Size, Width, Height;
        public ushort Planes, Bits;
        public int Compression, ImageSize, XResolution, YResolution, Used, Important;
    }

    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateDIBSection(nint dc, ref BitmapHeader header,
        uint usage, out nint pixels, nint section, uint offset);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
    [DllImport("gdi32.dll")] private static extern bool BitBlt(nint dest, int dx, int dy,
        int width, int height, nint src, int sx, int sy, uint operation);
}
