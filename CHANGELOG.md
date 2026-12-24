# Changelog

ImPatch's notable changes, newest first. Versions follow
[Semantic Versioning](https://semver.org/). Before 1.0 a minor version may
change the API.

## Unreleased

### Added

- `FrameGuard`: tells an app when a finished ImGui frame is the picture
  already on the screen, so it can skip the renderer and the present and
  leave the GPU idle. It covers everything ImGui drew, not only the canvas.
  An app that doesn't use it runs as before.
  See [docs/frame-and-threads.md](docs/frame-and-threads.md#a-frame-that-looks-like-the-last).

### Fixed

- Some hanging links never stopped swinging, so an app that redraws while
  `GetLinkSwing` is above zero never stopped redrawing. A link that doubles
  back could stop with a small fold a few pixels off its curve; and one far
  from the grid's origin, or swinging slowly, swayed for good, its damping
  lost to rounding. A link still off its curve once any swing would have died
  down (6.5 seconds with the default style) is now eased onto it.

## 0.1.0 (2026-12-23)

The first version: imnodes ported to C#, with cable features of its own.
Tagged `v0.1.0`; not published to NuGet yet.

### The port

- All of [imnodes](https://github.com/Nelarius/imnodes) at commit b2ec254,
  drawing through Hexa.NET.ImGui 2.2.9: contexts and editor contexts, the
  style and IO, the colour, style and attribute-flag stacks, the canvas,
  nodes, title bars, attributes and pins, links (made from either end,
  dropped, detached, clicked and box-selected), panning, the selection, the
  depth order and the minimap.
- Not ported: the INI save and load. The app keeps its node positions.
- The API is shaped for C#: ids come back through `out` parameters and
  selections into a span, modifiers are a `ModifierKey`, and misuse that
  imnodes asserts on throws in a Debug build.
  See [docs/differences-from-imnodes.md](docs/differences-from-imnodes.md).

### Where it behaves differently from imnodes

- The mouse is the canvas's only while the canvas's window is hovered, or
  while a drag begun on the canvas goes on. In imnodes it was the canvas's
  whenever the canvas had the focus, so a click on a window over the canvas
  also reached it.
- Where nodes overlap, only the top node takes the mouse, even over a
  control in the node beneath, given the nodes are begun in the order
  `GetNodeSubmissionOrder` returns.
- Each link takes its thickness when it is submitted, as it takes its
  colours. imnodes read one thickness for every link when the editor ended.
  A style left alone draws as imnodes did.

### Cable features

Each is off until the app asks for it.
See [docs/cable-features.md](docs/cable-features.md).

- An outline under each link (`ImPatchStyleVar.LinkOutlineThickness`), in
  a colour of its own for each state (`ImPatchCol.LinkOutline`,
  `LinkOutlineHovered`, `LinkOutlineSelected`), so a link the colour of the
  canvas still shows.
- Click-click links: a click on a pin holds a link until a click on
  another pin makes it (`ImPatchIO.HoldLinksOnClick`, `IsLinkHeld`).
- Bend points: a link passes through points the app keeps, and the user
  adds, drags and removes them (`ImPatchIO.EditableLinkPoints`,
  `GetLinkPointEdits`).
- Loose links: a link let go of on empty canvas stays, ending in a plug
  that can be picked up again (`LooseLink`, `ImPatchIO.LooseLinkEnds`,
  `IsLinkLeftLoose`).
- Junctions: a link branches from a point on another link from the same
  output (`LinkJunction`, `ImPatchIO.LinkBranchModifier`,
  `IsLinkBranching`).
- Labels on links and beside pins (`SetNextLinkLabel`, `SetNextPinLabel`).
- Sag: links hang like cables (`ImPatchStyle.LinkSlack`).
- Swing: hanging links swing like ropes when their ends move
  (`ImPatchIO.SwingingLinks`), and the app can carry the swing on, settle
  it or read it (`CarryLinkSwing`, `SettleLinks`, `GetLinkSwing`).
- A shake: `ShakeLinks` sets every hanging link flailing until it drops
  back into place, for a window coming back from minimised, say.
- A frame ImGui skips, such as a minimised window's, moves nothing, so
  links at rest stay at rest. A carry, settle or shake asked for on that
  frame waits for the next frame laid out.
- `GetLinkCurvePoint`: where a link's curve runs, to place things on it.

### Frame, threads and allocation

- Once its pools are warm, a frame allocates nothing on the managed heap,
  so ImPatch never makes the garbage collector pause an app with real-time
  threads. See [docs/frame-and-threads.md](docs/frame-and-threads.md).

### Packaging and checks

- NuGet metadata, with Hexa.NET.ImGui pinned to exactly `[2.2.9]`: ImPatch
  reorders ImGui's draw channels through Hexa's raw structs, so another
  version's layouts could corrupt the draw list. The package carries both
  licences, the README, the XML docs and Source Link symbols.
- An XML doc comment on every public member, checked by the build.
- Tests run headless. The oracle replays a scripted session frame by frame
  against recordings of native imnodes, bit for bit, with a set of
  recordings for each maker of CPU (Intel and AMD).
- CI on Windows builds, tests and packs (in Release) on every push.
