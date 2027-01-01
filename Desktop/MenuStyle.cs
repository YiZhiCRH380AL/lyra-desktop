using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Color = System.Drawing.Color;
using Pen = System.Drawing.Pen;
using LineCap = System.Drawing.Drawing2D.LineCap;

namespace Lyra;

// Keep ToolStrip's native keyboard navigation, popup placement and accessibility.
internal sealed class MenuStyle : Forms.ToolStripProfessionalRenderer
{
    private bool _dark;
    private Color Surface => _dark ? Color.FromArgb(39,39,42) : Color.FromArgb(249,249,250);
    private Color Text => _dark ? Color.WhiteSmoke : Color.FromArgb(30,30,32);
    private Color Edge => _dark ? Color.FromArgb(70,70,73) : Color.FromArgb(221,221,224);
    private Color Active => _dark ? Color.FromArgb(60,60,65) : Color.FromArgb(233,233,237);

    public MenuStyle() => RoundedEdges = false;

    public static bool Light(bool system = false)
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                system ? "SystemUsesLightTheme" : "AppsUseLightTheme", 1) is 1;
        }
        catch (Exception) { return !system; }
    }

    public void Attach(Forms.ToolStripDropDown menu)
    {
        if (Forms.SystemInformation.HighContrast) return;
        menu.Renderer = this;
        menu.Opening += (_, _) =>
        {
            _dark = !Light();
            float s = menu.DeviceDpi / 96f;
            int pad = (int)Math.Round(6 * s);
            menu.Padding = new Forms.Padding(pad, pad, pad, pad);
            menu.BackColor = Surface;
            menu.ForeColor = Text;
            foreach (Forms.ToolStripItem row in menu.Items)
            {
                if (row is Forms.ToolStripMenuItem)
                {
                    row.Padding = new Forms.Padding(pad, pad, pad * 2, pad);
                    row.ForeColor = Text;
                }
            }
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            {
                int curve = 2, dark = _dark ? 1 : 0;
                DwmSetWindowAttribute(menu.Handle, 33, ref curve, 4);
                DwmSetWindowAttribute(menu.Handle, 20, ref dark, 4);
            }
        };
        foreach (Forms.ToolStripItem row in menu.Items)
            if (row is Forms.ToolStripMenuItem item && item.HasDropDownItems) Attach(item.DropDown);
    }

    protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e) => e.Graphics.Clear(Surface);
    protected override void OnRenderImageMargin(Forms.ToolStripRenderEventArgs e) { }
    protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = Text;
        base.OnRenderItemText(e);
    }
    protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(Edge);
        e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width-1, e.ToolStrip.Height-1);
    }

    protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected && !e.Item.Pressed) return;
        using var fill = new SolidBrush(Active);
        int d = (int)Math.Round(e.Graphics.DpiX / 96 * 5);
        var box = new Rectangle(1, 1, e.Item.Width - 2, e.Item.Height - 2);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.FillRoundedRectangle(fill, box, new System.Drawing.Size(d,d));
    }

    protected override void OnRenderItemCheck(Forms.ToolStripItemImageRenderEventArgs e)
    {
        float s = e.Graphics.DpiX / 96, x = e.ImageRectangle.Left + e.ImageRectangle.Width / 2f, y = e.Item.Height / 2f;
        using var pen = new Pen(_dark ? Color.FromArgb(118,212,255) : Color.FromArgb(0,92,171), 1.9f*s)
            { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.DrawLines(pen, new PointF[] { new(x-5*s,y), new(x-1.6f*s,y+3.6f*s), new(x+5*s,y-4*s) });
    }

    protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
    {
        using var pen = new Pen(Edge);
        e.Graphics.DrawLine(pen, 5, e.Item.Height/2, e.Item.Width-5, e.Item.Height/2);
    }

    protected override void OnRenderArrow(Forms.ToolStripArrowRenderEventArgs e)
    {
        var r = e.ArrowRectangle;
        float x = r.Left + r.Width/2f, y = r.Top + r.Height/2f;
        float d = e.Graphics.DpiX/96 * 3.8f;
        using var pen = new Pen(Text, 1.35f * e.Graphics.DpiX/96);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.DrawLines(pen, new PointF[] { new(x-d/2,y-d), new(x+d/2,y), new(x-d/2,y+d) });
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
