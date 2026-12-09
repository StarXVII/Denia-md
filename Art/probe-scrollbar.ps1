$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
$dir = 'D:\clone\Denia-md\Logs\scrollbar_assets'
foreach ($n in @('scrollbar_thumb.png','scrollbar_track.png','scrollbar_divider.png','scrollbar_assembled.png')) {
    $b = [System.Drawing.Bitmap]::FromFile((Join-Path $dir $n))
    $w = $b.Width; $h = $b.Height
    $minX = $w; $minY = $h; $maxX = -1; $maxY = -1
    for ($y = 0; $y -lt $h; $y += 2) {
        for ($x = 0; $x -lt $w; $x += 1) {
            $p = $b.GetPixel($x, $y)
            if ($p.A -gt 40) {
                if ($x -lt $minX) { $minX = $x }
                if ($x -gt $maxX) { $maxX = $x }
                if ($y -lt $minY) { $minY = $y }
                if ($y -gt $maxY) { $maxY = $y }
            }
        }
    }
    $cx = [int](($minX + $maxX) / 2); $cy = [int](($minY + $maxY) / 2)
    $c = $b.GetPixel($cx, $cy)
    Write-Host ("{0} {1}x{2} bbox=({3},{4})-({5},{6}) center=#{7:X2}{8:X2}{9:X2} a={10}" -f $n, $w, $h, $minX, $minY, $maxX, $maxY, $c.R, $c.G, $c.B, $c.A)
    $b.Dispose()
}