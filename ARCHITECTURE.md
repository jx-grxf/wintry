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

`WindowTracker` scans the on-screen window list a few times per second and re-reads the
windows it already knows by ID at 30 Hz, so a pile reacts as soon as its window starts moving.
For each window it keeps only the parts of the top edge that no window in front covers.
Windows that touch the menu bar are skipped.

Settled snow is a `Heightfield` per surface: column heights 3 pt wide, capped near the
corners, relaxed so steep steps slide into their neighbours. When a window moves or closes,
its columns turn into falling clumps that can land again elsewhere.
