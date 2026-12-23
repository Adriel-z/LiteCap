param(
    [string]$Target = ""
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
if (-not $Target) { $Target = Join-Path $root 'dist\LiteCap\LiteCap.exe' }
$Target = [IO.Path]::GetFullPath($Target)
if (-not (Test-Path -LiteralPath $Target)) { throw "LiteCap.exe not found: $Target" }
$shell = New-Object -ComObject WScript.Shell

$desktop = [Environment]::GetFolderPath('Desktop')
$desktopLink = Join-Path $desktop 'LiteCap 轻影截图录屏.lnk'
$s = $shell.CreateShortcut($desktopLink)
$s.TargetPath = $Target
$s.WorkingDirectory = Split-Path -Parent $Target
$s.IconLocation = (Join-Path (Split-Path -Parent $Target) 'assets\litecap.ico') + ',0'
$s.Description = 'LiteCap 轻影截图录屏 — 一键截图 / 录屏 / 热键 / 水印'
$s.Save()
Write-Host "Desktop shortcut: $desktopLink"

$startMenu = Join-Path ([Environment]::GetFolderPath('Programs')) 'LiteCap 轻影截图录屏.lnk'
$s2 = $shell.CreateShortcut($startMenu)
$s2.TargetPath = $Target
$s2.WorkingDirectory = Split-Path -Parent $Target
$s2.IconLocation = (Join-Path (Split-Path -Parent $Target) 'assets\litecap.ico') + ',0'
$s2.Description = 'LiteCap 轻影截图录屏'
$s2.Save()
Write-Host "Start menu shortcut: $startMenu"
