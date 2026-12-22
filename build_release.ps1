# Builds, tests, and publishes NirSync Release binaries (win-x64).
# If Inno Setup 6 is installed, also compiles installer/NirSync-Setup-0.5.1.exe.

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $Root

Write-Host "==> Restoring & building NirSync (Release)..." -ForegroundColor Cyan
dotnet build NirSync.sln -c Release

Write-Host "==> Running unit tests..." -ForegroundColor Cyan
dotnet test NirSync.sln -c Release --no-build --verbosity minimal

Write-Host "==> Publishing NirSync.App..." -ForegroundColor Cyan
dotnet publish src/NirSync.App/NirSync.App.csproj -c Release -r win-x64 --self-contained false -o publish/app

Write-Host "==> Publishing NirSync.Probe..." -ForegroundColor Cyan
dotnet publish src/NirSync.Probe/NirSync.Probe.csproj -c Release -r win-x64 --self-contained false -o publish/probe

$isccPaths = @(
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)
$iscc = $isccPaths | Where-Object { Test-Path $_ } | Select-Object -First 1
if ($iscc) {
    Write-Host "==> Building Windows installer with Inno Setup..." -ForegroundColor Cyan
    & $iscc installer/NirSync.iss
    Write-Host "Installer ready at: installer\output\" -ForegroundColor Green
} else {
    Write-Host "Note: Inno Setup 6 not found. Portable Release app is ready at: publish\app\NirSync.exe" -ForegroundColor Yellow
}
