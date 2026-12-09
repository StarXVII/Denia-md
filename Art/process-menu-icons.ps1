$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$code = @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

public static class IconProc
{
    static double Lum(byte[] p, int i)
    {
        return 0.299 * p[i + 2] + 0.587 * p[i + 1] + 0.114 * p[i];
    }

    public static void Run(string srcPath, string dstPath)
    {
        using (var src = new Bitmap(srcPath))
        {
            int w = src.Width, h = src.Height;
            var rect = new Rectangle(0, 0, w, h);
            var sd = src.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int stride = Math.Abs(sd.Stride);
            var px = new byte[stride * h];
            System.Runtime.InteropServices.Marshal.Copy(sd.Scan0, px, 0, px.Length);
            src.UnlockBits(sd);

            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (Lum(px, y * stride + x * 4) < 150)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            if (maxX < 0) { minX = 0; minY = 0; maxX = w - 1; maxY = h - 1; }

            int cw = maxX - minX + 1, ch = maxY - minY + 1;
            int side = Math.Max(cw, ch);
            int margin = (int)(side * 0.07);
            int box = side + margin * 2;

            using (var mid = new Bitmap(64, 64, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(mid))
                {
                    g.Clear(Color.White);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    float scale = 64f / box;
                    float dw = cw * scale, dh = ch * scale;
                    float dx = (64 - dw) / 2f, dy = (64 - dh) / 2f;
                    g.DrawImage(src, new RectangleF(dx, dy, dw, dh),
                        new RectangleF(minX, minY, cw, ch), GraphicsUnit.Pixel);
                }

                var r64 = new Rectangle(0, 0, 64, 64);
                var md = mid.LockBits(r64, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                var mp = new byte[Math.Abs(md.Stride) * 64];
                System.Runtime.InteropServices.Marshal.Copy(md.Scan0, mp, 0, mp.Length);
                mid.UnlockBits(md);

                var alpha = new byte[64 * 64];
                for (int i = 0; i < 64 * 64; i++)
                {
                    double l = Lum(mp, i * 4);
                    double a = (245 - l) / 160.0;
                    if (a < 0) a = 0;
                    if (a > 1) a = 1;
                    alpha[i] = (byte)(a * 255);
                }

                var fat = new byte[64 * 64];
                for (int y = 0; y < 64; y++)
                    for (int x = 0; x < 64; x++)
                    {
                        byte m = 0;
                        for (int oy = -1; oy <= 1; oy++)
                            for (int ox = -1; ox <= 1; ox++)
                            {
                                int nx = x + ox, ny = y + oy;
                                if (nx < 0 || ny < 0 || nx >= 64 || ny >= 64) continue;
                                byte v = alpha[ny * 64 + nx];
                                if (v > m) m = v;
                            }
                        fat[y * 64 + x] = m;
                    }

                using (var outBmp = new Bitmap(64, 64, PixelFormat.Format32bppArgb))
                {
                    var od = outBmp.LockBits(r64, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                    var op = new byte[Math.Abs(od.Stride) * 64];
                    for (int i = 0; i < 64 * 64; i++)
                    {
                        op[i * 4 + 0] = 255;
                        op[i * 4 + 1] = 255;
                        op[i * 4 + 2] = 255;
                        op[i * 4 + 3] = fat[i];
                    }
                    System.Runtime.InteropServices.Marshal.Copy(op, 0, od.Scan0, op.Length);
                    outBmp.UnlockBits(od);
                    outBmp.Save(dstPath, ImageFormat.Png);
                }
            }
        }
    }
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies @("System.Drawing.dll")

$src = "C:\Users\TheStar\Documents\Qoder\2026-12-09\7ee46c6d\vibe_images"
$dst = "D:\clone\Denia-md\Assets\Resources\menu-icons"

$map = [ordered]@{
    "open"   = "icon-open-bold_*.png"
    "save"   = "b-save_*.png"
    "saveas" = "b-saveas_*.png"
    "reload" = "b-reload_*.png"
    "exit"   = "b-exit_*.png"
    "undo"   = "c-undo_*.png"
    "redo"   = "c-redo_*.png"
    "search" = "b-search_*.png"
    "pane"   = "b-pane_*.png"
    "pane2"  = "c-pane2_*.png"
    "skin"   = "b-skin_*.png"
    "info"   = "c-info_*.png"
}

foreach ($k in $map.Keys) {
    $f = Get-ChildItem -Path $src -Filter $map[$k] | Select-Object -First 1
    if (-not $f) { Write-Host "MISSING $k"; continue }
    [IconProc]::Run($f.FullName, (Join-Path $dst "$k.png"))
    Write-Host "ok $k"
}