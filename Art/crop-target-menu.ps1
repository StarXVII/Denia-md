Add-Type -AssemblyName System.Drawing
$s=[System.Drawing.Bitmap]::FromFile("C:\Users\TheStar\.qoder\tmp\C--Users-TheStar-Documents-Qoder-2026-12-08-bed74c2f\images\bed74c2f-4bd0-4eca-aaf3-894e2dca0526\1af3c3e9-3852-4295-ad6a-40ef783debc7.jpg")
$r=New-Object System.Drawing.Rectangle 0,0,800,220
$d=New-Object System.Drawing.Bitmap 450,124
$g=[System.Drawing.Graphics]::FromImage($d)
$g.InterpolationMode=[System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$g.PixelOffsetMode=[System.Drawing.Drawing2D.PixelOffsetMode]::Half
$g.DrawImage($s,(New-Object System.Drawing.Rectangle 0,0,450,124),$r,[System.Drawing.GraphicsUnit]::Pixel)
$g.Dispose(); $d.Save("D:\clone\Denia-md\Art\crop-target-menubar.png"); $d.Dispose(); $s.Dispose()
Write-Output ok
