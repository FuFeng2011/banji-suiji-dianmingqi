Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = "Stop"
$project = Split-Path -Parent $PSScriptRoot
$assets = Join-Path $project "src\ClassRollCall\Assets"
New-Item -ItemType Directory -Force -Path $assets | Out-Null

function New-AppIconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $size / 256.0
    function P([single]$x, [single]$y) { return New-Object System.Drawing.PointF(([single]($x * $s)), ([single]($y * $s))) }

    # Rounded sea-glass tile
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 112 * $s; $r = 56 * $s; $x0 = 48 * $s; $y0 = 48 * $s; $w = 160 * $s
    $path.AddArc($x0, $y0, $d, $d, 180, 90)
    $path.AddArc($x0 + $w - $d, $y0, $d, $d, 270, 90)
    $path.AddArc($x0 + $w - $d, $y0 + $w - $d, $d, $d, 0, 90)
    $path.AddArc($x0, $y0 + $w - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $rect = New-Object System.Drawing.RectangleF(0, 0, $size, $size)
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(255, 14, 143, 158), [System.Drawing.Color]::FromArgb(255, 6, 63, 86), 52.0)
    $g.FillPath($bg, $path)
    $bg.Dispose()

    # Soft light pooling from the top-left
    $glow = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glow.AddEllipse((-32 * $s), (-48 * $s), (230 * $s), (190 * $s))
    $pgb = New-Object System.Drawing.Drawing2D.PathGradientBrush($glow)
    $pgb.CenterColor = [System.Drawing.Color]::FromArgb(82, 196, 246, 244)
    $pgb.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 196, 246, 244))
    $g.FillPath($pgb, $glow)
    $pgb.Dispose(); $glow.Dispose()

    # Fine luminous edge
    $edge = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(56, 220, 252, 250), ([single](2.5 * $s)))
    $g.DrawPath($edge, $path)
    $edge.Dispose()
    $g.SetClip($path)

    # Ripples behind the chosen spark
    $cy = 126 * $s; $cx = 128 * $s
    if ($size -ge 24) {
        $pen1 = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(76, 213, 249, 247), ([single](4.0 * $s)))
        $g.DrawEllipse($pen1, ([single]($cx - 75 * $s)), ([single]($cy - 75 * $s)), ([single](150 * $s)), ([single](150 * $s)))
        $pen1.Dispose()
        $pen2 = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(42, 213, 249, 247), ([single](2.5 * $s)))
        $g.DrawEllipse($pen2, ([single]($cx - 92 * $s)), ([single]($cy - 92 * $s)), ([single](184 * $s)), ([single](184 * $s)))
        $pen2.Dispose()
        $dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(180, 204, 250, 246))
        foreach ($pt in @(@(128, 31), @(223, 126), @(34, 155), @(180, 218))) {
            $rr = 3.4 * $s
            $g.FillEllipse($dotBrush, ([single](($pt[0] * $s) - $rr)), ([single](($pt[1] * $s) - $rr)), ([single]($rr * 2)), ([single]($rr * 2)))
        }
        $dotBrush.Dispose()
    }

    # Four-pointed spark: the one name that lights up
    $R = 61.0 * $s
    $star = New-Object System.Drawing.Drawing2D.GraphicsPath
    $points = @(
        @(128, 65),
        @(142, 112),
        @(189, 126),
        @(142, 140),
        @(128, 187),
        @(114, 140),
        @(67, 126),
        @(114, 112)
    )
    $pts = New-Object "System.Drawing.PointF[]" 8
    for ($i = 0; $i -lt 8; $i++) { $pts[$i] = P $points[$i][0] $points[$i][1] }
    $star.AddPolygon($pts)
    $starBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 248, 254, 253))
    $g.FillPath($starBrush, $star)
    $starBrush.Dispose(); $star.Dispose()

    $path.Dispose()
    $g.Dispose()
    return $bmp
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = @()
foreach ($size in $sizes) {
    $bmp = New-AppIconBitmap $size
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $frames += ,@($size, $ms.ToArray())
    if ($size -eq 256) { $bmp.Save((Join-Path $PSScriptRoot "icon-preview.png"), [System.Drawing.Imaging.ImageFormat]::Png) }
    $bmp.Dispose(); $ms.Dispose()
}
$out = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter($out)
$writer.Write([UInt16]0); $writer.Write([UInt16]1); $writer.Write([UInt16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($frame in $frames) {
    $size = [int]$frame[0]; $bytes = [byte[]]$frame[1]
    if ($size -eq 256) { $dim = [byte]0 } else { $dim = [byte]$size }
    $writer.Write([byte]$dim)
    $writer.Write([byte]$dim)
    $writer.Write([byte]0); $writer.Write([byte]0)
    $writer.Write([UInt16]1); $writer.Write([UInt16]32)
    $writer.Write([UInt32]$bytes.Length); $writer.Write([UInt32]$offset)
    $offset += $bytes.Length
}
foreach ($frame in $frames) { $writer.Write([byte[]]$frame[1]) }
$writer.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $assets "App.ico"), $out.ToArray())
$writer.Dispose(); $out.Dispose()
Write-Output ("Created App.ico, bytes=" + (Get-Item (Join-Path $assets "App.ico")).Length)
