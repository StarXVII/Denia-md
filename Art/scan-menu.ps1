Add-Type -AssemblyName System.Drawing
function RunsH($img,$y,$x0,$x1){
  $out=@(); $cur=$null; $start=$x0
  for($x=$x0;$x -lt $x1;$x++){
    $p=$img.GetPixel($x,$y)
    if($p.R -gt 240 -and $p.G -gt 240 -and $p.B -gt 240){$c='white'}
    elseif($p.R -lt 130 -and $p.G -lt 130 -and $p.B -lt 130){$c='dark'}
    elseif($p.R -gt 230 -and $p.G -lt 230 -and $p.B -gt 190){$c='pink'}
    else{$c='other'}
    if($c -ne $cur){ if($cur -ne $null){$out+=("$cur $start..$($x-1)")}; $cur=$c; $start=$x }
  }
  $out+=("$cur $start..$($x1-1)"); return ($out -join ' | ')
}
function RunsV($img,$x,$y0,$y1){
  $out=@(); $cur=$null; $start=$y0
  for($y=$y0;$y -lt $y1;$y++){
    $p=$img.GetPixel($x,$y)
    if($p.R -gt 240 -and $p.G -gt 240 -and $p.B -gt 240){$c='white'}
    elseif($p.R -lt 130 -and $p.G -lt 130 -and $p.B -lt 130){$c='dark'}
    elseif($p.R -gt 230 -and $p.G -lt 230 -and $p.B -gt 190){$c='pink'}
    else{$c='other'}
    if($c -ne $cur){ if($cur -ne $null){$out+=("$cur $start..$($y-1)")}; $cur=$c; $start=$y }
  }
  $out+=("$cur $start..$($y1-1)"); return ($out -join ' | ')
}
$t=[System.Drawing.Bitmap]::FromFile("C:\Users\TheStar\.qoder\tmp\C--Users-TheStar-Documents-Qoder-2026-12-08-bed74c2f\images\bed74c2f-4bd0-4eca-aaf3-894e2dca0526\ea9a9545-6e1f-4009-abb4-dbc9a45ebc14.png")
Write-Output ("target size $($t.Width)x$($t.Height)")
Write-Output ("T y25 : " + (RunsH $t 25 0 350))
Write-Output ("T y88 : " + (RunsH $t 88 0 200))
Write-Output ("T y150: " + (RunsH $t 150 0 300))
Write-Output ("T x140: " + (RunsV $t 140 0 463))
Write-Output ("T x42 : " + (RunsV $t 42 56 120))
$t.Dispose()
$m=[System.Drawing.Bitmap]::FromFile("D:\clone\Denia-md\Art\shot-read.png")
Write-Output ("M y22 : " + (RunsH $m 22 0 200))
Write-Output ("M x700: " + (RunsV $m 700 0 100))
Write-Output ("M x42 : " + (RunsV $m 42 40 90))
$m.Dispose()
