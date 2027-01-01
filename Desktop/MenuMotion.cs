using System.Diagnostics;

namespace Lyra;

internal static class MenuMotion
{
    // Keep WinForms in charge of all font metrics, padding, arrows and checks.
    public static void Attach(Forms.ToolStripDropDown menu)
    {
        menu.RenderMode = Forms.ToolStripRenderMode.System;
        menu.AutoSize = true;
        var fade = new Forms.Timer { Interval = 15 };
        var clock = new Stopwatch();
        menu.Opening += (_, _) =>
        {
            fade.Stop();
            menu.Opacity = Forms.SystemInformation.IsMenuAnimationEnabled &&
                !Forms.SystemInformation.HighContrast && Motion.Enabled ? .42 : 1;
        };
        menu.Opened += (_, _) =>
        {
            if (menu.Opacity >= 1) return;
            clock.Restart();
            fade.Start();
        };
        fade.Tick += (_, _) =>
        {
            double progress = Math.Min(1, clock.Elapsed.TotalMilliseconds / 145);
            menu.Opacity = 1 - .58 * Math.Pow(1 - progress, 3);
            if (progress >= 1) fade.Stop();
        };
        menu.Closed += (_, _) => fade.Stop();
        menu.Disposed += (_, _) => fade.Dispose();
        foreach (Forms.ToolStripItem row in menu.Items)
            if (row is Forms.ToolStripMenuItem item && item.HasDropDownItems) Attach(item.DropDown);
    }
}
