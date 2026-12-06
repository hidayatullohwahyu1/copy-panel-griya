# Membuat CopyPanel.exe (satu file, tanpa perlu instal .NET) + shortcut di Desktop.
# Pakai:  powershell -ExecutionPolicy Bypass -File publish.ps1            (uji dulu, lalu publish)
#         powershell -ExecutionPolicy Bypass -File publish.ps1 -SkipTests
param([string]$Version = (Get-Date -Format "yyyy.M.d"), [switch]$SkipTests, [switch]$NoShortcut)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$out = Join-Path $root "publish\CopyPanel-x64"
if (-not $SkipTests) {
    dotnet test (Join-Path $root "tests\CopyPanel.Core.Tests") -c Release
    if ($LASTEXITCODE -ne 0) { throw "Unit test gagal - publish dibatalkan." }
}
Get-Process CopyPanel -ErrorAction SilentlyContinue | Stop-Process -Force
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet publish (Join-Path $root "src\CopyPanel.App\CopyPanel.App.csproj") -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
    -p:Version=$Version -o $out
if ($LASTEXITCODE -ne 0) { throw "Publish gagal." }
$exe = Join-Path (Resolve-Path $out) "CopyPanel.exe"
if (-not $NoShortcut) {
    $lnk = Join-Path ([Environment]::GetFolderPath("Desktop")) "Copy Panel iRA4235.lnk"
    $ws = New-Object -ComObject WScript.Shell
    $sc = $ws.CreateShortcut($lnk); $sc.TargetPath = $exe; $sc.WorkingDirectory = Split-Path $exe
    $sc.IconLocation = "$exe,0"; $sc.Description = "Copy Panel Canon iR-ADV 4235 - Griya Copy"; $sc.Save()
    Write-Host "Shortcut: $lnk"
}
Write-Host "EXE: $exe" -ForegroundColor Green
