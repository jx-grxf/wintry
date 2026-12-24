# Wintry

Snow, string lights, pointer effects and New Year fireworks drawn over the desktop. Two native apps, one version number:

- **macOS** (`Sources/Wintry`): Swift package, SwiftUI/AppKit, Metal, Sparkle updates. macOS 14+, building needs Xcode 26+.
- **Windows 11** (`windows/`): C#/.NET 8, WinUI 3, Direct3D 11, Velopack updates.

How overlays, render thread, window tracking and updates work: [ARCHITECTURE.md](ARCHITECTURE.md) for macOS, [windows/README.md](windows/README.md) for Windows.

## Commands

| Task | Command |
|---|---|
| Build and test (macOS) | `swift build`, `swift test`; one suite: `swift test --filter HeightfieldTests` |
| App bundle | `script/build-app.sh && open build/Wintry.app` |
| CPU, memory, wakeups of the running app | `script/measure.sh [seconds]`; for hours: `script/soak.sh [hours]` |
| Windows scenes and policies, on any OS | `cd windows && dotnet test Wintry.Tests -c Release` |

The Windows app itself builds only on Windows with Visual Studio's `msbuild`. `dotnet build Wintry.sln` fails there because the PRI task is missing. Without a Windows machine, open a pull request: **Windows CI** builds, tests, publishes and launches the app.

There is no CI for the Mac app; run `swift test` before pushing changes to it.

Environment variables for trying things out: `WINTRY_NEW_YEAR_IN=10` moves midnight to ten seconds after launch, `WINTRY_MAX_FPS=30` caps the frame rate, `WINTRY_DEBUG=1` writes a trace (Windows only).

## Where things are

| | macOS | Windows |
|---|---|---|
| Scenes (snow, lights, pointer, fireworks) | `Snow/`, `Lights/`, `Pointer/`, `Fireworks/` | `Wintry.Core/*Scene.cs` |
| Shader source and sprite layout | `Engine/Shaders.swift`, `Engine/Sprite.swift` | `Wintry.Core/Shaders.cs`, `Sprite.cs` |
| Settings model | `App/Settings.swift` | `Wintry.Core/Settings.cs` |
| Overlay windows and frame loop | `App/OverlayManager.swift`, `Engine/` | `Wintry/Engine/` |
| Full screen, power, input, updates | `System/` | `Wintry/System/` |
| Panel, settings, welcome | `UI/` | `Wintry/UI/` |

Scenes, shaders and settings are ported by hand, not shared. A change to how something looks or behaves usually needs both sides; say so in the commit or PR when only one side changes.

## Rules that broke something before

**macOS rendering**
- Frames can arrive on the render thread and the main thread at once. Touch a scene only under `frameLock` in `OverlaySurface`.
- The render thread gets settings, windows, cursor and power state from `SharedState`. No WindowServer call per frame; each one is a round trip.
- Update snow piles in place through `piles.values`. Mutating the dictionary while iterating its keys crashed long sessions.
- Fireworks sparks need their own sprite kind. The additive glow writes alpha 0, which WindowServer drops on a transparent window.
- `Sprite` is 64 bytes and must match the shader struct; a test checks the stride.
- Settings and the welcome open in a panel that doesn't activate the app. Switching the activation policy stalls WindowServer and drops frames.

**macOS bundle**
- `script/build-app.sh` replaces what Xcode would do: it stamps the real SDK version (without it macOS shows the old look), compiles the icon, generates the App Intents metadata and signs Sparkle inside out. `swift run` has none of that.
- Ad-hoc signing changes the signature on every build, and macOS then forgets the Accessibility grant that Dock lights need.

**Windows**
- Overlays need `WS_EX_LAYERED` together with `WS_EX_TRANSPARENT`. Without it a full-screen overlay swallows every click.
- Publishing must include `Wintry.pri`, or the app crashes at launch. CI checks the file and starts the app.
- Restore runs in locked mode; commit `packages.lock.json` with every package change.

## Releases

The steps are in [windows/README.md](windows/README.md#release) and cover both platforms. Only release when asked to.

- `VERSION` is the only version source for both apps, but the download links in `README.md` and `windows/README.md` carry the version in the file name. Update them in the same commit: `grep -rn "$(cat VERSION)" README.md windows/README.md` before the bump.
- Create the GitHub release together with the DMG and `appcast.xml`, and let that create the tag. A pushed `v*` tag starts **Windows Release**, which would otherwise publish a latest release without the Mac files and break Mac updates.

## Conventions

English for code, UI text, docs and commits. Conventional Commits, with `(macos)`, `(windows)` or `(ci)` as scope when it touches one side.
