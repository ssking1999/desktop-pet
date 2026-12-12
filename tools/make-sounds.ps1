<#
.SYNOPSIS
  產生暫用音效到 assets/sounds/（用 SoundSynth.cs 數學合成）。
.DESCRIPTION
  已經換成真人錄音的檔案不會被覆蓋，除非加 -Force。
  檔名：gogi（被抓）、pop（被戳）、ding（提醒）、snore（打呼，循環）、growl（肚子餓）
#>
param([switch]$Force)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$outDir = Join-Path $root 'assets\sounds'
New-Item -ItemType Directory -Force $outDir | Out-Null

if (-not ('SoundSynth' -as [type])) {
    $code = Get-Content -Raw -Encoding UTF8 (Join-Path $PSScriptRoot 'SoundSynth.cs')
    Add-Type -TypeDefinition $code
}

# 名稱、產生函式、峰值音量（打呼和咕嚕小聲一點）
$sounds = @(
    @{ Name = 'gogi';  Make = { [SoundSynth]::Gogi() };  Peak = 0.8 },
    @{ Name = 'pop';   Make = { [SoundSynth]::Pop() };   Peak = 0.6 },
    @{ Name = 'ding';  Make = { [SoundSynth]::Ding() };  Peak = 0.6 },
    @{ Name = 'snore'; Make = { [SoundSynth]::Snore() }; Peak = 0.45 },
    @{ Name = 'growl'; Make = { [SoundSynth]::Growl() }; Peak = 0.7 }
)

foreach ($s in $sounds) {
    $path = Join-Path $outDir "$($s.Name).wav"
    if ((Test-Path $path) -and -not $Force) {
        Write-Host "  略過 $($s.Name).wav（已存在，要覆蓋請加 -Force）"
        continue
    }
    [SoundSynth]::Save((& $s.Make), $path, $s.Peak)
    Write-Host ("  輸出 {0}.wav（{1:N0} KB）" -f $s.Name, ((Get-Item $path).Length / 1KB))
}
Write-Host '完成'
