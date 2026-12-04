<div align="center">

<img src="docs/icon.png" width="128" height="128" alt="Wintry icon">

# Wintry

Snow, string lights and pointer effects for the Mac desktop, drawn on the GPU at your display's refresh rate.

![macOS 14+](https://img.shields.io/badge/macOS-14%2B-black) ![Swift](https://img.shields.io/badge/Swift-6-orange) ![License: MIT](https://img.shields.io/badge/license-MIT-blue)

</div>

> [!TIP]
> Shake the pointer left and right to whip up a flurry. Drag a window and the snow on it slides off.

## What it does

**Snow**
- Flakes fall in depth: small and soft far away, larger crystals up front, a few out-of-focus flakes passing close by.
- Wind with gusts that sweep across the screen.
- Snow settles on top of windows and at the bottom of the screen. Move or close a window and its snow falls off in clumps.
- The pointer pushes flakes aside and sweeps settled snow away.
- Placement above everything, above windows only, or on the desktop behind them.

**String lights**
- Along the menu bar and the Dock, on every screen.
- Classic C9 bulbs, fairy lights or glass globes; six colour sets; steady, twinkle, wave, chase or alternate.
- Bulbs swing away or fade when the pointer comes close.
- Cable colour, thickness, swag width and depth are adjustable.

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

## Install

Build it yourself for now:

```sh
git clone https://github.com/jx-grxf/wintry.git
cd wintry
script/build-app.sh
open build/Wintry.app
```

Wintry lives in the menu bar. Settings open from the snowflake icon or with ⌘, while the panel is open.

## Requirements

- macOS 14 Sonoma or later
- Xcode 16 or a Swift 6 toolchain to build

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
