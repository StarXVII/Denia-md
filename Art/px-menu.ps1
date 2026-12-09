Add-Type -AssemblyName System.Drawing
$t=[System.Drawing.Bitmap]::FromFile("C:\Users\TheStar\.qoder\tmp\C--Users-TheStar-Documents-Qoder-2026-12-08-bed74c2f\images\bed74c2f-4bd0-4eca-aaf3-894e2dca0526\ea9a9545-6e1f-4009-abb4-dbc9a45ebc14.png")
foreach($pt in @(@(100,150),@(140,20),@(60,200),@(150,132),@(52,150),@(220,150),@(100,340),@(52,360),@(140,428))){
  $p=$t.GetPixel($pt[0],$pt[1]); Write-Output ("$($pt[0]),$($pt[1]) = $($p.R),$($p.G),$($p.B)")
}
$t.Dispose()
