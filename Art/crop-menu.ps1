Add-Type -AssemblyName System.Drawing
$s=[System.Drawing.Bitmap]::FromFile("D:\clone\Denia-md\Art\shot-read.png")
$r=New-Object System.Drawing.Rectangle 0,0,360,300
$d=New-Object System.Drawing.Bitmap 720,600
$g=[System.Drawing.Graphics]::FromImage($d)
$g.InterpolationMode=[System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
$g.PixelOffsetMode=[System.Drawing.Drawing2D.PixelOffsetMode]::Half
$g.DrawImage($s,(New-Object System.Drawing.Rectangle 0,0,720,600),$r,[System.Drawing.GraphicsUnit]::Pixel)
$g.Dispose(); $d.Save("D:\clone\Denia-md\Art\crop-menu-mine.png"); $d.Dispose(); $s.Dispose()
Write-Output ok
