param([switch]$StageOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$stage = Join-Path $root 'outputs/windows-root-publish'
$project = Join-Path $root 'src/Omnex.Host/Omnex.Host.csproj'
& dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o $stage
if ($LASTEXITCODE -ne 0) { throw 'Windows yayını başarısız; ana EXE değiştirilmedi.' }
if ($StageOnly) { Write-Output "Hazır paket: $stage"; return }
$adbSource = Join-Path $root 'outputs/OmnexDeck-Windows/platform-tools'
if (!(Test-Path (Join-Path $adbSource 'adb.exe'))) {
    $adbSource = Join-Path $env:LOCALAPPDATA 'Android/Sdk/platform-tools'
}
if (!(Test-Path (Join-Path $adbSource 'adb.exe'))) { throw 'ADB paketi bulunamadı.' }
$adbTarget = Join-Path $root 'platform-tools'
New-Item -ItemType Directory -Force $adbTarget | Out-Null
foreach ($name in @('adb.exe','AdbWinApi.dll','AdbWinUsbApi.dll','NOTICE.txt')) {
    Copy-Item -LiteralPath (Join-Path $adbSource $name) -Destination $adbTarget -Force
}
$pending = Join-Path $root 'OmnexDeck.update.exe'
Copy-Item -LiteralPath (Join-Path $stage 'OmnexDeck.exe') -Destination $pending -Force
# Atomic replacement; a running/locked EXE fails without truncating the installed file.
$installed = Join-Path $root 'OmnexDeck.exe'
# File.Replace works on Windows PowerShell 5.1 (.NET Framework) and PowerShell 7 alike.
# The elevated sensor helper (or an antivirus scan) may hold the old EXE for a few seconds after Omnex exits.
for ($attempt = 1; ; $attempt++) {
    try {
        if (Test-Path $installed) { [IO.File]::Replace($pending, $installed, [NullString]::Value) } else { [IO.File]::Move($pending, $installed) }
        break
    } catch [IO.IOException] {
        if ($attempt -ge 15) { throw "OmnexDeck.exe hâlâ kullanımda; Omnex'i tepsiden Çıkış ile kapatıp yeniden deneyin. Ana EXE değiştirilmedi." }
        Start-Sleep -Seconds 1
    }
}
Write-Output "Güncel uygulama: $(Join-Path $root 'OmnexDeck.exe')"
