# Build the bundled artwork once. No image generation runs inside Lyra.
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

public static class LyraArtwork
{
    static Color Hex(string value) { return ColorTranslator.FromHtml("#"+value); }
    static double Peak(double d) { return Math.Exp(-d*d); }
    static int Clamp(double x) { return Math.Max(0,Math.Min(255,(int)x)); }

    public static void Record(string path)
    {
        const int n = 720;
        using (var image = new Bitmap(n,n))
        {
            var pixels = new int[n*n];
            var random = new Random(927);
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                double u = x + .5 - n*.5, v = y + .5 - n*.5;
                double r = Math.Sqrt(u*u + v*v), angle = Math.Atan2(v,u);
                if (r > 359.5) continue;
                double groove = .5 + .5*Math.Cos(r*2.3 + angle);
                double t = r / 360;
                double shine = Peak(Math.Sin(angle - .62)*2.85) + .38*Peak(Math.Cos(angle - .76)*4);
                double band = (r > 251 && r < 254 || r > 285 && r < 288 || r > 317 && r < 320 || r > 341) ? .3 : 1;
                double color = 12 + (groove*10 + 5*random.NextDouble())*band + 4*Math.Sin(r*.15)
                             + shine*(17 + (17+20*groove)*band) + 32*Peak((r-347)/1.1)
                             + 48*Peak((r-355)/1.6) + 58*Peak((r-227)/1.5);
                pixels[y*n+x] = Color.FromArgb(255,Clamp(color*.93),Clamp(color),Clamp(color*1.06+3)).ToArgb();
            }
            var block = image.LockBits(new Rectangle(0,0,n,n),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
            Marshal.Copy(pixels,0,block.Scan0,pixels.Length);
            image.UnlockBits(block);
            image.Save(path,ImageFormat.Png);
        }
    }

    public static void Cover(string path)
    {
        const int n=512;
        using(var image = new Bitmap(n,n))
        using(var g = Graphics.FromImage(image))
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var sky = new LinearGradientBrush(new Rectangle(0,0,n,360), Hex("062333"),Hex("96DDC5"),82f);
            sky.InterpolationColors = new ColorBlend { Colors=new[]{Hex("061828"),Hex("126263"),Hex("80D6B6"),Hex("FDE1B0")},
                Positions=new[]{0f,.39f,.78f,1f} };
            g.FillRectangle(sky,0,0,n,360);
            var random=new Random(510);
            for(int i=0;i<108;i++)
            {
                float s=(float)(.5+random.NextDouble()*2.4);
                using(var ink=new SolidBrush(Color.FromArgb(random.Next(70,245),Color.White)))
                    g.FillEllipse(ink,random.Next(n),random.Next(260),s,s);
            }
            for(int i=0;i<64;i++)
            using(var ink=new SolidBrush(Color.FromArgb(3,Hex("FFE6B8"))))
                g.FillEllipse(ink,222-i*2,135-i*2,137+i*4,137+i*4);
            g.FillEllipse(new SolidBrush(Hex("FFF1CB")),222,135,137,137);
            string[] rocks={"76A997","448D86","246963","11434E","092737","041724"};
            for(int k=0;k<rocks.Length;k++)
            {
                var points=new PointF[n+2];
                for(int i=0;i<n;i++)
                {
                    double x=i+k*141;
                    double height=239+k*41+Math.Sin(x*.014)*37+Math.Cos(x*.044)*12+
                      Math.Cos(x*.092)*3.5+Math.Sin(x*.22)*2+random.NextDouble()*3;
                    points[i]=new PointF(i,(float)height);
                }
                points[n]=new PointF(n,n);
                points[n+1]=new PointF(0,n);
                using(var ink=new SolidBrush(Hex(rocks[k]))) g.FillPolygon(ink,points);
            }
            image.Save(path,ImageFormat.Png);
        }
    }

    public static byte[] Icon(int size)
    {
        using(var image=new Bitmap(size,size))
        using(var g=Graphics.FromImage(image))
        using(var ms=new MemoryStream())
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.ScaleTransform(size/256f,size/256f);
            var shape=new GraphicsPath();
            shape.AddArc(5,5,120,120,180,90);
            shape.AddArc(131,5,120,120,270,90);
            shape.AddArc(131,131,120,120,0,90);
            shape.AddArc(5,131,120,120,90,90);
            shape.CloseFigure();
            var fill=new LinearGradientBrush(new Rectangle(0,0,256,256), Hex("61E1BE"),Hex("03101D"),62f);
            fill.InterpolationColors=new ColorBlend {Colors=new[]{Hex("88F8D8"),Hex("128F83"),Hex("034349"),Hex("051D30")},Positions=new[]{0f,.32f,.76f,1f}};
            g.FillPath(fill,shape);
            g.DrawPath(new Pen(Color.FromArgb(168,Color.White),3f),shape);
            var l=new GraphicsPath();
            l.AddLine(89,63,89,184);
            l.AddBezier(89,184,89,190,91,192,97,192);
            l.AddLine(97,192,178,192);
            g.DrawPath(new Pen(Color.FromArgb(68,Color.Black),39f){LineJoin=LineJoin.Round},l);
            g.DrawPath(new Pen(Hex("F0FFF9"),32f){LineJoin=LineJoin.Round},l);
            g.FillPolygon(Brushes.White,new[]{new Point(164,52),new Point(170,76),new Point(193,84),new Point(170,91),
                new Point(164,115),new Point(157,91),new Point(134,84),new Point(157,76)});
            image.Save(ms,ImageFormat.Png);
            return ms.ToArray();
        }
    }

    public static void Build(string directory)
    {
        Record(Path.Combine(directory,"Vinyl.png"));
        Cover(Path.Combine(directory,"Dawn.png"));
        using(var file=new BinaryWriter(File.Create(Path.Combine(directory,"Lyra.ico"))))
        {
            int[] sizes={16,24,32,48,64,128,256};
            file.Write((short)0); file.Write((short)1); file.Write((short)sizes.Length);
            int offset=6+16*sizes.Length;
            var images=new byte[sizes.Length][];
            for(int i=0;i<sizes.Length;i++)
            {
                var data=Icon(sizes[i]); images[i]=data;
                file.Write((byte)sizes[i]); file.Write((byte)sizes[i]);
                file.Write((short)0); file.Write((short)1); file.Write((short)32);
                file.Write(data.Length); file.Write(offset); offset+=data.Length;
            }
            foreach(var data in images) file.Write(data);
        }
    }
}
'@
[LyraArtwork]::Build($PSScriptRoot)
