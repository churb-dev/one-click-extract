# Draws src\app.ico and docs\icon.png: a zipper being opened. Only needed when changing the icon.
# Run in Windows PowerShell.
Add-Type -AssemblyName System.Drawing
function Color($hex) { [Drawing.ColorTranslator]::FromHtml($hex) }
function Rounded([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath; [float]$d = 2 * $r; [float]$right = $x + $w - $d; [float]$bottom = $y + $h - $d
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($right, $y, $d, $d, 270, 90)
    $p.AddArc($right, $bottom, $d, $d, 0, 90); $p.AddArc($x, $bottom, $d, $d, 90, 90); $p.CloseFigure(); , $p
}
function Blend($x1, $y1, $x2, $y2, $from, $to) { New-Object Drawing.Drawing2D.LinearGradientBrush ([Drawing.PointF]::new($x1, $y1)), ([Drawing.PointF]::new($x2, $y2)), (Color $from), (Color $to) }
function Draw([int]$n) { # Drawn on a 64 x 64 grid. Small sizes get fewer, bolder shapes.
    $small = $n -le 24
    $bmp = New-Object Drawing.Bitmap $n, $n
    $g = [Drawing.Graphics]::FromImage($bmp); $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.ScaleTransform($n / 64, $n / 64)
    $edge = if ($small) { 0 } else { 2 }
    $tile = Rounded $edge $edge (64 - 2 * $edge) (64 - 2 * $edge) 14
    $g.FillPath((Blend -1 -1 65 65 '#4F8AFF' '#1B3FCF'), $tile)
    $g.SetClip($tile)

    # The open part, curving in to where the pull sits.
    $half = if ($small) { 19 } else { 17 }
    $open = New-Object Drawing.Drawing2D.GraphicsPath
    $open.AddBezier(32 - $half, -1, 32 - $half + 2, 14, 29, 22, 32, 36)
    $open.AddBezier(32, 36, 35, 22, 32 + $half - 2, 14, 32 + $half, -1); $open.CloseFigure()
    if (-not $small) { # Teeth along the open edges.
        $pen = New-Object Drawing.Pen (Color '#A9C4FF'), 5; $pen.DashPattern = 0.5, 0.42; $pen.LineJoin = 'Bevel'; $g.DrawPath($pen, $open)
    }
    $g.FillPath((Blend 0 -2 0 40 '#0E2172' '#16309A'), $open)
    # A sheet of paper coming out of it.
    $g.SetClip($open, 'Intersect')
    $paper = if ($small) { Rounded 18 8 28 40 3 } else { Rounded 20.5 8 23 40 3 }
    $g.FillPath((Blend 0 6 0 40 '#FFFFFF' '#D6E3FF'), $paper)
    $g.SetClip($tile)

    # The closed part below.
    $teeth = New-Object Drawing.SolidBrush (Color '#A9C4FF')
    if ($small) { $g.FillRectangle($teeth, 28, 50, 8, 14) }
    else { for ($i = 0; $i -lt 3; $i++) { $x = if ($i % 2) { 32 } else { 27 }; $g.FillRectangle($teeth, [float]$x, [float](53.2 + $i * 3.4), [float]5, [float]2.4) } }
    $g.ResetClip()

    # The pull.
    if ($small) { $g.FillPath((Blend 0 28 0 54 '#FFC94D' '#FF9F1A'), (Rounded 24 28 16 24 6)) }
    else {
        $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(50, 8, 20, 80))), (Rounded 25.5 31 13 22 5))
        $g.FillRectangle((New-Object Drawing.SolidBrush (Color '#16309A')), 29, 39, 6, 9); $pull = Rounded 25.5 29 13 22 5; $pull.AddPath((Rounded 29.5 39.5 5 7.5 2.4), $false)
        $g.FillPath((Blend 0 29 0 54 '#FFCF5C' '#FF9A14'), $pull)
    }
    $g.Dispose(); , $bmp
}

$images = foreach ($n in 16, 20, 24, 32, 40, 48, 64, 128, 256) {
    $bmp = Draw $n; $ms = New-Object IO.MemoryStream; $bmp.Save($ms, 'Png'); $bmp.Dispose()
    , @($n, $ms.ToArray())
}
$w = New-Object IO.BinaryWriter ([IO.File]::Create("$PSScriptRoot\src\app.ico"))
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count); $at = 6 + 16 * $images.Count
foreach ($i in $images) { $d = [byte]($i[0] % 256); $w.Write($d); $w.Write($d); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$i[1].Length); $w.Write([uint32]$at); $at += $i[1].Length }
foreach ($i in $images) { $w.Write([byte[]]$i[1]) }
$w.Close()
$bmp = Draw 256; $bmp.Save("$PSScriptRoot\docs\icon.png"); $bmp.Dispose()
