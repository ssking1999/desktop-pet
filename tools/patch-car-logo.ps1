<#
.SYNOPSIS
  把開車圖上的汽車廠牌標誌蓋掉，換成豬鼻子造型的車標（避免在公開發佈的素材裡放別人的商標）。
.DESCRIPTION
  讀原圖（含標誌，不放進 repo），輸出蓋好的 PNG 到 assets/raw/，切圖設定改讀這張。
  座標都是原圖像素（2048x2048）。
#>
param(
    [string]$Source = '開車睡覺.jpeg',
    [string]$Output = 'assets/raw/開車睡覺-豬鼻車標.png'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot -Parent
function Resolve-ProjectPath($p) { if ([IO.Path]::IsPathRooted($p)) { $p } else { Join-Path $root $p } }

$src = New-Object System.Drawing.Bitmap (Resolve-ProjectPath $Source)
$bmp = New-Object System.Drawing.Bitmap $src.Width, $src.Height, ([System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.DrawImage($src, 0, 0, $src.Width, $src.Height)
$src.Dispose()
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias

function New-Color($hex) { [System.Drawing.ColorTranslator]::FromHtml($hex) }

<#
  畫一個豬鼻子車標：
  - cx, cy：中心；rx, ry：鼻子半徑
  - 先用底色蓋掉原本的標誌（cover 半徑），再畫暗粉色鼻子、黑色外框、兩個鼻孔
#>
function Draw-Snout($cx, $cy, $rx, $ry, $coverRx, $coverRy, $coverColor, $outline) {
    $cover = New-Object System.Drawing.SolidBrush (New-Color $coverColor)
    $g.FillEllipse($cover, $cx - $coverRx, $cy - $coverRy, 2 * $coverRx, 2 * $coverRy)
    $cover.Dispose()

    # 暗粉色鼻子：上亮下暗的漸層，帶一點金屬光澤
    $rect = New-Object System.Drawing.RectangleF ($cx - $rx), ($cy - $ry), (2 * $rx), (2 * $ry)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, (New-Color '#D9909E'), (New-Color '#94505F'), 90.0
    $g.FillEllipse($grad, $rect)
    $grad.Dispose()

    # 上緣高光
    $hl = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(110, 255, 235, 240))
    $g.FillEllipse($hl, $cx - $rx * 0.6, $cy - $ry * 0.82, $rx * 1.2, $ry * 0.45)
    $hl.Dispose()

    $pen = New-Object System.Drawing.Pen (New-Color '#1E1E22'), $outline
    $g.DrawEllipse($pen, $rect)
    $pen.Dispose()

    # 兩個鼻孔（直立的橢圓，稍微往內傾）
    $nose = New-Object System.Drawing.SolidBrush (New-Color '#3E1F27')
    $nw = $rx * 0.30; $nh = $ry * 0.62; $off = $rx * 0.36
    foreach ($side in -1, 1) {
        $state = $g.Save()
        $g.TranslateTransform($cx + $side * $off, $cy + $ry * 0.05)
        $g.RotateTransform(-12 * $side)
        $g.FillEllipse($nose, -$nw / 2, -$nh / 2, $nw, $nh)
        $g.Restore($state)
    }
    $nose.Dispose()
}

# 水箱罩上的大車標（原本的標誌連底座約 rx 46、ry 36）
Draw-Snout 507 1341 40 30 47 37 '#4A4B50' 4
# 前輪輪框中心蓋
Draw-Snout 1226 1626 12 10 17 17 '#B9BABF' 2
# 後輪輪框中心蓋（比較斜、比較小）
Draw-Snout 1760 1479 8 11 11 15 '#B9BABF' 1.5

$g.Dispose()
$out = Resolve-ProjectPath $Output
$bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Host "輸出：$out"
