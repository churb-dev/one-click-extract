# Draws src\app.ico: a box with a down arrow. Only needed when changing the icon.
Add-Type -AssemblyName System.Drawing
$images = foreach ($n in 16, 24, 32, 48, 64, 256) {
    $bmp = New-Object Drawing.Bitmap $n, $n
    $g = [Drawing.Graphics]::FromImage($bmp); $g.SmoothingMode = 'AntiAlias'; $g.ScaleTransform($n / 64, $n / 64)
    $box = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(37, 99, 235))
    $lid = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(29, 78, 216))
    $g.FillRectangle($box, 6, 18, 52, 42); $g.FillRectangle($lid, 3, 6, 58, 14)
    $g.FillRectangle([Drawing.Brushes]::White, 28, 25, 8, 14)
    $g.FillPolygon([Drawing.Brushes]::White, [Drawing.PointF[]]@([Drawing.PointF]::new(18, 38), [Drawing.PointF]::new(46, 38), [Drawing.PointF]::new(32, 54)))
    $g.Dispose(); $ms = New-Object IO.MemoryStream; $bmp.Save($ms, 'Png'); $bmp.Dispose()
    , @($n, $ms.ToArray())
}
$w = New-Object IO.BinaryWriter ([IO.File]::Create("$PSScriptRoot\src\app.ico"))
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count); $at = 6 + 16 * $images.Count
foreach ($i in $images) { $d = [byte]($i[0] % 256); $w.Write($d); $w.Write($d); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$i[1].Length); $w.Write([uint32]$at); $at += $i[1].Length }
foreach ($i in $images) { $w.Write([byte[]]$i[1]) }
$w.Close()
