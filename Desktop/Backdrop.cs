using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Runtime.Intrinsics;
using Bounds = System.Drawing.Rectangle;

namespace Lyra;

internal sealed class Backdrop : IDisposable
{
    private int[] _front = [], _back = [];
    public Bounds Area { get; private set; }
    public WriteableBitmap? Texture { get; private set; }
    public enum Result { Failed, Same, Changed }

    public unsafe Result Copy(Bounds area, nint data, int stride, bool rgba)
    {
        int count = checked(area.Width * area.Height);
        if (_back.Length != count) _back = GC.AllocateUninitializedArray<int>(count);
        for (int y = 0; y < area.Height; y++)
        {
            var row = new ReadOnlySpan<int>((void*)(data + y * stride), area.Width);
            var dest = _back.AsSpan(y * area.Width, area.Width);
            if (!rgba) row.CopyTo(dest);
            else
            {
                int x = 0;
                if (Avx2.IsSupported)
                {
                    var mask = Vector128.Create((byte)2,1,0,3, 6,5,4,7, 10,9,8,11, 14,13,12,15);
                    var swap = Vector256.Create(mask, mask);
                    for (; x <= row.Length - 8; x += 8)
                    {
                        var src = Vector256.LoadUnsafe(ref MemoryMarshal.GetReference(row), (nuint)x);
                        Avx2.Shuffle(src.AsByte(), swap).AsInt32().StoreUnsafe(ref dest[x]);
                    }
                }
                for (; x < row.Length; x++)
                {
                    int c = row[x];
                    dest[x] = (c & unchecked((int)0xff00ff00)) | ((c & 255) << 16) | ((c >> 16) & 255);
                }
            }
        }
        return Area == area && _back.AsSpan().SequenceEqual(_front) ? Result.Same : Result.Changed;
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
