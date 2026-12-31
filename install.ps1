param(
    [switch]$NoDesktopShortcut,
    [switch]$Launch
)

$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$distCandidate = Join-Path $scriptDir "dist"

if (Test-Path (Join-Path $distCandidate "DeskChat.exe")) {
    $sourceDir = $distCandidate
} elseif (Test-Path (Join-Path $scriptDir "DeskChat.exe")) {
    $sourceDir = $scriptDir
} else {
    throw "DeskChat.exe nao encontrado. Execute build.ps1 primeiro ou rode install.ps1 a partir da pasta extraida da release."
}

$installDir = Join-Path $env:LOCALAPPDATA "Programs\DeskChat"

# Encerra instancia em execucao antes de atualizar os arquivos
$running = Get-Process -Name "DeskChat" -ErrorAction SilentlyContinue
if ($running) {
    Write-Host "Encerrando instancia em execucao do DeskChat..."
    $running | Stop-Process -Force
    Start-Sleep -Milliseconds 500
}

New-Item -ItemType Directory -Force -Path $installDir | Out-Null

$filesToCopy = @(
    "DeskChat.exe",
    "Microsoft.Web.WebView2.Core.dll",
    "Microsoft.Web.WebView2.WinForms.dll",
    "WebView2Loader.dll"
)

foreach ($f in $filesToCopy) {
    $srcFile = Join-Path $sourceDir $f
    if (-not (Test-Path $srcFile)) {
        throw "Arquivo obrigatorio ausente: $srcFile"
    }
    Copy-Item $srcFile (Join-Path $installDir $f) -Force
}

$uninstallSrc = Join-Path $scriptDir "uninstall.ps1"
if (Test-Path $uninstallSrc) {
    Copy-Item $uninstallSrc (Join-Path $installDir "uninstall.ps1") -Force
}

$exePath = Join-Path $installDir "DeskChat.exe"

# Cria atalhos via WScript.Shell
$wsh = New-Object -ComObject WScript.Shell

$startMenuDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$startShortcutPath = Join-Path $startMenuDir "DeskChat.lnk"
$scStart = $wsh.CreateShortcut($startShortcutPath)
$scStart.TargetPath = $exePath
$scStart.WorkingDirectory = $installDir
$scStart.IconLocation = "$exePath,0"
$scStart.Description = "DeskChat - Cliente leve de mensageria"
$scStart.Save()

$desktopShortcutPath = $null
if (-not $NoDesktopShortcut) {
    $desktopDir = [Environment]::GetFolderPath("Desktop")
    if ($desktopDir -and (Test-Path $desktopDir)) {
        $desktopShortcutPath = Join-Path $desktopDir "DeskChat.lnk"
        $scDesk = $wsh.CreateShortcut($desktopShortcutPath)
        $scDesk.TargetPath = $exePath
        $scDesk.WorkingDirectory = $installDir
        $scDesk.IconLocation = "$exePath,0"
        $scDesk.Description = "DeskChat - Cliente leve de mensageria"
        $scDesk.Save()
    }
}

# Registra no painel Aplicativos Instalados do Windows (escopo do usuario, sem admin)
$fileVer = (Get-Item $exePath).VersionInfo.FileVersion
if ($fileVer -match '^(\d+\.\d+\.\d+)\.0$') { $fileVer = $matches[1] }
if (-not $fileVer) { $fileVer = "1.1.0" }

$regPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\DeskChat"
New-Item -Path $regPath -Force | Out-Null
Set-ItemProperty -Path $regPath -Name "DisplayName" -Value "DeskChat"
Set-ItemProperty -Path $regPath -Name "DisplayIcon" -Value "$exePath,0"
Set-ItemProperty -Path $regPath -Name "DisplayVersion" -Value $fileVer
Set-ItemProperty -Path $regPath -Name "Publisher" -Value "Igorhls"
Set-ItemProperty -Path $regPath -Name "InstallLocation" -Value $installDir
Set-ItemProperty -Path $regPath -Name "UninstallString" -Value "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$installDir\uninstall.ps1`""
Set-ItemProperty -Path $regPath -Name "NoModify" -Value 1 -Type DWord
Set-ItemProperty -Path $regPath -Name "NoRepair" -Value 1 -Type DWord

Write-Host ""
Write-Host "DeskChat instalado com sucesso!"
Write-Host "  Pasta:       $installDir"
Write-Host "  Menu Iniciar: $startShortcutPath"
if ($desktopShortcutPath) {
    Write-Host "  Desktop:     $desktopShortcutPath"
}

if ($Launch) {
    Start-Process -FilePath $exePath -WorkingDirectory $installDir
}
