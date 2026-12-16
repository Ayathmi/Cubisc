# Rebuild UGUI's original monochrome icon masks and nine-slice primitives on Windows.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$out=Join-Path $PSScriptRoot '../Runtime/Resources/CubiscUI'
[void][IO.Directory]::CreateDirectory($out)
function New-Mask([string]$name,[scriptblock]$draw,[int]$size=72) {
    $b=[Drawing.Bitmap]::new($size,$size)
    $g=[Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode='AntiAlias'
    $g.ScaleTransform($size/24.0,$size/24.0)
    $pen=[Drawing.Pen]::new([Drawing.Color]::White,[single]1.7)
    $pen.StartCap=$pen.EndCap='Round'
    $pen.LineJoin='Round'
    $white=[Drawing.Brushes]::White
    & $draw
    $b.Save((Join-Path $out "$name.png"),[Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose();$pen.Dispose();$b.Dispose()
}
function Draw-Line([single[]]$xy){
    for($i=2;$i -lt $xy.Length;$i+=2){$g.DrawLine($pen,$xy[$i-2],$xy[$i-1],$xy[$i],$xy[$i+1])}
}
New-Mask rounded {
  $g.FillRectangle($white,0,4,24,16);$g.FillRectangle($white,4,0,16,24)
  foreach($x in 0,16){foreach($y in 0,16){$g.FillEllipse($white,$x,$y,8,8)}}
} 72
New-Mask pill {$g.FillEllipse($white,0,0,24,24)}
New-Mask grid {$g.FillEllipse($white,10.8,10.8,2.4,2.4)} 24
New-Mask add { Draw-Line 12,4,12,20;Draw-Line 4,12,20,12 }
New-Mask minus { Draw-Line 5,12,19,12 }
New-Mask close {Draw-Line 5,5,19,19;Draw-Line 5,19,19,5}
New-Mask save {Draw-Line 4,3,16,3,21,8,21,21,3,21,3,3,4,3;Draw-Line 7,4,7,9,15,9,15,4;Draw-Line 7,20,7,14,17,14,17,20}
New-Mask home {Draw-Line 2,11,12,3,22,11;Draw-Line 5,10,5,21,10,21,10,14,14,14,14,21,19,21,19,10}
New-Mask graph {$g.DrawRectangle($pen,2,3,8,6);$g.DrawRectangle($pen,14,15,8,6);Draw-Line 10,6,17,6,17,15;Draw-Line 6,9,6,18,14,18}
# The application trademark is a separate full-colour bitmap.
New-Mask folders {Draw-Line 2,6,2,4,9,4,12,7,22,7,22,20,2,20,2,6;Draw-Line 2,10,22,10}
New-Mask photo {$g.DrawRectangle($pen,3,3,18,18);$g.DrawEllipse($pen,7,7,3,3);Draw-Line 3,18,9,13,12,16,17,10,21,15}
New-Mask tune {Draw-Line 3,6,9,6; Draw-Line 14,6,21,6; Draw-Line 3,17,13,17;Draw-Line 18,17,21,17;$g.DrawEllipse($pen,9,3.5,5,5);$g.DrawEllipse($pen,13,14.5,5,5)}
New-Mask movie {$g.DrawRectangle($pen,2,4,20,16);Draw-Line 2,10,22,10;Draw-Line 5,10,9,4;Draw-Line 12,10,16,4}
New-Mask play {Draw-Line 6,3,21,12,6,21,6,3}
New-Mask back {Draw-Line 14,5,7,12,14,19}
New-Mask next {Draw-Line 9,5,16,12,9,19}
New-Mask arrow {Draw-Line 3,12,21,12,14,5;Draw-Line 21,12,14,19}
New-Mask undo {Draw-Line 8,3,2,9,8,15;Draw-Line 3,9,14,9;$g.DrawArc($pen,9,9,12,12,-90,158)}
New-Mask redo {$g.TranslateTransform(24,0);$g.ScaleTransform(-1,1);Draw-Line 8,3,2,9,8,15;Draw-Line 3,9,14,9;$g.DrawArc($pen,9,9,12,12,-90,158)}
New-Mask variable {Draw-Line 7,3,5,3,5,9,2,12,5,15,5,21,7,21;Draw-Line 17,3,19,3,19,9,22,12,19,15,19,21,17,21;Draw-Line 10,10,14,14;Draw-Line 14,10,10,14}
New-Mask group {$g.DrawRectangle($pen,2,2,20,20);$g.DrawRectangle($pen,6,6,5,5);$g.DrawRectangle($pen,13,13,5,5)}
New-Mask export {Draw-Line 12,16,12,3,6,9;Draw-Line 12,3,18,9;Draw-Line 3,14,3,21,21,21,21,14}
New-Mask check {Draw-Line 3,12,10,18,21,5}
New-Mask fit {Draw-Line 3,9,3,3,9,3;Draw-Line 15,3,21,3,21,9;Draw-Line 3,15,3,21,9,21;Draw-Line 15,21,21,21,21,15}
New-Mask chat {Draw-Line 3,4,21,4,21,17,10,17,5,21,5,17,3,17,3,4; Draw-Line 7,9,17,9;Draw-Line 7,13,13,13}
New-Mask branch {Draw-Line 3,12,9,12,15,5,21,5;Draw-Line 9,12,15,19,21,19;Draw-Line 18,2,21,5,18,8;Draw-Line 18,16,21,19,18,22}
New-Mask end {$g.DrawRectangle($pen,5,5,14,14)}
New-Mask find {$g.DrawEllipse($pen,3,3,14,14);Draw-Line 15,15,21,21}
New-Mask sound {Draw-Line 3,9,7,9,12,4,12,20,7,15,3,15,3,9;$g.DrawArc($pen,10,6,8,12,-50,100);$g.DrawArc($pen,6,2,16,20,-50,100)}
New-Mask bin {Draw-Line 3,6,21,6;Draw-Line 6,7,7,21,17,21,18,7;Draw-Line 9,6,9,3,15,3,15,6}
New-Mask copy {$g.DrawRectangle($pen,8,8,13,13);Draw-Line 15,5,15,3,3,3,3,15,5,15}
New-Mask menu {foreach($x in 4,11,18){$g.FillEllipse($white,$x,11,3,3)}}

