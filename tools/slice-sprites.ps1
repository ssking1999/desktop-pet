<#
.SYNOPSIS
  從設計圖切出各狀態的角色圖、去背、縮放並對齊腳底基準點，輸出成 sprite 的第 0 格。

.DESCRIPTION
  設定檔：tools/slice-config.json
  輸出：
    assets/sprites/<狀態>/000.png   256x256 透明 PNG（依 docs/美術規格.md）
    assets/raw/cutout/<狀態>.png     全解析度去背圖（之後補動畫格時可當參考）
  不需要安裝 Python 或 .NET SDK，只用 Windows 內建的 PowerShell 5.1 和 System.Drawing。

.PARAMETER Config
  設定檔路徑，預設 tools/slice-config.json

.PARAMETER Preview
  若指定，輸出一張棋盤格背景的預覽圖（紅色十字是腳底基準點）

.PARAMETER DebugCrops
  若指定，輸出一張在原圖上標示裁切框（紅）和擦除區（藍）的圖，用來調整 crop 座標

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools/slice-sprites.ps1 -Preview tools/preview.png
#>
param(
    [string]$Config = (Join-Path $PSScriptRoot 'slice-config.json'),
    [string]$Preview,
    [string]$DebugCrops
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
function Resolve-ProjectPath([string]$p) { if ([IO.Path]::IsPathRooted($p)) { $p } else { Join-Path $root $p } }

Add-Type -AssemblyName System.Drawing
if (-not ('SpriteSlicer' -as [type])) {
    $code = Get-Content -Raw -Encoding UTF8 (Join-Path $PSScriptRoot 'SpriteSlicer.cs')
    Add-Type -TypeDefinition $code -ReferencedAssemblies System.Drawing
}

$cfg = Get-Content -Raw -Encoding UTF8 $Config | ConvertFrom-Json
$opt = New-Object SliceOptions
foreach ($prop in $cfg.options.PSObject.Properties) { $opt.($prop.Name) = $prop.Value }

$srcPath = Resolve-ProjectPath $cfg.source
$src = New-Object System.Drawing.Bitmap $srcPath
Write-Host "原圖：$srcPath ($($src.Width)x$($src.Height))"

function New-Rect($a) { New-Object System.Drawing.Rectangle ([int]$a[0]), ([int]$a[1]), ([int]$a[2]), ([int]$a[3]) }

# 除錯圖：標示裁切框
if ($DebugCrops) {
    $crops = New-Object 'System.Collections.Generic.List[System.Drawing.Rectangle]'
    $names = New-Object 'System.Collections.Generic.List[string]'
    $erases = New-Object 'System.Collections.Generic.List[System.Drawing.Rectangle]'
    foreach ($s in @($cfg.states) + @($cfg.fx | Where-Object { $_ })) {
        $crops.Add((New-Rect $s.crop)); $names.Add($s.name)
        foreach ($e in $s.erase) { $erases.Add((New-Rect $e)) }
    }
    $dbg = [SpriteSlicer]::DebugCrops($src, $crops, $names, $erases)
    $dbg.Save((Resolve-ProjectPath $DebugCrops), [System.Drawing.Imaging.ImageFormat]::Png); $dbg.Dispose()
    Write-Host "除錯圖：$DebugCrops"
}

# 1. 去背
$cutoutDir = Resolve-ProjectPath $cfg.cutoutDir
New-Item -ItemType Directory -Force $cutoutDir | Out-Null
$items = @()
$extraSources = @{}
foreach ($s in $cfg.states) {
    # 狀態可以用自己的圖（source），預設用共用的原圖
    $img = $src
    if ($s.source) {
        $p = Resolve-ProjectPath $s.source
        if (-not $extraSources.ContainsKey($p)) { $extraSources[$p] = New-Object System.Drawing.Bitmap $p }
        $img = $extraSources[$p]
    }
    # 狀態可以覆蓋全域 options
    $so = $opt
    if ($s.options) {
        $so = New-Object SliceOptions
        foreach ($prop in $cfg.options.PSObject.Properties) { $so.($prop.Name) = $prop.Value }
        foreach ($prop in $s.options.PSObject.Properties) { $so.($prop.Name) = $prop.Value }
    }
    $erase = [System.Drawing.Rectangle[]]@($s.erase | Where-Object { $_ } | ForEach-Object { New-Rect $_ })
    $soft = [System.Drawing.Rectangle[]]@($s.softErase | Where-Object { $_ } | ForEach-Object { New-Rect $_ })
    $cut = [SpriteSlicer]::Cutout($img, (New-Rect $s.crop), $erase, $soft, $so)
    $bounds = [SpriteSlicer]::OpaqueBounds($cut)
    $cut.Save((Join-Path $cutoutDir "$($s.name).png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $items += [pscustomobject]@{ Name = $s.name; Cut = $cut; Bounds = $bounds; Flip = [bool]$s.flip; MatchHeight = $s.matchHeight; Fit = [bool]$s.fit; Scale = 0.0 }
    Write-Host ("  {0,-6} 去背完成，角色範圍 {1}x{2}" -f $s.name, $bounds.Width, $bounds.Height)
}

# 2. 統一縮放比例（所有狀態同一比例，角色大小才會一致）
#    來自其他圖檔的狀態（畫的大小不同）用 matchHeight 指定：縮放到和某個狀態一樣高，不參與 auto 計算
$canvas = [int]$cfg.canvas
$ax = [int]$cfg.anchor[0]; $ay = [int]$cfg.anchor[1]
$shared = @($items | Where-Object { -not $_.MatchHeight -and -not $_.Fit })
if ($cfg.scale -eq 'auto') {
    $m = [int]$cfg.fitMargin
    $scale = ($shared | ForEach-Object {
        [Math]::Min(($canvas - 2 * $m) / $_.Bounds.Width, ($ay - $m) / $_.Bounds.Height)
    } | Measure-Object -Minimum).Minimum
} else { $scale = [double]$cfg.scale }
Write-Host ("縮放比例：{0:N4}" -f $scale)
foreach ($it in $items) {
    if ($it.Fit) {
        # fit：自己縮放到剛好塞滿畫布（例如連車子一起的大圖，程式再放大顯示）
        $m = [int]$cfg.fitMargin
        $it.Scale = [Math]::Min(($canvas - 2 * $m) / $it.Bounds.Width, ($ay - $m) / $it.Bounds.Height)
        Write-Host ("  {0} 單獨塞滿畫布，縮放比例 {1:N4}" -f $it.Name, $it.Scale)
        continue
    }
    if (-not $it.MatchHeight) { $it.Scale = $scale; continue }
    $ref = $items | Where-Object { $_.Name -eq $it.MatchHeight } | Select-Object -First 1
    if (-not $ref) { throw "$($it.Name) 的 matchHeight 指向不存在的狀態：$($it.MatchHeight)" }
    $it.Scale = $ref.Bounds.Height * $scale / $it.Bounds.Height
    Write-Host ("  {0} 對齊 {1} 的高度，縮放比例 {2:N4}" -f $it.Name, $it.MatchHeight, $it.Scale)
}

# 3. 縮放、對齊基準點、輸出
$outDir = Resolve-ProjectPath $cfg.outputDir
$sprites = New-Object 'System.Collections.Generic.List[System.Drawing.Bitmap]'
$names = New-Object 'System.Collections.Generic.List[string]'
foreach ($it in $items) {
    $dir = Join-Path $outDir $it.Name
    New-Item -ItemType Directory -Force $dir | Out-Null
    $sp = [SpriteSlicer]::Place($it.Cut, $it.Bounds, $it.Scale, $canvas, $ax, $ay, $it.Flip)
    $sp.Save((Join-Path $dir '000.png'), [System.Drawing.Imaging.ImageFormat]::Png)
    $sprites.Add($sp); $names.Add($it.Name)
    Write-Host "  輸出 $($it.Name)/000.png"
}

# 4. 特效（fx）：同樣去背、用同一個縮放比例，但只裁到不透明範圍
if ($cfg.fx) {
    $fxDir = Join-Path $outDir 'fx'
    New-Item -ItemType Directory -Force $fxDir | Out-Null
    foreach ($f in $cfg.fx) {
        if ($f.text) {
            # 文字特效：不從原圖裁，直接用字型畫（text、font、height、color）
            $font = if ($f.font) { $f.font } else { 'Comic Sans MS' }
            $color = [System.Drawing.ColorTranslator]::FromHtml($(if ($f.color) { $f.color } else { '#2B2B2B' }))
            $fx = [SpriteSlicer]::TextFx($f.text, $font, [int]$f.height, $color)
            $fx.Save((Join-Path $fxDir "$($f.name).png"), [System.Drawing.Imaging.ImageFormat]::Png)
            Write-Host ("  輸出 fx/{0}.png（文字「{1}」，{2}x{3}）" -f $f.name, $f.text, $fx.Width, $fx.Height)
            $fx.Dispose()
            continue
        }
        $fo = New-Object SliceOptions
        foreach ($prop in $cfg.options.PSObject.Properties) { $fo.($prop.Name) = $prop.Value }
        if ($f.options) { foreach ($prop in $f.options.PSObject.Properties) { $fo.($prop.Name) = $prop.Value } }
        $erase = [System.Drawing.Rectangle[]]@($f.erase | Where-Object { $_ } | ForEach-Object { New-Rect $_ })
        # source：用另一張圖；dir：輸出到 sprites 底下的其他資料夾（預設 fx）
        $fimg = $src
        if ($f.source) {
            $p = Resolve-ProjectPath $f.source
            if (-not $extraSources.ContainsKey($p)) { $extraSources[$p] = New-Object System.Drawing.Bitmap $p }
            $fimg = $extraSources[$p]
        }
        $fdirName = if ($f.dir) { $f.dir } else { 'fx' }
        $fdir = Join-Path $outDir $fdirName
        New-Item -ItemType Directory -Force $fdir | Out-Null
        $cut = [SpriteSlicer]::Cutout($fimg, (New-Rect $f.crop), $erase, $null, $fo)
        $bounds = [SpriteSlicer]::OpaqueBounds($cut)
        # maxSize：縮放到最長邊等於這個像素（道具圖用），否則和角色共用縮放比例
        $fscale = if ($f.maxSize) { [double]$f.maxSize / [Math]::Max($bounds.Width, $bounds.Height) } else { $scale }
        $fx = [SpriteSlicer]::Trim($cut, $bounds, $fscale)
        $fx.Save((Join-Path $fdir "$($f.name).png"), [System.Drawing.Imaging.ImageFormat]::Png)
        Write-Host ("  輸出 {0}/{1}.png（{2}x{3}）" -f $fdirName, $f.name, $fx.Width, $fx.Height)
        $fx.Dispose(); $cut.Dispose()
    }
}

if ($Preview) {
    $pv = [SpriteSlicer]::Preview($sprites, $names, $ax, $ay)
    $pv.Save((Resolve-ProjectPath $Preview), [System.Drawing.Imaging.ImageFormat]::Png); $pv.Dispose()
    Write-Host "預覽圖：$Preview"
}

foreach ($it in $items) { $it.Cut.Dispose() }
foreach ($b in $extraSources.Values) { $b.Dispose() }
foreach ($sp in $sprites) { $sp.Dispose() }
$src.Dispose()
Write-Host '完成'
