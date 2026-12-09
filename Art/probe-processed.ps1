$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
$dir = 'D:\clone\Denia-md\Assets\_Project\Resources\UI'
foreach ($n in @('scrollbar_track', 'scrollbar_thumb', 'scrollbar_divider')) {
    $b = [System.Drawing.Bitmap]::FromFile((Join-Path $dir "$n.png"))
    $p = $b.GetPixel([int]($b.Width / 2), [int]($b.Height / 2))
    Write-Host ("{0} {1}x{2} center #{3:X2}{4:X2}{5:X2} a={6}" -f $n, $b.Width, $b.Height, $p.R, $p.G, $p.B, $p.A)
    $b.Dispose()
}