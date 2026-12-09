$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$code = @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

public static class SbProc
{
    public static void Run(string srcPath, string dstPath, int sx, int sy, int sw, int sh, int dw, int dh)
    {
        using (var src = new Bitmap(srcPath))
        using (var dst = new Bitmap(dw, dh, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(dst))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new RectangleF(0, 0, dw, dh),
                    new RectangleF(sx, sy, sw, sh), GraphicsUnit.Pixel);
            }
            dst.Save(dstPath, ImageFormat.Png);
        }
    }
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies @("System.Drawing.dll")

$src = 'D:\clone\Denia-md\Logs\scrollbar_assets'
$dst = 'D:\clone\Denia-md\Assets\_Project\Resources\UI'

# track: bbox(2,2)-(76,1178) -> 10x64 ; thumb: bbox(2,4)-(65,966) -> 8x64 ; divider: line x3..10 -> 2x64
[SbProc]::Run((Join-Path $src 'scrollbar_track.png'),   (Join-Path $dst 'scrollbar_track.png'),   2, 2, 75, 1177, 10, 64)
[SbProc]::Run((Join-Path $src 'scrollbar_thumb.png'),   (Join-Path $dst 'scrollbar_thumb.png'),   2, 4, 64, 963,  8, 64)
[SbProc]::Run((Join-Path $src 'scrollbar_divider.png'), (Join-Path $dst 'scrollbar_divider.png'), 3, 4, 8,  1175, 2, 64)
Write-Host ok