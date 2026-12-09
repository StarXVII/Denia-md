$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
$names = @('open','save','saveas','reload','exit','undo','redo','search','pane','pane2','skin','info')
$sheet = New-Object System.Drawing.Bitmap (12*70), 140
$g = [System.Drawing.Graphics]::FromImage($sheet)
$g.Clear([System.Drawing.Color]::FromArgb(255,244,230,240))
$g.InterpolationMode = 'HighQualityBicubic'
$i = 0
foreach ($n in $names) {
    $p = Join-Path "D:\clone\Denia-md\Assets\Resources\menu-icons" "$n.png"
    $b = [System.Drawing.Bitmap]::FromFile($p)
    $g.DrawImage($b, ($i*70+3), 10, 64, 64)
    $g.DrawImage($b, ($i*70+25), 90, 18, 18)
    $b.Dispose()
    $i++
}
$g.Dispose()
$sheet.Save('D:\clone\Denia-md\Art\icon-sheet.png')
$sheet.Dispose()
Write-Host done