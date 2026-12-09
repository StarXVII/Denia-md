$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
$jobs = @(
    @('shot-v26-menu.png', 'crop-v26-menu.png', 420, 340),
    @('shot-v26-read.png', 'crop-v26-bar.png', 700, 60)
)
foreach ($j in $jobs) {
    $b = [System.Drawing.Bitmap]::FromFile((Join-Path 'D:\clone\Denia-md\Art' $j[0]))
    $r = New-Object System.Drawing.Rectangle 0, 0, $j[2], $j[3]
    $c = $b.Clone($r, $b.PixelFormat)
    $c.Save((Join-Path 'D:\clone\Denia-md\Art' $j[1]))
    $b.Dispose(); $c.Dispose()
}
Write-Host ok