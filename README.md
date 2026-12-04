<div align="center">

<img src="docs/icon.png" width="128" height="128" alt="Wintry icon">

# Wintry

Snow, string lights and pointer effects for the Mac desktop, drawn on the GPU at your display's refresh rate.

[![Release](https://img.shields.io/github/v/release/jx-grxf/wintry?label=release)](https://github.com/jx-grxf/wintry/releases/latest)
![macOS 14+](https://img.shields.io/badge/macOS-14%2B-black)
![Swift](https://img.shields.io/badge/Swift-6-orange)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)

[Download](https://github.com/jx-grxf/wintry/releases/latest) · [Architecture](ARCHITECTURE.md) · [Report an issue](https://github.com/jx-grxf/wintry/issues/new)

</div>

> [!TIP]
> Shake the pointer left and right to whip up a flurry. Drag a window and the snow on it slides off.

<p align="center">
  <img src="docs/screenshots/panel.png" width="320" alt="Wintry's menu bar panel with switches for snow, menu bar lights, Dock lights and the pointer effect">
</p>

## What it does

**Snow**
- Flakes fall in depth: small and soft far away, larger crystals up front, a few out-of-focus flakes passing close by.
- Wind with gusts that sweep across the screen.
- Snow settles on top of windows and at the bottom of the screen, and a ragged layer with icicles hangs along the menu bar.
- Move or close a window and its snow falls off in clumps that can land again further down.
- The pointer pushes flakes aside and sweeps settled snow away.
- Placement above everything, above windows only, or on the desktop behind them.

**String lights**
- Along the menu bar on every screen and along the Dock, which they follow when it grows or shrinks.
- Classic C9 bulbs, fairy lights or glass globes; six colour sets; steady, twinkle, wave, chase or alternate.
- Bulbs swing away or fade when the pointer comes close.
- Cable colour, thickness, swag width and depth are adjustable, with a live preview in Settings.

**Pointer effects**
- Snowfall, sparkles, confetti or a comet trail. They only run while the pointer moves.

**Light on the machine**
- One Metal draw call per overlay; simulation and drawing run on their own thread, never on the main thread.
- Frame rate follows the display (up to 120 or 144 Hz) and drops when nothing moves. Steady lights draw once and stop.
- Power saving halves the snow and caps at 60 Hz on battery or in Low Power Mode, depending on your setting.
- Everything pauses while the displays sleep.

**Privacy**
- No network access. Settings stay in `UserDefaults`.
- Snow on windows reads window positions from the public window list; no permission needed.
- Dock lights need Accessibility access, used only to read the Dock's position and size.

<table>
  <tr>
    <td><img src="docs/screenshots/settings-snow.png" alt="Snow settings with a live preview, presets and sliders"></td>
    <td><img src="docs/screenshots/settings-menu-bar.png" alt="Menu bar light settings with a live preview of the string"></td>
  </tr>
  <tr>
    <td><img src="docs/screenshots/settings-general.png" alt="General settings: login, full-screen apps, power saving, permissions"></td>
    <td><img src="docs/screenshots/settings-about.png" alt="About page with the app icon and links"></td>
  </tr>
</table>

## Install

1. Download `Wintry-<version>.dmg` from the [latest release](https://github.com/jx-grxf/wintry/releases/latest).
2. Open it and drag Wintry into Applications.
3. The build is signed with a Developer ID but not yet notarized, so macOS blocks the first launch. Open Wintry once, then go to **System Settings → Privacy & Security** and click **Open Anyway**.

Wintry lives in the menu bar. Click the snowflake for the panel; the gear opens Settings.

### Build it yourself

```sh
git clone https://github.com/jx-grxf/wintry.git
cd wintry
script/build-app.sh
open build/Wintry.app
```

`script/package-dmg.sh` builds the signed DMG (needs `brew install create-dmg` and a Developer ID certificate).

## Requirements

- macOS 14 Sonoma or later. On macOS 26 and later the app icon uses Liquid Glass.
- Xcode 16 or later to build.

## Keyboard shortcuts

| Shortcut | Action |
|---|---|
| ⌃⌥⌘S | Snow on or off |
| ⌃⌥⌘L | Lights on or off |
| ⌃⌥⌘P | Pause everything |

All of them can be changed in Settings → Shortcuts.

## Development

```sh
swift build
swift test
swift run Wintry
```

`WINTRY_MAX_FPS=60 swift run Wintry` caps the frame rate, which helps when comparing power use.

How the overlays, the render thread and the window tracking fit together is described in [ARCHITECTURE.md](ARCHITECTURE.md).

## License

MIT. See [LICENSE](LICENSE).
