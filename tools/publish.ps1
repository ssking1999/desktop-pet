<#
.SYNOPSIS
  打包給玩家下載的版本：dist/DesktopPet-win-x64.zip
.DESCRIPTION
  self-contained 單一執行檔，玩家不用另外安裝 .NET。
  素材（assets/）和設定檔（config/）放在 exe 旁邊，玩家可以自己改設定。
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools/publish.ps1
#>
param([string]$Version = '0.1.0')

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'src/DesktopPet/DesktopPet.csproj'
$dist = Join-Path $root 'dist'
$stage = Join-Path $dist 'DesktopPet'
$zip = Join-Path $dist 'DesktopPet-win-x64.zip'

if (Test-Path $dist) { Remove-Item $dist -Recurse -Force -Confirm:$false }

& dotnet publish $project -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none -p:Version=$Version -o $stage
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish 失敗' }

Copy-Item (Join-Path $root 'LICENSE') $stage
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
Write-Host ("完成：{0}（{1:N1} MB）" -f $zip, ((Get-Item $zip).Length / 1MB))
