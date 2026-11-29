# Builds the MotionPad installer: self-contained publish -> Inno Setup compile.
# Usage (from anywhere):  powershell -ExecutionPolicy Bypass -File Installers\build_installer.ps1
# Requires: .NET 10 SDK, Inno Setup 6 (winget install JRSoftware.InnoSetup)
$ErrorActionPreference = 'Stop'

$installers = $PSScriptRoot
$repo = Split-Path $installers -Parent
$publishDir = Join-Path $installers 'build\publish'

$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'ISCC.exe not found - install Inno Setup 6 (winget install JRSoftware.InnoSetup).' }

$vigem = Join-Path $installers 'Drivers\ViGEmBus_1.22.0_x64_x86_arm64.exe'
if (-not (Test-Path $vigem)) {
    throw "Missing $vigem - download it from https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0"
}

if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }

Write-Host '==> Publishing MotionPad (Release, win-x64, self-contained)'
dotnet publish (Join-Path $repo 'MotionPad\MotionPad.csproj') -c Release -r win-x64 --self-contained true -o $publishDir -nologo -v q -clp:ErrorsOnly
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

Write-Host '==> Compiling installer'
& $iscc /Q (Join-Path $installers 'motionpad_installer.iss')
if ($LASTEXITCODE -ne 0) { throw "ISCC failed ($LASTEXITCODE)" }

Get-ChildItem (Join-Path $installers 'build\*_setup.exe') | Sort-Object LastWriteTime | Select-Object -Last 1 |
    ForEach-Object { Write-Host "==> Built $($_.FullName) ($([math]::Round($_.Length / 1MB, 1)) MB)" }
