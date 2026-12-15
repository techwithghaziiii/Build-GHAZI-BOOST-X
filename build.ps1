# Build GHAZI BOOST X on Windows (requires .NET 8 SDK; Inno Setup 6 is optional).
$ErrorActionPreference = "Stop"
Set-Location -LiteralPath $PSScriptRoot

$publishDir = Join-Path $PSScriptRoot "publish"
$distDir = Join-Path $PSScriptRoot "dist"
$exePath = Join-Path $publishDir "GHAZI BOOST X.exe"
$installerPath = Join-Path $distDir "GHAZI BOOST X Setup.exe"

New-Item -ItemType Directory -Force -Path $publishDir, $distDir | Out-Null

Write-Host "[1/3] Running unit tests..." -ForegroundColor Cyan
& dotnet test "tests/GhaziBoostX.Core.Tests" -c Release
if ($LASTEXITCODE -ne 0) { throw "Unit tests failed (exit code $LASTEXITCODE)." }

Write-Host "[2/3] Publishing self-contained Windows x64 application..." -ForegroundColor Cyan
& dotnet publish "src/GhaziBoostX.Desktop" -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -o $publishDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit code $LASTEXITCODE)." }
if (-not (Test-Path -LiteralPath $exePath)) { throw "Expected executable was not produced: $exePath" }

Write-Host "[3/3] Building installer (when Inno Setup 6 is installed)..." -ForegroundColor Cyan
$isccCandidates = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path -LiteralPath $_) }

if ($isccCandidates.Count -gt 0) {
    & $isccCandidates[0] "installer/GhaziBoostX.iss"
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed (exit code $LASTEXITCODE)." }
    if (-not (Test-Path -LiteralPath $installerPath)) { throw "Installer compiler finished but expected file was not found: $installerPath" }
    Write-Host "Installer created: $installerPath" -ForegroundColor Green
} else {
    Write-Warning "Inno Setup 6 not found. The standalone EXE was built, but the installer was skipped."
}

Write-Host "Standalone EXE: $exePath" -ForegroundColor Green
Write-Host "Build completed." -ForegroundColor Green
