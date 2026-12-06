<div align="center">

<img src="Wintry/Assets/AppIcon.png" width="100" alt="Wintry icon">

# Wintry for Windows

Snow, string lights and fireworks for the Windows 11 desktop.

[Download](https://github.com/jx-grxf/wintry/releases) · [macOS version](../README.md) · [Report an issue](https://github.com/jx-grxf/wintry/issues/new)

</div>

## Install

On Windows 11, download the **win-x64** or **win-arm64** installer from a
release that includes Windows assets. The portable ZIP contains the same app.
Extract the whole ZIP and open `Wintry.exe`. The app and its runtime ship together. The Windows installers are unsigned.

Click the snowflake by the clock to open Wintry. If it is out of sight, open
the taskbar’s hidden icons menu. The welcome tour lets you pick what runs
and set Wintry to start when you sign in.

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

## Build and test

Use Windows 11, the .NET 8 SDK and a Windows SDK with the desktop development
tools. GitHub Actions uses `windows-latest`.

From the repository root in PowerShell:

```powershell
Set-Location windows
dotnet restore Wintry.sln --locked-mode
dotnet build Wintry.sln -c Release --no-restore
dotnet test Wintry.Tests -c Release --no-build --no-restore
dotnet publish Wintry -c Release -r win-x64 --self-contained true -p:RestoreLockedMode=true -o artifacts/win-x64
artifacts/win-x64/Wintry.exe
```

For ARM64, use `-r win-arm64 -p:Platform=ARM64`. The portable tests also run on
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

Push the `v` tag matching [VERSION](../VERSION) or run **Windows Release** for
an existing tag. The workflow publishes x64 and ARM64, builds Velopack
installers, creates portable ZIPs and attaches them to the shared GitHub
release. Each architecture has its own update channel and feed. Attach the
macOS DMG and appcast to the same tag. If the Windows workflow has already
created the release, use `gh release upload` for the macOS files.

To package a local x64 publish with the same Velopack version from the `windows` directory:

```powershell
dotnet tool install vpk --version 1.2.161 --tool-path artifacts/tools
$version = (Get-Content ../VERSION -Raw).Trim()
artifacts/tools/vpk.exe pack --packId Wintry-win-x64 --packTitle Wintry --packVersion $version --packDir artifacts/win-x64 --mainExe Wintry.exe --runtime win-x64 --channel win-x64 --outputDir Releases --icon Wintry/Assets/Wintry.ico
```

MIT. See [LICENSE](../LICENSE).
