namespace Lyra;

internal static class GlassContour
{
    // Cubic superellipse arcs. The same curve is used for clipping, shading
    // and the contact shadow, so highlights meet at the corners at any DPI.
    public static Geometry Make(double w, double h, double r)
    {
        var path = new StreamGeometry();
        using (var ctx = path.Open())
        {
            ctx.BeginFigure(new(r, 0), true, true);
            Arc(w - r, r, -1);
            Arc(w - r, h - r, 0);
            Arc(r, h - r, 1);
            Arc(r, r, 2);

            void Arc(double cx, double cy, int quadrant)
            {
                for (int i = 0; i <= 24; i++)
                {
                    double t = (quadrant + i / 24d) * Math.PI * .5;
                    double x = Math.Cos(t), y = Math.Sin(t);
                    double k = r / Math.Cbrt(Math.Abs(x * x * x) + Math.Abs(y * y * y));
                    ctx.LineTo(new(cx + k * x, cy + k * y), true, true);
                }
            }
        }
        path.Freeze();
        return path;
    }
}
