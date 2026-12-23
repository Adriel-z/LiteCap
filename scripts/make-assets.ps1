# Generates LiteCap's application icon, logo image for the built-in image-watermark preset.
# Usage: powershell -ExecutionPolicy Bypass -File scripts\make-assets.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$assets = Join-Path $root 'assets'
New-Item -ItemType Directory -Force -Path $assets | Out-Null

function New-RoundRectPath([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function Draw-Logo([System.Drawing.Graphics]$g, [int]$size) {
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $pad = [single]($size * 0.045)
    $r = [single]($size * 0.23)
    $path = New-RoundRectPath $pad $pad ($size - 2 * $pad) ($size - 2 * $pad) $r
    $rect = New-Object System.Drawing.RectangleF(0, 0, $size, $size)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(79,70,229), [System.Drawing.Color]::FromArgb(6,182,212), 35.0)
    $g.FillPath($brush, $path)
    $brush.Dispose()
    $path.Dispose()

    # viewfinder corner brackets
    $penWidth = [single][Math]::Max(2, $size * 0.055)
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, $penWidth)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $l = [single]($size * 0.27); $rr = [single]($size * 0.73); $arm = [single]($size * 0.115)
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF($l, ($l + $arm))), (New-Object System.Drawing.PointF($l, $l)), (New-Object System.Drawing.PointF(($l + $arm), $l))))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF(($rr - $arm), $l)), (New-Object System.Drawing.PointF($rr, $l)), (New-Object System.Drawing.PointF($rr, ($l + $arm)))))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF($rr, ($rr - $arm))), (New-Object System.Drawing.PointF($rr, $rr)), (New-Object System.Drawing.PointF(($rr - $arm), $rr))))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((New-Object System.Drawing.PointF(($l + $arm), $rr)), (New-Object System.Drawing.PointF($l, $rr)), (New-Object System.Drawing.PointF($l, ($rr - $arm)))))
    $pen.Dispose()
    # shutter dot
    $dot = [single]($size * 0.10)
    $dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(235, 255, 255, 255))
    $g.FillEllipse($dotBrush, [single](($size - $dot) / 2), [single](($size - $dot) / 2), $dot, $dot)
    $dotBrush.Dispose()
}

function Save-LogoPng([string]$path, [int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    Draw-Logo $g $size
    $g.Dispose()
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$frames = @()
$tmpDir = Join-Path $env:TEMP ('litecap-assets-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null
foreach ($s in $sizes) {
    $p = Join-Path $tmpDir ("icon-$s.png")
    Save-LogoPng $p $s
    $frames += [pscustomobject]@{ Size = $s; Bytes = [System.IO.File]::ReadAllBytes($p) }
}
# Pack a PNG-compressed ICO (supported since Windows Vista).
$fs = [System.IO.File]::Create((Join-Path $assets 'litecap.ico'))
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $dim = if ($f.Size -ge 256) { 0 } else { $f.Size }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$f.Bytes.Length); $bw.Write([uint32]$offset)
    $offset += $f.Bytes.Length
}
foreach ($f in $frames) { $bw.Write($f.Bytes) }
$bw.Dispose(); $fs.Dispose()

# Transparent logo used by the built-in "LiteCap 图案" watermark preset (icon + wordmark).
$logo = New-Object System.Drawing.Bitmap(760, 230, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($logo)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
# A subtle dark plate makes the white mark readable on both light and dark screen content.
$platePath = New-RoundRectPath 6 6 748 218 44
$plateBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(96, 15, 23, 42))
$g.FillPath($plateBrush, $platePath)
$plateBrush.Dispose(); $platePath.Dispose()
# Draw-Logo always paints into 0..size, so render it on a temporary canvas and compose it.
$tmpLogo = New-Object System.Drawing.Bitmap(200, 200, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$tg = [System.Drawing.Graphics]::FromImage($tmpLogo); Draw-Logo $tg 200; $tg.Dispose()
$g.DrawImage($tmpLogo, 10, 15, 200, 200)
$titleFont = New-Object System.Drawing.Font('Segoe UI', 62, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
$subFont = New-Object System.Drawing.Font('Microsoft YaHei UI', 22, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
$white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
$soft = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(220, 255, 255, 255))
$shadow = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(90, 0, 0, 0))
$g.DrawString('LiteCap', $titleFont, $shadow, 225, 36)
$g.DrawString('LiteCap', $titleFont, $white, 222, 32)
$g.DrawString('轻影截图录屏', $subFont, $soft, 226, 135)
$tmpLogo.Dispose(); $g.Dispose()
$logo.Save((Join-Path $assets 'logo.png'), [System.Drawing.Imaging.ImageFormat]::Png); $logo.Dispose()

Remove-Item -LiteralPath $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
Get-ChildItem -LiteralPath $assets | Select-Object Name, Length | Format-Table -AutoSize
