$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wv2Dir = Join-Path $root "lib\webview2"
$wv2Net = Join-Path $wv2Dir "lib\net462"
$wv2Native = Join-Path $wv2Dir "runtimes\win-x64\native\WebView2Loader.dll"
$dist = Join-Path $root "dist"

if (-not (Test-Path $csc)) {
    throw "Compilador C# do .NET Framework 4.x nao encontrado em $csc"
}

# Baixa automaticamente o SDK Microsoft.Web.WebView2 do NuGet caso nao exista localmente
if (-not (Test-Path "$wv2Net\Microsoft.Web.WebView2.Core.dll") -or -not (Test-Path $wv2Native)) {
    Write-Host "Baixando Microsoft.Web.WebView2 SDK (NuGet)..."
    New-Item -ItemType Directory -Force -Path (Join-Path $root "lib") | Out-Null
    $idx = Invoke-RestMethod "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/index.json"
    $ver = ($idx.versions | Where-Object { $_ -notmatch "-" }) | Select-Object -Last 1
    Write-Host "Versao estavel selecionada: $ver"
    $url = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$ver/microsoft.web.webview2.$ver.nupkg"
    $zip = Join-Path $root "lib\webview2.zip"
    Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing
    Expand-Archive -Path $zip -DestinationPath $wv2Dir -Force
    Remove-Item $zip -Force
}

New-Item -ItemType Directory -Force -Path $dist | Out-Null

# Atualiza deskchat.ico a partir de deskchat.svg se necessario e se Node estiver disponivel
$svg = Join-Path $root "assets\deskchat.svg"
$ico = Join-Path $root "assets\deskchat.ico"
if ((-not (Test-Path $ico) -or ((Get-Item $svg).LastWriteTime -gt (Get-Item $ico).LastWriteTime)) -and (Get-Command node -ErrorAction SilentlyContinue)) {
    Write-Host "Atualizando deskchat.ico a partir de deskchat.svg..."
    node (Join-Path $root "assets\build-icon.js")
}

$exeOut = Join-Path $dist "DeskChat.exe"
$srcProgram = Join-Path $root "src\Program.cs"
$srcUpdater = Join-Path $root "src\Updater.cs"
$manifest = Join-Path $root "src\app.manifest"

Write-Host "Compilando DeskChat.exe..."
& $csc `
    /nologo `
    /target:winexe `
    /platform:x64 `
    /optimize+ `
    /codepage:65001 `
    "/out:$exeOut" `
    "/win32icon:$ico" `
    "/win32manifest:$manifest" `
    "/resource:$ico,deskchat.ico" `
    "/reference:System.dll" `
    "/reference:System.Core.dll" `
    "/reference:System.Drawing.dll" `
    "/reference:System.Windows.Forms.dll" `
    "/reference:System.IO.Compression.FileSystem.dll" `
    "/reference:System.Web.Extensions.dll" `
    "/reference:$wv2Net\Microsoft.Web.WebView2.Core.dll" `
    "/reference:$wv2Net\Microsoft.Web.WebView2.WinForms.dll" `
    "$srcProgram" `
    "$srcUpdater"

if ($LASTEXITCODE -ne 0) {
    throw "Falha na compilacao (exit code $LASTEXITCODE)"
}

Copy-Item "$wv2Net\Microsoft.Web.WebView2.Core.dll" $dist -Force
Copy-Item "$wv2Net\Microsoft.Web.WebView2.WinForms.dll" $dist -Force
Copy-Item "$wv2Native" $dist -Force

Write-Host ""
Write-Host "Build concluido com sucesso!"
Get-ChildItem $dist | Select-Object Name, Length | Format-Table -AutoSize
