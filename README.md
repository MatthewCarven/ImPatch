# ImPatch

A node editor for [Dear ImGui](https://github.com/ocornut/imgui) in C#: nodes,
pins and the cables between them, with cables you can colour, bend, leave
loose, branch, label, hang and swing.

ImPatch began as a port of [imnodes](https://github.com/Nelarius/imnodes)
(commit b2ec254) to C#, drawing through
[Hexa.NET.ImGui](https://github.com/HexaEngine/Hexa.NET.ImGui). With its
additions off, which is the default, it draws the same pixels and reports
the same events as imnodes did, except for one imnodes bug it fixes (below).
The tests check that against recordings of native imnodes. On top of that,
the app can switch on the cable features one by one.

It works in immediate-mode style. The app keeps its own nodes and links and
submits them every frame. ImPatch reports what the user did (a link made,
one destroyed, a bend point dragged), and the app changes its own data.
ImPatch keeps no copy of the graph.

## Requirements

- .NET 10.
- Hexa.NET.ImGui **2.2.9** (Dear ImGui 1.92.2b, docking). The version is
  pinned: like imnodes, ImPatch reorders ImGui's draw channels inside the
  draw list's splitter, which C# reaches through Hexa's raw structs. Rerun
  the tests after any update.
- Use it from the thread that draws ImGui. Once its pools are warm, a frame
  allocates nothing, so ImPatch never makes the garbage collector pause an
  app with real-time threads.

## Getting it

There's no NuGet package yet. Add the repo as a git submodule and reference
the project:

```sh
git submodule add https://github.com/MatthewCarven/ImPatch external/ImPatch
git -C external/ImPatch checkout v0.1.0   # a release, rather than main
```

```xml
<ProjectReference Include="external\ImPatch\src\ImPatch\ImPatch.csproj" />
```

## A frame

```csharp
using Hexa.NET.ImGui;
using ImPatch;

// Once, after ImGui.CreateContext():
NodeEditor.CreateContext();

// Every frame, inside an ImGui window:
NodeEditor.BeginNodeEditor();

NodeEditor.BeginNode(1);
NodeEditor.BeginNodeTitleBar();
ImGui.TextUnformatted("Oscillator");
NodeEditor.EndNodeTitleBar();
NodeEditor.BeginOutputAttribute(2);
ImGui.TextUnformatted("out");
NodeEditor.EndOutputAttribute();
NodeEditor.EndNode();

NodeEditor.BeginNode(3);
NodeEditor.BeginNodeTitleBar();
ImGui.TextUnformatted("Filter");
NodeEditor.EndNodeTitleBar();
NodeEditor.BeginInputAttribute(4);
ImGui.TextUnformatted("in");
NodeEditor.EndInputAttribute();
NodeEditor.EndNode();

foreach (var link in links)
    NodeEditor.Link(link.Id, link.From, link.To);

NodeEditor.MiniMap();
NodeEditor.EndNodeEditor();

// After EndNodeEditor: what the user did.
if (NodeEditor.IsLinkCreated(out int from, out int to))
    links.Add(new(nextId++, from, to));
if (NodeEditor.IsLinkDestroyed(out int id))
    links.RemoveAll(l => l.Id == id);

// At exit:
NodeEditor.DestroyContext();
```

The API follows imnodes'. `NodeEditor` holds the calls, `ImPatchStyle` and
`ImPatchIO` the settings (`NodeEditor.GetStyle()`, `NodeEditor.GetIO()`), and
`ImPatchCol` and `ImPatchStyleVar` name the colours and sizes that
`PushColorStyle` and `PushStyleVar` change. These are imnodes' `ImNodesStyle`,
`ImNodesIO`, `ImNodesCol` and `ImNodesStyleVar`.

## What it adds to imnodes

Each feature is off until the app asks for it, so an app written for
imnodes gets imnodes' behaviour. The exception is the canvas's hover:
imnodes counted the mouse as the canvas's while the canvas was focused, so
a click on a window over it also reached the canvas underneath. ImPatch
counts it only while the canvas's window is hovered, or while a drag begun
on the canvas goes on.

| Feature | How the app asks for it |
|---|---|
| Where nodes overlap, only the top node takes the mouse, even where the node beneath has a control (imnodes let the click reach the control) | Begin the nodes in the order `GetNodeSubmissionOrder` gives |
| Thickness and an outline for each link | `ImPatchStyleVar.LinkThickness` and `LinkOutlineThickness`, `ImPatchCol.LinkOutline*`, pushed around `Link` |
| A colour for each link | `PushColorStyle(ImPatchCol.Link, ...)` around `Link` |
| Click-click patching: click a pin, move, click another pin | `ImPatchIO.HoldLinksOnClick`; `IsLinkHeld` |
| Bend points: a link passes through points the app keeps; the user adds, drags and removes them | The points as `Link`'s fourth argument; `ImPatchIO.EditableLinkPoints`; `GetLinkPointEdits`, `IsLinkPointHovered` |
| Loose links: a link dropped on empty canvas stays, ending in a plug | `LooseLink`; `ImPatchIO.LooseLinkEnds`; `IsLinkLeftLoose`, `IsLooseEndHovered` |
| Junctions: a link branches from a point on another link from the same output | A `LinkJunction` with `Link` or `LooseLink`; `ImPatchIO.LinkBranchModifier`; `IsLinkBranching` |
| Labels on links and beside pins | `SetNextLinkLabel`, `SetNextPinLabel`; `TryGetLinkLabelRect`, `TryGetPinLabelRect` |
| Sag: links hang like cables | `ImPatchStyle.LinkSlack` (`ImPatchStyleVar.LinkSlack`) |
| Swing: hanging links swing like ropes when their ends move, and rest when nothing has moved (a frame ImGui skips, such as a minimised window's, moves nothing) | `ImPatchIO.SwingingLinks`, `LinkSwingStep`; `ImPatchStyle.LinkSwingPeriod`, `LinkSwingFade`; `CarryLinkSwing`, `SettleLinks`, `GetLinkSwing`, `GetSwingOfLinkBeingMade` |
| A shake: every hanging link flails and drops back into place, for a window coming back from minimised, say | `ShakeLinks` (swing on) |
| Where a link's curve runs, to place things on it | `GetLinkCurvePoint` |
| A guard against drawing the same picture again: whether a finished frame, the app's own windows included, differs from the last one shown | `FrameGuard` |

Every member's doc comment gives its exact rules.

## Docs

- [Differences from imnodes](docs/differences-from-imnodes.md): what is
  ported, how the API differs, and where the behaviour does.
- [Cable features](docs/cable-features.md): a guide to each feature, what
  the app submits and what ImPatch reports.
- [Frames, threads and allocation](docs/frame-and-threads.md): how an app
  drives a frame, from which thread, which frames needn't be drawn, and
  what allocates.
- [Changelog](CHANGELOG.md).

## Building and testing

```sh
dotnet build ImPatch.slnx
dotnet test ImPatch.slnx
```

The tests run headless: each one draws in an ImGui context in process, with
no window and no GPU, and checks the draw lists and what the library
reports. `NodeEditorOracleTests` replays a long scripted session frame by
frame against recordings of native imnodes, in
`tests/ImPatch.Tests/Reference/nodeoracle/`. The recordings are bit for
bit, and native ImGui's floating point differs a little between Intel and
AMD CPUs, so there is a set for each (`intel/`, `amd/`). The test reads the
set for the CPU it runs on, and a CPU with no set fails with a message on
how to make one.

To change on purpose what the library draws there, set
`IMPATCH_RERECORD_ORACLE=1` and run that test. It writes this CPU's set
into the source tree and then fails, so a rerecording can't pass
unnoticed. Review the diff, commit it, and run again without the variable.
Then rerecord the other CPU's set on such a CPU. GitHub's Windows runners
are AMD, so a CI job can record it. CI builds, tests and packs on Windows.

## Where it came from

ImPatch was written for CSharpSynthRack, the patch editor of a modular
synthesizer, where it began as `CSharpSynthRack.Nodes`. Its history came
across with it. Commit messages from that time name the step of that
project's plan that each change belongs to: N1 for the port, N2 for the
canvas's hover and the top node, W1 to W9 for the cable features in the
table's order, and W10 for this repo.

## Licence

MIT: see [LICENSE](https://github.com/MatthewCarven/ImPatch/blob/main/LICENSE), which carries both copyright lines. The port
derives from imnodes, whose MIT notice,
[`src/ImPatch/LICENSE-imnodes.md`](https://github.com/MatthewCarven/ImPatch/blob/main/src/ImPatch/LICENSE-imnodes.md), stays
beside the code that came from it. Dear ImGui and Hexa.NET.ImGui are
dependencies, under their own MIT licences. Neither is included here.
