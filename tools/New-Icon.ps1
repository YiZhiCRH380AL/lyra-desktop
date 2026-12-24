# Build the Windows icon from a single scalable drawing with System.Drawing.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$sizes = @(16,20,24,32,40,48,64,96,128,256)
$assets = Join-Path (Split-Path $PSScriptRoot -Parent) 'Assets'
New-Item -Path $assets -ItemType Directory -Force | Out-Null
function New-LyraGradient([string]$from, [string]$to, [float]$angle) {
    return [Drawing.Drawing2D.LinearGradientBrush]::new(
        [Drawing.RectangleF]::new(0,0,256,256),
        [Drawing.ColorTranslator]::FromHtml($from),
        [Drawing.ColorTranslator]::FromHtml($to), $angle)
}
$icon = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $assets 'Lyra.ico')))
try {
    $icon.Write([uint16]0)
    $icon.Write([uint16]1)
    $icon.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    foreach ($size in $sizes) {
        $surface = [Drawing.Bitmap]::new(512,512)
        $canvas = [Drawing.Graphics]::FromImage($surface)
        $canvas.ScaleTransform(2,2)
        $canvas.SmoothingMode = 'AntiAlias'
        $canvas.Clear([Drawing.Color]::Transparent)
        $tile = [Drawing.Drawing2D.GraphicsPath]::new()
        $tile.AddArc(6,6,114,114,180,90)
        $tile.AddArc(136,6,114,114,270,90)
        $tile.AddArc(136,136,114,114,0,90)
        $tile.AddArc(6,136,114,114,90,90)
        $tile.CloseFigure()
        $jade = New-LyraGradient '#16765A' '#020D0C' 64
        $rim = [Drawing.Pen]::new((New-LyraGradient '#94EDC6' '#134337' 60),3)
        $canvas.FillPath($jade,$tile)
        $canvas.DrawPath($rim,$tile)
        $glyph = [Drawing.Drawing2D.GraphicsPath]::new()
        $glyph.AddLine(61,58,133,58)
        $glyph.AddLine(133,58,133,67)
        $glyph.AddBezier(133,67,116,68,110,71,110,85)
        $glyph.AddLine(110,85,110,174)
        $glyph.AddBezier(110,174,110,184,113,186,131,186)
        $glyph.AddBezier(131,186,166,186,177,176,185,148)
        $glyph.AddLine(185,148,195,148)
        $glyph.AddLine(195,148,190,199)
        $glyph.AddLine(190,199,61,199)
        $glyph.AddLine(61,199,61,190)
        $glyph.AddBezier(61,190,76,189,81,187,81,173)
        $glyph.AddLine(81,173,81,85)
        $glyph.AddBezier(81,85,81,71,78,69,61,67)
        $glyph.CloseFigure()
        $letter = New-LyraGradient '#FFFFFF' '#ABF5CF' 80
        $canvas.FillPath($letter,$glyph)
        $star = [Drawing.Drawing2D.GraphicsPath]::new()
        $star.AddBezier(167,62,170,86,174,91,194,94)
        $star.AddBezier(194,94,174,97,170,102,167,126)
        $star.AddBezier(167,126,164,102,160,97,140,94)
        $star.AddBezier(140,94,160,91,164,86,167,62)
        $canvas.FillPath($letter,$star)
        $small = [Drawing.Bitmap]::new($size,$size)
        $down = [Drawing.Graphics]::FromImage($small)
        $down.InterpolationMode = 'HighQualityBicubic'
        $down.PixelOffsetMode = 'HighQuality'
        $down.DrawImage($surface,0,0,$size,$size)
        $stream = [IO.MemoryStream]::new()
        $small.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
        $bytes = $stream.ToArray()
        $icon.Write([byte]($size % 256))
        $icon.Write([byte]($size % 256))
        $icon.Write([uint16]0)
        $icon.Write([uint16]1)
        $icon.Write([uint16]32)
        $icon.Write([int]$bytes.Length)
        $icon.Write([int]$offset)
        $position = $icon.BaseStream.Position
        $icon.BaseStream.Position = $offset
        $icon.Write($bytes)
        $icon.BaseStream.Position = $position
        $offset += $bytes.Length
        foreach ($resource in @($down,$small,$stream,$canvas,$surface,$letter,$star,$glyph,$rim,$jade,$tile)) {
            $resource.Dispose()
        }
    }
} finally {
    $icon.Dispose()
}
