# Generate the settings material swatch offline. No runtime drawing or screen capture.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class Silk
{
    static double Glow(double t) { return Math.Exp(-t*t); }
    static int Byte(double x) { return (int)Math.Max(0, Math.Min(255, x)); }

    public static void Draw(string path)
    {
        const int n = 720;
        var pixels = new int[n*n];
        var noise = new Random(37);
        for (int row=0; row<n; row++)
        for (int col=0; col<n; col++)
        {
            double x = (col+.5)/n, y = (row+.5)/n;
            double u = x + .18*Math.Sin(y*5.4+.4);
            double light = .04 + .5*Glow((u-.84)/.45)*Glow((y-.28)/.5);
            double silver = 0;
            for (int i=0; i<6; i++)
            {
                double edge = .24+.15*i-.36*x + (.11+.015*i)*Math.Sin(4.3*x+i*.8-.8)
                    + .085*Math.Cos(6.1*x-1.2-i*.36);
                double d = (y-edge)/(.08+.065*(1+Math.Cos(4*x+.8*i)));
                double power = (.32+.68*Glow((x-.96+.19*(i%3))/.34)+.27*Math.Cos(6*x+i));
                double ribbon = .9*Glow(d+.62) + .37*Glow((d+.18)/.27);
                double strand = Math.Sin(d*168+Math.Sin(d*22)*3);
                double mask = Math.Min(1, Math.Max(0, .5+d*160));
                light = (light + power*(ribbon+.018*strand*Glow(d)))*(1-.955*mask);
                silver = (silver + power*(.9*Glow(d/.027)+.32*Glow((d+.075)/.13)))*(1-.88*mask);
            }
            double shade = 1-.58*Glow((y-1)/.21)-.48*Glow(y/.21);
            double grain = (noise.NextDouble()-.5)*(6+7*light);
            double baseTone = 8+grain+silver*shade*145;
            double value = Math.Pow(light*shade,1.5)/(1+.42*light*light);
            pixels[row*n+col] = Color.FromArgb(Byte(baseTone+value*26),Byte(baseTone+4+value*152),
                Byte(baseTone+6+value*121+15*Glow((x-.94)/.4))).ToArgb();
        }
        using (var image = new Bitmap(n,n,PixelFormat.Format32bppRgb))
        {
            var block = image.LockBits(new Rectangle(0,0,n,n),ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
            Marshal.Copy(pixels,0,block.Scan0,pixels.Length);
            image.UnlockBits(block);
            image.Save(path,ImageFormat.Png);
        }
    }
}
'@
[Silk]::Draw((Join-Path $PSScriptRoot 'Silk.png'))
