using System.Runtime.InteropServices;
using Bounds = System.Drawing.Rectangle;

namespace Lyra;

internal sealed class Backdrop(Action<int[], int, int>? alphaMask = null) : IDisposable
{
    private int[] _front = [], _back = [];
    public Bounds Area { get; private set; }
    public WriteableBitmap? Texture { get; private set; }
    public enum Result { Failed, Same, Changed }

    public Result Copy(Bounds area, nint data, int stride)
    {
        int count = checked(area.Width * area.Height);
        if (_back.Length != count) _back = GC.AllocateUninitializedArray<int>(count);
        if (stride == area.Width * sizeof(int))
            Marshal.Copy(data, _back, 0, count);
        else
            for (int y = 0; y < area.Height; y++)
                Marshal.Copy(data + (nint)y * stride, _back, y * area.Width, area.Width);
        // Masks are generated on the sampler thread, before handing off a
        // frame to WPF. Keep only alpha, never draw a copy of Explorer's icons.
        alphaMask?.Invoke(_back, area.Width, area.Height);
        return Area == area && _back.AsSpan().SequenceEqual(_front) ? Result.Same : Result.Changed;
    }

    // Don't wait for the WPF compositor to release the preceding frame.
    public bool Present(Bounds area)
    {
        var texture = Texture;
        if (texture == null || area.Size != Area.Size)
            texture = new WriteableBitmap(area.Width, area.Height, 96, 96,
                alphaMask == null ? PixelFormats.Bgr32 : PixelFormats.Pbgra32, null);
        if (!texture.TryLock(new Duration(TimeSpan.Zero))) return false;
        try
        {
            Marshal.Copy(_back, 0, texture.BackBuffer, _back.Length);
            texture.AddDirtyRect(new Int32Rect(0, 0, area.Width, area.Height));
        }
        finally { texture.Unlock(); }
        Texture = texture;
        Area = area;
        (_front, _back) = (_back, _front.Length == _back.Length ? _front : GC.AllocateUninitializedArray<int>(_back.Length));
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
        ScreenSampler.Release(this);
        Texture = null;
        Area = default;
        _front = _back = [];
    }
}
