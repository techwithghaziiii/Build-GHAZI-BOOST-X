# GHAZI BOOST X

Gaming performance & optimization suite for GameLoop / PUBG Mobile on Windows 10/11 x64.

## Status (honest)

| Component | State |
|---|---|
| Core library + xunit tests | Written. **Never compiled or run** (authoring sandbox has no .NET SDK and blocks NuGet). |
| WPF app (`src/GhaziBoostX.Desktop`) | Written: live CPU/GPU*/RAM/disk, thermal warnings, hardware tier, game profiles, Smart Boost (power plan + verified process priority), GameLoop detect/launch/close, cleaner, before/after benchmark + TXT/CSV/JSON export, Emergency Restore. **Never compiled** - expect a few compile errors on first build. |
| `GHAZI BOOST X.exe`, Setup.exe | **Not built yet.** Produced by `build.ps1` or the GitHub Actions workflow on Windows. |

\* GPU usage/temp/VRAM come from `nvidia-smi` (NVIDIA only). CPU temperature uses ACPI WMI and is often unavailable; then the UI says "not available".

## Not implemented (from the master spec)

PUBG graphics manager, FPS measurement, network tools, storage analyzer, crash analyzer, Windows Game Mode/startup manager, scheduler, tray icon, themes, splash/custom title bar, app icon. GameLoop detection is heuristic and unverified on real installs.

## Build (Windows, .NET 8 SDK)

```
./build.ps1
```
Outputs: `publish/GHAZI BOOST X.exe`, `dist/GHAZI BOOST X Setup.exe` (needs Inno Setup 6). Or push to GitHub: the workflow in `.github/workflows/build.yml` runs tests, publishes the single-file exe, builds the installer and uploads all three files.

## Safety design

- Runs as the normal user (`asInvoker`); no silent elevation.
- Every change is journaled (previous + new value) and reversible via Emergency Restore; failed reverts stay pending.
- Only verified processes (exe path inside the GameLoop folder) are ever touched; cleaner only scans fixed cache folders, skips files <1h old and locked files.
- Nothing is faked: missing sensors show "not available"; FPS is never displayed.
