param([Parameter(Mandatory = $true)][string]$OutPath, [string]$PreviewPng)

# Draws the Multi-Screen Calculator icon at several sizes and packs them into a PNG-compressed .ico file.
Add-Type -AssemblyName System.Drawing

function New-RoundedRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function Brush([int]$r, [int]$g, [int]$b) { New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, $r, $g, $b)) }

$sizes = 256, 64, 48, 32, 24, 16
$images = @()
foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)
    $u = $s / 256.0

    # Body
    $g.FillPath((Brush 30 30 35), (New-RoundedRect (6 * $u) (6 * $u) (244 * $u) (244 * $u) (46 * $u)))

    if ($s -ge 24) {
        # Two stacked screens: grey (inactive) and blue (active)
        $g.FillPath((Brush 80 81 89), (New-RoundedRect (30 * $u) (30 * $u) (196 * $u) (58 * $u) (14 * $u)))
        $g.FillPath((Brush 47 86 192), (New-RoundedRect (30 * $u) (96 * $u) (196 * $u) (58 * $u) (14 * $u)))
        if ($s -ge 48) {
            $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 156, 184, 255)), ([Math]::Max(1.5, 4 * $u))
            $g.DrawPath($pen, (New-RoundedRect (30 * $u) (96 * $u) (196 * $u) (58 * $u) (14 * $u)))
            # "Result" bars, right-aligned
            $g.FillPath((Brush 225 226 232), (New-RoundedRect (130 * $u) (58 * $u) (82 * $u) (16 * $u) (6 * $u)))
            $g.FillPath((Brush 255 255 255), (New-RoundedRect (110 * $u) (124 * $u) (102 * $u) (18 * $u) (7 * $u)))
        }
        # Key row
        $kw = 40 * $u; $gap = (196 * $u - 4 * $kw) / 3
        for ($i = 0; $i -lt 4; $i++) {
            $x = 30 * $u + $i * ($kw + $gap)
            $b = if ($i -eq 3) { Brush 166 196 250 } elseif ($i -eq 0) { Brush 179 38 30 } else { Brush 74 74 82 }
            $g.FillPath($b, (New-RoundedRect $x (170 * $u) $kw (56 * $u) (12 * $u)))
        }
    }
    else {
        # 16px: simplified glyph
        $g.FillRectangle((Brush 80 81 89), 3, 3, 10, 3)
        $g.FillRectangle((Brush 47 86 192), 3, 7, 10, 3)
        $g.FillRectangle((Brush 74 74 82), 3, 11, 4, 2)
        $g.FillRectangle((Brush 166 196 250), 9, 11, 4, 2)
    }
    $g.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    if ($s -eq 256 -and $PreviewPng) { $bmp.Save($PreviewPng, [System.Drawing.Imaging.ImageFormat]::Png) }
    $bmp.Dispose()
    $images += , @($s, $ms.ToArray())
}

$out = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter $out
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
    $size = $img[0]; $data = $img[1]
    $dim = if ($size -ge 256) { 0 } else { $size }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length); $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($img in $images) { $bw.Write([byte[]]$img[1]) }
$bw.Flush()
$dir = Split-Path -Parent $OutPath
if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Force $dir | Out-Null }
[System.IO.File]::WriteAllBytes($OutPath, $out.ToArray())
Write-Output "Wrote $OutPath ($($out.Length) bytes)"
