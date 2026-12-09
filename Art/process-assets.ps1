# 素材处理：贴纸抠图 / 横幅裁剪 / 背景缩放 / 头像缩放
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

public static class AssetProc
{
    // 从四边泛洪填充抠掉纯色背景（白描边会挡住填充，角色内部不受影响）
    public static Bitmap KeyBackground(Bitmap src, double hard, double soft)
    {
        int w = src.Width, h = src.Height;
        var dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var rect = new Rectangle(0, 0, w, h);
        var sd = src.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var dd = dst.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        int bytes = Math.Abs(sd.Stride) * h;
        var px = new byte[bytes];
        System.Runtime.InteropServices.Marshal.Copy(sd.Scan0, px, 0, bytes);
        src.UnlockBits(sd);

        // 背景色取四角平均
        double br = 0, bg = 0, bb = 0;
        int[] corners = { 0, (w - 1) * 4, (h - 1) * sd.Stride, (h - 1) * sd.Stride + (w - 1) * 4 };
        foreach (int c in corners) { bb += px[c]; bg += px[c + 1]; br += px[c + 2]; }
        br /= 4; bg /= 4; bb /= 4;

        var removed = new bool[w * h];
        var queue = new Queue<int>();
        for (int x = 0; x < w; x++) { queue.Enqueue(x); queue.Enqueue((h - 1) * w + x); }
        for (int y = 0; y < h; y++) { queue.Enqueue(y * w); queue.Enqueue(y * w + w - 1); }

        Func<int, double> dist = i =>
        {
            double dr = px[i + 2] - br, dg = px[i + 1] - bg, db = px[i] - bb;
            return Math.Sqrt(dr * dr + dg * dg + db * db);
        };

        while (queue.Count > 0)
        {
            int p = queue.Dequeue();
            if (removed[p]) continue;
            int stride = p * 4;
            if (dist(stride) > soft) continue;
            removed[p] = true;
            int x = p % w, y = p / w;
            if (x > 0) queue.Enqueue(p - 1);
            if (x < w - 1) queue.Enqueue(p + 1);
            if (y > 0) queue.Enqueue(p - w);
            if (y < h - 1) queue.Enqueue(p + w);
        }

        for (int p = 0; p < w * h; p++)
        {
            int i = p * 4;
            if (removed[p]) { px[i + 3] = 0; continue; }
            // 发丝圈内的封闭背景口袋：与背景色几乎一致的像素直接抠掉
            if (dist(i) < hard - 10) { px[i + 3] = 0; continue; }
            // 与已抠区域相邻的边缘像素做羽化
            int x = p % w, y = p / w;
            bool edge = (x > 0 && removed[p - 1]) || (x < w - 1 && removed[p + 1]) ||
                        (y > 0 && removed[p - w]) || (y < h - 1 && removed[p + w]);
            if (edge)
            {
                double d = dist(i);
                if (d < soft) px[i + 3] = (byte)Math.Min(255, Math.Max(0, (d - hard) / (soft - hard) * 255.0));
            }
        }

        System.Runtime.InteropServices.Marshal.Copy(px, 0, dd.Scan0, bytes);
        dst.UnlockBits(dd);
        return dst;
    }

    public static Rectangle ContentBounds(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        var rect = new Rectangle(0, 0, w, h);
        var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int bytes = Math.Abs(data.Stride) * h;
        var px = new byte[bytes];
        System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, bytes);
        bmp.UnlockBits(data);
        int minX = w, minY = h, maxX = 0, maxY = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (px[y * data.Stride + x * 4 + 3] > 8)
                {
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                }
        if (maxX < minX) return new Rectangle(0, 0, w, h);
        return Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
    }

    public static Bitmap Resize(Bitmap src, int w, int h)
    {
        var dst = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dst))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
            g.DrawImage(src, new Rectangle(0, 0, w, h));
        }
        return dst;
    }

    public static Bitmap Crop(Bitmap src, Rectangle r)
    {
        var dst = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dst))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(src, new Rectangle(0, 0, r.Width, r.Height), r, GraphicsUnit.Pixel);
        }
        return dst;
    }

    public static void SaveJpeg(Bitmap bmp, string path, long quality)
    {
        var codec = ImageCodecInfo.GetImageEncoders();
        ImageCodecInfo jpg = null;
        foreach (var c in codec) if (c.MimeType == "image/jpeg") jpg = c;
        var ep = new EncoderParameters(1);
        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
        bmp.Save(path, jpg, ep);
    }
}
"@ -ReferencedAssemblies System.Drawing

$gen = "C:\Users\TheStar\Documents\Qoder\2026-12-08\bed74c2f\vibe_images"
$orig = "C:\Users\TheStar\.qoder\tmp\C--Users-TheStar-Documents-Qoder-2026-12-08-bed74c2f\images\bed74c2f-4bd0-4eca-aaf3-894e2dca0526\7b406fd3-f349-4007-bd3d-64c963c23a3a.jpg"
$skins = "D:\clone\Denia-md\Assets\_Project\Resources\Skins"
$art = "D:\clone\Denia-md\Art"

# 保留生成原稿
Copy-Item "$gen\denia-chibi-sticker_1796727045600_729f12d9.png" "$art\chibi-sticker-source.png" -Force
Copy-Item "$gen\denia-hero-banner_1796727087035_f7d578cd.png" "$art\hero-banner-source.png" -Force
Copy-Item "$gen\denia-chibi-avatar_1796727112929_aab3a9d2.png" "$art\chibi-avatar-source.png" -Force

# 1) 贴纸：抠掉品红背景 → 裁边 → 缩到高 512
$stickerSrc = [System.Drawing.Bitmap]::FromFile("$gen\denia-chibi-sticker_1796727045600_729f12d9.png")
$keyed = [AssetProc]::KeyBackground($stickerSrc, 60, 110)
$stickerSrc.Dispose()
$bounds = [AssetProc]::ContentBounds($keyed)
$pad = 6
$bounds = [System.Drawing.Rectangle]::FromLTRB(
    [Math]::Max(0, $bounds.Left - $pad), [Math]::Max(0, $bounds.Top - $pad),
    [Math]::Min($keyed.Width, $bounds.Right + $pad), [Math]::Min($keyed.Height, $bounds.Bottom + $pad))
$cropped = [AssetProc]::Crop($keyed, $bounds)
$keyed.Dispose()
$nh = 512; $nw = [int][Math]::Round($cropped.Width * 512.0 / $cropped.Height)
$sticker = [AssetProc]::Resize($cropped, $nw, $nh)
$cropped.Dispose()
$sticker.Save("$skins\sticker.png", [System.Drawing.Imaging.ImageFormat]::Png)
$sticker.Dispose()
Write-Host "sticker.png ${nw}x${nh}"

# 2) 横幅：裁成 2.8:1（保留上方星系，底部书本出血）
$heroSrc = [System.Drawing.Bitmap]::FromFile("$gen\denia-hero-banner_1796727087035_f7d578cd.png")
$heroCrop = [AssetProc]::Crop($heroSrc, (New-Object System.Drawing.Rectangle(0, 20, 2560, 914)))
$heroSrc.Dispose()
[AssetProc]::SaveJpeg($heroCrop, "$skins\hero.jpg", 92)
$heroCrop.Dispose()
Write-Host "hero.jpg 2560x914"

# 3) 窗体背景：原图缩到 2560x1536
$bgSrc = [System.Drawing.Bitmap]::FromFile($orig)
$bg = [AssetProc]::Resize($bgSrc, 2560, 1536)
$bgSrc.Dispose()
[AssetProc]::SaveJpeg($bg, "$skins\window.jpg", 90)
$bg.Dispose()
Write-Host "window.jpg 2560x1536"

# 4) 头像：缩到 256x256
$avSrc = [System.Drawing.Bitmap]::FromFile("$gen\denia-chibi-avatar_1796727112929_aab3a9d2.png")
$av = [AssetProc]::Resize($avSrc, 256, 256)
$avSrc.Dispose()
$av.Save("$skins\avatar.png", [System.Drawing.Imaging.ImageFormat]::Png)
$av.Dispose()
Write-Host "avatar.png 256x256"

# 5) 旧素材移出 Assets（备份，不删除）
New-Item -ItemType Directory -Force -Path "$art\legacy" | Out-Null
foreach ($f in @("sidebar.jpg", "sidebar.jpg.meta", "sticker.jpg", "sticker.jpg.meta")) {
    if (Test-Path "$skins\$f") { Move-Item "$skins\$f" "$art\legacy\$f" -Force }
}
Write-Host "done"