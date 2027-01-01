namespace Lyra;

// Windows 11 paints its own XAML background in front of a native accent.
// Compute a soft cutout from the actual bar, including running indicators,
// badges, hover highlights and text. No assumptions about pinned app order.
internal sealed class TaskbarMask
{
    private byte[] _coverage = [];
    private int[] _upper = [], _lower = [];

    public void Build(int[] pixels, int width, int height)
    {
        if (height < 12 || width < height)
        {
            Array.Clear(pixels);
            return;
        }
        if (_coverage.Length != pixels.Length) _coverage = new byte[pixels.Length];
        if (_upper.Length != width)
        {
            _upper = new int[width];
            _lower = new int[width];
        }

        // Explorer leaves some padding above and below the buttons. Use two
        // local references per column so the wallpaper tint can vary across it.
        int inset = Math.Max(2, height / 20);
        Array.Copy(pixels, width * inset, _upper, 0, width);
        Array.Copy(pixels, width * (height - inset - 1), _lower, 0, width);
        int foreground = 0;
        for (int i = 0; i < pixels.Length; i += width)
        for (int x = 0; x < width; x++)
        {
            int color = pixels[i + x];
            int distance = Math.Min(Delta(color, _upper[x]), Delta(color, _lower[x]));
            if (distance > 30) foreground++;
            _coverage[i + x] = (byte)Math.Clamp((18 - distance) * 22, 0, 255);
        }
        // A blocked or blank capture must never become an opaque bar over
        // Start. Require at least a small visible glyph before compositing.
        if (foreground < height)
        {
            Array.Clear(pixels);
            return;
        }

        // Leave a one-pixel margin around foreground strokes. This also
        // protects dark outlines that happen to match the background color.
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int i = y * width + x;
            int a = _coverage[i];
            if (y > 0 && y < height - 1)
                a = Math.Min(a, Math.Min(_coverage[i - width], _coverage[i + width]));
            if (x > 0 && x < width - 1)
                a = Math.Min(a, Math.Min(_coverage[i - 1], _coverage[i + 1]));
            pixels[i] = a << 24;
        }
    }

    private static int Delta(int a, int b) =>
        Math.Max(Math.Abs((a & 255) - (b & 255)), Math.Max(
            Math.Abs(((a >> 8) & 255) - ((b >> 8) & 255)),
            Math.Abs(((a >> 16) & 255) - ((b >> 16) & 255))));
}
