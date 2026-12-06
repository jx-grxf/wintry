<div align="center">

<img src="docs/icon.png" width="128" height="128" alt="Wintry icon">

# Wintry

Snow, string lights and fireworks for macOS and Windows 11. Free, open source, drawn on the GPU at your display's refresh rate.

[![Release](https://img.shields.io/github/v/release/jx-grxf/wintry?label=release)](https://github.com/jx-grxf/wintry/releases/latest)
![macOS 14+](https://img.shields.io/badge/macOS-14%2B-111111)
![Windows 11](https://img.shields.io/badge/Windows-11-0078D4)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

**[Download for macOS](https://github.com/jx-grxf/wintry/releases/latest/download/Wintry-0.2.3.dmg)** · **[Download for Windows 11 (x64)](https://github.com/jx-grxf/wintry/releases/latest/download/Wintry-0.2.3-win-x64-Setup.exe)** · [Windows 11 ARM64](https://github.com/jx-grxf/wintry/releases/latest/download/Wintry-0.2.3-win-arm64-Setup.exe) · [Windows docs](windows/README.md) · [All releases](https://github.com/jx-grxf/wintry/releases) · [Architecture](ARCHITECTURE.md) · [Report an issue](https://github.com/jx-grxf/wintry/issues/new)

</div>

> [!TIP]
> Drag a window and the snow on top of it slides off. Shake the pointer left and right to whip up a flurry.

<p align="center">
  <img src="docs/screenshots/panel.png" width="340" alt="Wintry's menu bar panel with switches for snow, menu bar lights, Dock lights and the pointer effect, a fireworks button and the snowfall slider">
</p>

## What it does

**Snow**
- Flakes fall in depth: small and soft far away, larger crystals up front, a few out-of-focus flakes drifting past.
- Wind with gusts that sweep across the screen.
- Snow settles on top of windows and along the bottom of the screen. A ragged layer with icicles hangs from the menu bar.
- Move or close a window and its snow falls off in clumps that can land again further down.
- The pointer pushes flakes aside and sweeps settled snow away.
- Shows above everything, above windows only, or on the desktop behind them.

**String lights**
- Along the menu bar on every screen and along the Dock, following it when it grows or shrinks.
- C9 or C7 bulbs, Edison bulbs with a glowing filament, fairy lights or glass globes in six colour sets: steady, twinkle, wave, chase or alternate.
- Lit bulbs throw coloured light onto the menu bar and the windows below. Now and then one flickers like a loose contact.
- Bulbs swing away or fade when the pointer comes close.
- Cable colour, thickness, swag width and depth.

**New Year**
- Fireworks over every screen at midnight on New Year's Eve: peonies, rings, willows, palms and crackling glitter, with a finale.
- A countdown to midnight in the menu bar panel on December 31.
- Launch a show any time from the panel, with ⌃⌥⌘F or from Shortcuts.

**Pointer**
- Snowfall, sparkles, confetti, a comet or fireworks that follow the pointer. They only run while it moves.

**Menu bar panel and Settings**
- Click a tile's symbol to switch snow, lights or the pointer; click the tile for its quick controls.
- Every preview in Settings runs the overlay's own renderer, so it looks exactly like the real thing.

**Shortcuts**
- Actions for the Shortcuts app: Set Snow, Set Lights, Start Snowstorm, Launch Fireworks and Pause Wintry. A snowstorm runs for as long as you ask and then returns to your own settings.
- Global keyboard shortcuts for snow, lights, pause and fireworks, all changeable in Settings.

**Light on the machine**
- One Metal draw call per overlay. Simulation and drawing run on their own thread, never on the main thread.
- Overlays run at 60 Hz by default; Settings offers the display maximum (120 or 144 Hz) or 30 Hz. The rate drops when nothing moves, and steady lights draw once and stop.
- Power saving halves the snow and caps at 30 Hz: always, on battery, or on low battery and in Low Power Mode.
- Settings → Energy shows the frame rate and the CPU and memory Wintry uses, measured live.
- Snow renders at half the Retina resolution. Overlays with nothing to draw give their buffers back.
- Everything pauses while the displays sleep.

**Privacy**
- The only network request is the update check against this repository's releases, which you can turn off in Settings.
- Settings stay in `UserDefaults` on your Mac.
- Snow on windows reads window positions from the public window list and needs no permission.
- Dock lights need Accessibility access, used only to read the Dock's position and size.

<table>
  <tr>
    <td><img src="docs/screenshots/settings-snow.png" alt="Snow settings with a live preview, presets and sliders"></td>
    <td><img src="docs/screenshots/settings-new-year.png" alt="New Year settings with a fireworks preview, midnight show and countdown switches"></td>
  </tr>
  <tr>
    <td><img src="docs/screenshots/settings-menu-bar.png" alt="Menu bar light settings with a live preview of the string"></td>
    <td><img src="docs/screenshots/settings-about.png" alt="About page with the app icon, version and links"></td>
  </tr>
</table>

## Install

1. Download [`Wintry-0.2.3.dmg`](https://github.com/jx-grxf/wintry/releases/latest/download/Wintry-0.2.3.dmg).
2. Open it and drag Wintry into Applications.
3. Open Wintry. A short welcome lets you pick what to turn on.

Wintry is signed with a Developer ID and notarized by Apple. It lives in the menu bar: click the snowflake for the panel, the gear opens Settings. New versions arrive through the built-in updater.

## Requirements

- macOS 14 Sonoma or later. On macOS 26 the panel, the welcome and the app icon use Liquid Glass.
- To build: Xcode 26 or later.

## Keyboard shortcuts

| Shortcut | Action |
|---|---|
| ⌃⌥⌘S | Snow on or off |
| ⌃⌥⌘L | Lights on or off |
| ⌃⌥⌘P | Pause everything |
| ⌃⌥⌘F | Launch or stop fireworks |

## Development

```sh
swift build
swift test
script/build-app.sh && open build/Wintry.app
```

- `WINTRY_NEW_YEAR_IN=10 build/Wintry.app/Contents/MacOS/Wintry` moves midnight to ten seconds after launch, to try the countdown and the show.
- `WINTRY_MAX_FPS=60` caps the frame rate, which helps when comparing power use.
- `script/release.sh` builds the DMG, notarizes and staples it and writes the signed `appcast.xml`. It needs a Developer ID certificate, a `notarytool` keychain profile and the Sparkle key.

How the overlays, the render thread and the window tracking fit together is described in [ARCHITECTURE.md](ARCHITECTURE.md).

## License

MIT. See [LICENSE](LICENSE). Made in Austria by [Johannes Grof](https://github.com/jx-grxf).
