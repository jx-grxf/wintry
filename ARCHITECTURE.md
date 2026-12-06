# Architecture

## Overlays

Each feature draws into borderless, click-through windows (`OverlayWindow`) that hold a
`CAMetalLayer`:

| Feature | Windows |
|---|---|
| Snow | one per screen, full size |
| Menu bar lights | one strip per screen along the menu bar |
| Dock lights | one strip along the Dock's icon row |
| Pointer effect | one per screen, full size |
| Fireworks | one per screen, full size, only while a show runs |

`OverlayManager` only rebuilds windows on structural changes (a feature switched on or off,
placement, screens, Dock position). Sliders reach the renderer through `SharedState`.

## Rendering

All shapes are instanced quads from one pipeline (`Shaders.swift`): soft flakes, crystals,
snow-pile columns, bulbs, glows, sparkles and rounded rectangles. A frame is a single
`drawPrimitives` call. The shader source is compiled at launch, so `swift build` needs no
Metal toolchain.

Every surface has a `CAMetalDisplayLink` on the shared `RenderThread`. A scene reports what
it needs after each step:

- `animating`: full display rate
- `ambient(fps:)`: a low rate for twinkling lights
- `still`: keep the current picture and pause
- `idle`: clear and pause

Paused surfaces wake from the main thread's mouse monitors when the pointer comes close.

## Snow on windows

`WindowTracker` scans the on-screen window list twice per second. Each call is a round trip
to WindowServer, so it switches to 30 Hz only while the mouse drags or the list keeps changing,
and then re-reads the windows it already knows by ID; a pile reacts as soon as its window
starts moving.

Surfaces keep two drawables. Snow renders at half the Retina resolution, and a surface with
nothing to draw shrinks its drawable to one pixel until it wakes, which returns its buffers.
Any process that draws with Metal also carries about 75 MB of GPU driver memory after its
first frame; `script/measure.sh` reports the total.
For each window it keeps only the parts of the top edge that no window in front covers.
Windows that touch the menu bar are skipped.

Settled snow is a `Heightfield` per surface: column heights 3 pt wide, capped near the
corners, relaxed so steep steps slide into their neighbours. When a window moves or closes,
its columns turn into falling clumps that can land again elsewhere.

## Fireworks

`FireworksScene` launches rockets for the length of a show, bursts them into sparks
with drag and gravity, and goes idle once the last spark has faded. Sparks use their own
sprite kind: the additive glow used on the bulbs writes alpha 0, which WindowServer
drops on a transparent window, so fireworks carry their brightest channel as alpha.

`AppModel` schedules a timer for the next New Year's midnight and reschedules it after
sleep and clock changes. A Mac that wakes more than 15 minutes after midnight skips the
show.

## Updates and Shortcuts

Sparkle reads `appcast.xml` from the latest GitHub release; `script/release.sh` signs it
with the EdDSA key in the login keychain. The App Intents in `Intents.swift` reach
Shortcuts through `Metadata.appintents`, which Xcode would generate in a build phase.
`script/build-app.sh` runs the same `appintentsmetadataprocessor` on the constant values
SwiftPM already writes. A snowstorm from Shortcuts is an override in
`effectiveSettings` and never saved.
