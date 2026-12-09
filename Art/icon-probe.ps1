Add-Type -AssemblyName System.Drawing
$codes = @('E8B7','E838','ED25','E8DA','EC50','E74E','E792','E78C','E72C','E7A7','E7A6','E721','E8A0','E89F','E790','E946','E77B','F3B1','EA99','E711','E8BB','E72B','E7E8','E896')
$cell=96; $cols=8; $rows=[Math]::Ceiling($codes.Count/$cols)
$bmp=New-Object System.Drawing.Bitmap ($cols*$cell),($rows*$cell)
$g=[System.Drawing.Graphics]::FromImage($bmp)
$g.Clear([System.Drawing.Color]::FromArgb(255,40,40,46))
$g.TextRenderingHint=[System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$gf=New-Object System.Drawing.Font('Segoe MDL2 Assets',40,[System.Drawing.FontStyle]::Regular,[System.Drawing.GraphicsUnit]::Pixel)
$lf=New-Object System.Drawing.Font('Consolas',12)
$sf=New-Object System.Drawing.StringFormat
$sf.Alignment=[System.Drawing.StringAlignment]::Center
$sf.LineAlignment=[System.Drawing.StringAlignment]::Center
$wb=New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
$lb=New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255,255,220,120))
for($i=0;$i -lt $codes.Count;$i++){
  $x=($i%$cols)*$cell; $y=[Math]::Floor($i/$cols)*$cell
  $ch=[char]::ConvertFromUtf32([Convert]::ToInt32($codes[$i],16))
  $g.DrawString($ch,$gf,$wb,(New-Object System.Drawing.RectangleF $x,$y,$cell,($cell-18)),$sf)
  $g.DrawString($codes[$i],$lf,$lb,(New-Object System.Drawing.RectangleF $x,($y+$cell-18),$cell,18),$sf)
}
$g.Dispose()
$bmp.Save('D:\clone\Denia-md\Art\icon-probe.png')
$bmp.Dispose()
Write-Output ok
