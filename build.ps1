# Local build on Windows (needs .NET 8 SDK; Inno Setup 6 optional for the installer).
$ErrorActionPreference = "Stop"
dotnet test tests/GhaziBoostX.Core.Tests -c Release
dotnet publish src/GhaziBoostX.Desktop -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
$iscc = "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
if (Test-Path $iscc) { & $iscc installer\GhaziBoostX.iss } else { Write-Warning "Inno Setup not found: installer skipped." }
Write-Host "Done. See publish\ and dist\"
