param(
    [switch]$PurgeData
)

$ErrorActionPreference = "SilentlyContinue"

$installDir = Join-Path $env:LOCALAPPDATA "Programs\DeskChat"
$dataDir = Join-Path $env:LOCALAPPDATA "DeskChat"

$running = Get-Process -Name "DeskChat" -ErrorAction SilentlyContinue
if ($running) {
    $running | Stop-Process -Force
    Start-Sleep -Milliseconds 500
}

$startShortcut = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\DeskChat.lnk"
$desktopShortcut = Join-Path ([Environment]::GetFolderPath("Desktop")) "DeskChat.lnk"

if (Test-Path $startShortcut) { Remove-Item $startShortcut -Force }
if (Test-Path $desktopShortcut) { Remove-Item $desktopShortcut -Force }

$regPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\DeskChat"
if (Test-Path $regPath) { Remove-Item $regPath -Recurse -Force }

if ($PurgeData -and (Test-Path $dataDir)) {
    Remove-Item $dataDir -Recurse -Force
}

if (Test-Path $installDir) {
    Remove-Item $installDir -Recurse -Force
}

Write-Host "DeskChat desinstalado."
if (-not $PurgeData) {
    Write-Host "Os dados de sessao em $dataDir foram mantidos. Use -PurgeData para apaga-los."
}
