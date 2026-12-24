<div align="center">

<img src="Wintry/Assets/AppIcon.png" width="100" alt="Wintry icon">

# Wintry for Windows

Snow, string lights and fireworks for the Windows 11 desktop.

[Download (x64)](https://github.com/jx-grxf/wintry/releases/latest/download/Wintry-0.2.3-win-x64-Setup.exe) · [Download (ARM64)](https://github.com/jx-grxf/wintry/releases/latest/download/Wintry-0.2.3-win-arm64-Setup.exe) · [macOS version](../README.md) · [Report an issue](https://github.com/jx-grxf/wintry/issues/new)

</div>

## Install

1. Download the **x64** installer for most PCs, or **ARM64** for Snapdragon
   laptops and Windows on a Mac with Apple silicon.
2. Run it. The installers aren't code-signed, so Windows shows
   **Windows protected your PC**: click **More info**, then **Run anyway**.
   If Edge holds the download back, open its **…** menu, choose **Keep**,
   then **Keep anyway**.
3. The welcome tour lets you pick what runs and set Wintry to start when you
   sign in.

Prefer no installer? The portable ZIP on each release holds the same app.
Extract the whole ZIP and open `Wintry.exe`. The app and its runtime ship
together.

Click the snowflake by the clock to open Wintry. If it is out of sight, open
the taskbar’s hidden icons menu.

## What it does

- Move a window to slide the snow off its top edge. Shake the pointer to
  whip up a flurry.
- Hang lights along the top of each display or along the taskbar, including
  secondary taskbars. Steady strings stop drawing once the bulbs settle.
- Choose one of five pointer trails and launch fireworks from the tray.
  Wintry can count down on December 31 and launch a show at midnight.
- Set the refresh limit, power saving and full-screen behavior in Settings.
  Full-screen videos hide only their monitor; exclusive Direct3D games pause
  everything for zero GPU/CPU overhead.

Settings live in `%LOCALAPPDATA%\Wintry\settings.json`. Wintry reads public
window positions and listens for mouse movement to draw the effects. It
keeps those positions in memory. The installed app checks GitHub Releases
for updates. You can turn off automatic checks in General or About.

| Default shortcut | Action |
| --- | --- |
| Ctrl+Alt+Win+S | Toggle snow |
| Ctrl+Alt+Win+L | Turn top lights on or both strings off |
| Ctrl+Alt+Win+P | Pause or resume |
| Ctrl+Alt+Win+F | Launch or stop fireworks |

In a Windows VM on a Mac, the Mac version of Wintry catches these keys first.
To quit Wintry with the keyboard alone, press **Ctrl+Esc**, type
`cmd`, press Enter and run `taskkill /f /im Wintry.exe`.

## Build and test

Use Windows 11, the .NET 8 SDK and Visual Studio (or its Build Tools) with the
Windows SDK. GitHub Actions uses `windows-latest`. The app needs Visual Studio's
`msbuild`: `dotnet build` and `dotnet publish` lack the task that generates
`Wintry.pri`.

From the repository root in a Developer PowerShell:

```powershell
Set-Location windows
dotnet restore Wintry.sln --locked-mode
msbuild Wintry.sln /p:Configuration=Release /m
dotnet test Wintry.Tests -c Release --no-build --no-restore
msbuild Wintry/Wintry.csproj /t:Build,Publish /p:Configuration=Release /p:Platform=x64 /p:RuntimeIdentifier=win-x64 /p:SelfContained=true "/p:PublishDir=$PWD/artifacts/win-x64/"
artifacts/win-x64/Wintry.exe
```

For ARM64, use `/p:Platform=ARM64 /p:RuntimeIdentifier=win-arm64`. The portable tests also run on
macOS and Linux. The shader compiler test runs on Windows.

Set `$env:WINTRY_NEW_YEAR_IN = "10"` before launch to bring midnight forward
to ten seconds after startup. Set `$env:WINTRY_MAX_FPS = "30"` to cap overlay
rendering for measurements.

Set `$env:WINTRY_DEBUG = "1"` to write a trace to
`%LOCALAPPDATA%\Wintry\debug.log`. It records when overlays hide for a
full-screen window (with the window's class and title), display changes, power
events and renderer errors.

## Architecture

`Wintry.Core` holds the settings, scenes, heightfield, occlusion math and
HLSL. Scene coordinates are y-up DIPs. The Windows host converts physical
screen coordinates separately for each display, including displays with
negative origins and different scaling.

`Wintry` uses one D3D11 device with hardware acceleration and WARP fallback.
Each overlay steps its scene off the UI thread and submits one instanced
draw into a premultiplied DXGI swapchain. DirectComposition attaches the
output to a non-activating Win32 window. Idle surfaces give back their
full-size buffers. WinUI previews use the same scene code and sprite shader
via `SwapChainPanel`.

The tray and settings use WinUI 3 and the Windows shell. Snow tracks DWM
window bounds with a 2 Hz idle scan and faster updates during window moves.
Desktop placement uses Explorer’s desktop window when available and falls
back to the bottom of the window stack.

## Release

Every release carries both platforms. The macOS updater and the README links
read `releases/latest`, so a release without the DMG and `appcast.xml` breaks
macOS downloads and updates.

1. Bump [VERSION](../VERSION), commit and push to `main`, and wait for
   **Windows CI**.
2. Run `script/release.sh` on a Mac for the notarized DMG and `appcast.xml`.
3. Create the release with the macOS files:
   `gh release create vX.Y.Z dist/Wintry-X.Y.Z.dmg dist/appcast.xml --target main --title "Wintry X.Y.Z" --notes-file notes.md`.
   The new tag starts **Windows Release**, which publishes x64 and ARM64,
   builds Velopack installers and portable ZIPs and attaches them to the same
   release. Each architecture has its own update channel and feed.

To rebuild the Windows files for an existing tag, run **Windows Release** by
hand with that tag.

To package a local x64 publish with the same Velopack version from the `windows` directory:

```powershell
dotnet tool install vpk --version 1.2.161 --tool-path artifacts/tools
$version = (Get-Content ../VERSION -Raw).Trim()
artifacts/tools/vpk.exe pack --packId Wintry-win-x64 --packTitle Wintry --packVersion $version --packDir artifacts/win-x64 --mainExe Wintry.exe --runtime win-x64 --channel win-x64 --outputDir Releases --icon Wintry/Assets/Wintry.ico
```

MIT. See [LICENSE](../LICENSE).
