# Rebuild the node-template glyphs with no external assets.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$out=Join-Path $PSScriptRoot '../Runtime/Resources/CubiscUI'
function Write-Glyph([string]$name,[scriptblock]$paint) {
    $image=[Drawing.Bitmap]::new(192,192)
    $g=[Drawing.Graphics]::FromImage($image)
    $g.SmoothingMode='AntiAlias'
    $g.ScaleTransform(3,3)
    $stroke=[Drawing.Pen]::new([Drawing.Color]::White,3.4)
    $stroke.LineJoin='Round'
    $stroke.StartCap=$stroke.EndCap='Round'
    $fill=[Drawing.Brushes]::White
    & $paint
    $image.Save((Join-Path $out ($name+'.png')),[Drawing.Imaging.ImageFormat]::Png)
    $stroke.Dispose();$g.Dispose();$image.Dispose()
}
function Draw-Path([single[]]$v) {
  for($i=2;$i -lt $v.Length;$i+=2){$g.DrawLine($stroke,$v[$i-2],$v[$i-1],$v[$i],$v[$i+1])}
}
function Draw-Dot([int]$x,[int]$y){$g.FillEllipse($fill,($x-5),($y-5),10,10)}
Write-Glyph nodeEntry {
    $g.DrawArc($stroke,7,7,50,50,32,296)
    Draw-Path 26,21,43,32,26,43,26,21
    Draw-Dot 56 32
}
Write-Glyph nodeBlock {
    Draw-Path 8,13,55,13,55,44,32,44,19,55,19,44,8,44,8,13
    Draw-Path 18,24,45,24; Draw-Path 18,33,37,33
}
Write-Glyph nodeChoice {
    Draw-Dot 8 32
    Draw-Path 9,32,19,32,19,13,30,13;Draw-Path 19,32,30,32
    Draw-Path 19,32,19,51,30,51
    $g.DrawRectangle($stroke,32,7,23,12);$g.DrawRectangle($stroke,32,45,23,12)
    $g.FillRectangle($fill,30,25,28,14)
}
Write-Glyph nodeIf {
    Draw-Path 5,32,24,13,43,32,24,51,5,32;Draw-Dot 24 32
    Draw-Path 38,20,47,11,55,11; Draw-Path 38,44,47,53,55,53
    Draw-Dot 55 11; Draw-Dot 55 53
}
Write-Glyph nodeJump {
    Draw-Path 7,49,18,49,42,17,56,17;Draw-Path 48,9,56,17,48,25
    Draw-Path 7,17,17,17,23,25;Draw-Path 39,40,46,49,56,49
    Draw-Dot 8 49
}
Write-Glyph nodeEnd {
    $g.DrawEllipse($stroke,7,7,50,50)
    $g.FillRectangle($fill,22,22,20,20)
}
Write-Glyph nodeSubgraph {
    Draw-Path 6,23,6,9,20,9;Draw-Path 44,9,58,9,58,23;Draw-Path 6,41,6,55,20,55;Draw-Path 44,55,58,55,58,41
    $g.DrawRectangle($stroke,13,26,13,13);Draw-Path 26,32,33,32,33,21,46,21;Draw-Path 33,32,33,44,46,44;Draw-Dot 46 21;Draw-Dot 46 44
}
Write-Glyph fold { $g.DrawRectangle($stroke,7,11,50,42);Draw-Path 24,11,24,53;Draw-Path 43,23,34,32,43,41 }
Write-Glyph route { Draw-Dot 11 10;Draw-Dot 50 32; Draw-Dot 11 54; Draw-Path 11,10,11,54; Draw-Path 11,18,32,18,32,32,50,32 }
Write-Glyph language { $g.DrawEllipse($stroke,6,6,52,52);$g.DrawEllipse($stroke,22,6,20,52);Draw-Path 6,32,58,32;Draw-Path 12,16,52,16;Draw-Path 12,48,52,48 }
Write-Glyph pencil { Draw-Path 11,39,42,8,55,21,24,52,7,56,11,39,24,52;Draw-Path 35,15,48,28 }
# Command palette and timeline tools. The same 64-unit grid is used for every mask.
function Draw-Window { $g.DrawRectangle($stroke,6,11,52,42) }
function Draw-Mountain {
    Draw-Path 7,43,22,27,33,38,40,31,57,48
    $g.FillEllipse($fill,36,17,8,8)
}
function Draw-Speaker { Draw-Path 5,25,15,25,28,14,28,50,15,39,5,39,5,25 }
function Draw-SquareStop { $g.FillRectangle($fill,23,23,18,18) }
function Draw-Movie { Draw-Window;Draw-Path 7,22,57,22;Draw-Path 22,11,15,22;Draw-Path 37,11,30,22;Draw-Path 52,11,45,22 }
function Draw-Clock { $g.DrawEllipse($stroke,10,12,44,44);Draw-Path 32,34,44,23;Draw-Path 26,5,38,5;Draw-Path 32,5,32,12 }
Write-Glyph cmdSay {Draw-Path 6,10,58,10,58,45,31,45,18,56,18,45,6,45,6,10;Draw-Path 17,22,46,22;Draw-Path 17,32,34,32}
Write-Glyph cmdAdd { Draw-Path 10,21,32,21; Draw-Path 21,10,21,32;Draw-Path 32,45,54,45;Draw-Path 12,51,51,12 }
Write-Glyph cmdSet { Draw-Path 7,12,21,12,21,52,7,52; Draw-Path 57,12,43,12,43,52,57,52;Draw-Path 12,26,52,26;Draw-Path 12,38,52,38 }
Write-Glyph cmdShowCG {Draw-Window;Draw-Mountain}
Write-Glyph cmdHideCG {Draw-Path 7,40,7,12,36,12;Draw-Path 57,24,57,52,26,52;Draw-Path 9,56,55,8;Draw-Path 9,37,18,28,21,31;Draw-Path 33,42,42,33,57,48}
Write-Glyph cmdPlayStoryboard {Draw-Movie;Draw-Path 27,29,40,37,27,45,27,29}
Write-Glyph cmdStopStoryboard {Draw-Movie; $g.FillRectangle($fill,24,30,16,15)}
Write-Glyph cmdPlayAudio { Draw-Speaker; $g.DrawArc($stroke,21,18,26,28,-61,122);$g.DrawArc($stroke,10,8,48,48,-59,118) }
Write-Glyph cmdStopAudio { Draw-Speaker; Draw-Path 39,23,56,41;Draw-Path 39,41,56,23 }
Write-Glyph cmdPlayVideo { $g.DrawEllipse($stroke,6,6,52,52);Draw-Path 26,19,45,32,26,45,26,19 }
Write-Glyph cmdStopVideo { $g.DrawEllipse($stroke,6,6,52,52);Draw-SquareStop }
Write-Glyph cmdDialogVisibility { Draw-Path 5,32,16,19,32,14,48,19,59,32,48,45,32,50,16,45,5,32;$g.DrawEllipse($stroke,23,23,18,18) }
Write-Glyph cmdWait {Draw-Clock}
Write-Glyph cmdGroup {Draw-Path 6,14,25,14,31,21,58,21,58,51,6,51,6,14;Draw-Path 23,36,41,36;Draw-Path 32,27,32,45}
Write-Glyph folderClosed { Draw-Path 5,12,23,12,30,19,58,19,58,52,5,52,5,12;Draw-Path 6,26,58,26 }
Write-Glyph folderOpen { Draw-Path 5,51,5,12,23,12,30,19,52,19,52,25;Draw-Path 5,51,13,29,60,29,52,51,5,51 }
Write-Glyph grip { foreach($x in 23,41){foreach($y in 15,32,49){$g.FillEllipse($fill,($x-3.5),($y-3.5),7,7)}} }
Write-Glyph trimIn { Draw-Path 48,9,29,9,29,55,48,55;Draw-Path 5,32,55,32;Draw-Path 46,22,56,32,46,42 }
Write-Glyph trimOut { Draw-Path 16,9,35,9,35,55,16,55;Draw-Path 59,32,9,32;Draw-Path 18,22,8,32,18,42 }
Write-Glyph split { Draw-Path 9,19,24,19,24,45,9,45,9,19;Draw-Path 40,19,55,19,55,45,40,45,40,19;Draw-Path 32,6,32,58 }
Write-Glyph keyframe { Draw-Path 5,32,32,5,59,32,32,59,5,32;Draw-Path 22,32,42,32;Draw-Path 32,22,32,42 }
Write-Glyph drag {Draw-Path 32,5,32,59;Draw-Path 5,32,59,32;Draw-Path 24,13,32,5,40,13;Draw-Path 24,51,32,59,40,51;Draw-Path 13,24,5,32,13,40;Draw-Path 51,24,59,32,51,40}
Write-Glyph curve { $g.DrawBezier($stroke,8,54,40,54,24,10,56,10);Draw-Dot 8 54;Draw-Dot 56 10;Draw-Path 8,12,8,36;Draw-Path 32,54,56,54 }
Write-Glyph watch { Draw-Clock; Draw-Path 47,17,52,12 }
Write-Glyph keys { Draw-Window;foreach($x in 15,26,37,48){foreach($y in 20,30){$g.FillRectangle($fill,$x,$y,4,4)}};Draw-Path 20,43,44,43 }
