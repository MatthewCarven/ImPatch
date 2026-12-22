# Differences from imnodes

ImPatch began as a C# port of [imnodes](https://github.com/Nelarius/imnodes)
at commit b2ec254. This page is for anyone moving an imnodes app across, or
comparing the two.

With ImPatch's own features off, which is the default, it draws the same
pixels and reports the same events as imnodes did. The change every imnodes
app meets is [the canvas's hover](#the-canvass-hover), and
[per-link styles](#per-link-styles) says when else an unchanged app could
see a difference. The cable features ImPatch adds are in
[cable-features.md](cable-features.md), and how an app drives a frame in
[frame-and-threads.md](frame-and-threads.md).

## What is ported

All of imnodes but the INI save and load:

- contexts and editor contexts; the style, the IO and the three colour
  presets; the colour, style-variable and attribute-flag stacks;
- node positions in screen, editor and grid space, and grid snapping;
- the canvas, nodes, title bars, attributes and pins in all six shapes, and
  the draw channels and depth order that stack the nodes;
- node drag, hover, panning, auto-panning and box selection;
- links: drawing, hover, creation from either end, snapping, drop, detach,
  and click and box selection;
- the minimap with its hover callback, the selection and the per-frame
  queries.

The INI calls (`SaveCurrentEditorStateToIniString`,
`LoadCurrentEditorStateFromIniFile` and the rest) are not ported. An ImPatch
app keeps its node positions itself, with the rest of its graph: ImPatch
keeps no copy of the graph. To save the layout, read each node's position.
To load it, set the position again in the frame that first begins the node,
before its `BeginNode`, or just before that frame. (A node that a frame
doesn't submit is forgotten, position and all.)

```csharp
Vector2 pos = NodeEditor.GetNodeGridSpacePos(nodeId);   // saving
NodeEditor.SetNodeGridSpacePos(nodeId, pos);            // loading
```

Grid space is the one to keep, since panning doesn't move it. An app that
wants the view back too keeps `EditorContextGetPanning()` and restores it
with `EditorContextResetPanning`.

## API differences

The calls keep imnodes' names (`BeginNode`, `Link`, `IsLinkCreated` and so
on) and its order of arguments. What changed is what C# offers in place of
C++'s pointers and globals.

**Names.** The functions are members of the static class `NodeEditor`, in
the namespace `ImPatch`. The types and enums take the library's name:

| imnodes | ImPatch |
|---|---|
| `ImNodes::BeginNode(1)` | `NodeEditor.BeginNode(1)` |
| `ImNodesContext`, `ImNodesEditorContext` | `ImPatchContext`, `EditorContext` |
| `ImNodesStyle`, `ImNodesIO` | `ImPatchStyle`, `ImPatchIO` |
| `ImNodesCol_Link` | `ImPatchCol.Link` |
| `ImNodesStyleVar_LinkThickness` | `ImPatchStyleVar.LinkThickness` |
| `ImNodesStyleFlags_GridSnapping` | `ImPatchStyleFlags.GridSnapping` |
| `ImNodesPinShape_Quad` | `PinShape.Quad` |
| `ImNodesAttributeFlags_EnableLinkCreationOnSnap` | `AttributeFlags.EnableLinkCreationOnSnap` |
| `ImNodesMiniMapLocation_TopRight` | `MiniMapLocation.TopRight` |
| `ImNodesCol_COUNT` | `ImPatchCol.Count` |
| `ImVec2` | `System.Numerics.Vector2` |

Colours are `uint`, packed as ImGui's `IM_COL32` packs them (red in the low
byte). The enums keep imnodes' values, in imnodes' order; ImPatch's own
values come after them, before `Count`. `ImPatchIO.AltMouseButton` is an
`ImGuiMouseButton` rather than an `int`.

**Ids come back through `out` parameters.** Where imnodes writes through an
`int*`, ImPatch has an `out int`:

```cpp
// imnodes
int start_attr, end_attr;
if (ImNodes::IsLinkCreated(&start_attr, &end_attr))
    links.push_back(std::make_pair(start_attr, end_attr));
```

```csharp
// ImPatch
if (NodeEditor.IsLinkCreated(out int startAttr, out int endAttr))
    links.Add((startAttr, endAttr));
```

A pointer imnodes lets you leave null becomes an overload without it:
`IsLinkDropped()` and `IsLinkDropped(out int, bool)`,
`IsAnyAttributeActive()` and `IsAnyAttributeActive(out int)`, and
`IsLinkCreated` with or without `out bool createdFromSnap`. Since C# must
assign an `out` parameter, a query that returns false sets its `out`
parameters to zero.

**Selections are written into a span.** `GetSelectedNodes` and
`GetSelectedLinks` take a `Span<int>` at least `NumSelectedNodes()` (or
`NumSelectedLinks()`) long, and write the ids in selection order:

```cpp
// imnodes
const int num_selected = ImNodes::NumSelectedNodes();
std::vector<int> selected(num_selected);
ImNodes::GetSelectedNodes(selected.data());
```

```csharp
// ImPatch: a buffer the app keeps, so no frame allocates
int count = NodeEditor.NumSelectedNodes();
if (selected.Length < count)
    selected = new int[count];
NodeEditor.GetSelectedNodes(selected);
ReadOnlySpan<int> ids = selected.AsSpan(0, count);
```

A span that is too short throws `IndexOutOfRangeException`, where imnodes
would write past the end of the buffer.

**Modifiers are a `ModifierKey`.** imnodes takes a pointer to a `bool` and
reads it each frame. ImPatch names one of ImGui's four modifier flags, and
reads it from ImGui's IO each frame:

```cpp
// imnodes
ImNodes::GetIO().LinkDetachWithModifierClick.Modifier = &ImGui::GetIO().KeyCtrl;
ImNodes::GetIO().EmulateThreeButtonMouse.Modifier = &ImGui::GetIO().KeyAlt;
```

```csharp
// ImPatch
NodeEditor.GetIO().LinkDetachWithModifierClick = ModifierKey.Ctrl;
NodeEditor.GetIO().EmulateThreeButtonMouse = ModifierKey.Alt;
```

The keys are `Ctrl`, `Shift`, `Alt` and `Super`. `ModifierKey.None` stands
for imnodes' null pointer: the feature is off. As in imnodes,
`MultipleSelectModifier` left at `None` means Ctrl. An imnodes app could
point at a `bool` of its own; an ImPatch app can't.

**There is no `SetImGuiContext`.** ImPatch calls ImGui through
Hexa.NET.ImGui, as the app does, so the two share ImGui's one context, and
there is nothing to hand over. ImPatch draws into whichever ImGui context is
current.

**Misuse throws in a Debug build.** Where imnodes has an `IM_ASSERT`,
ImPatch has a check that throws `InvalidOperationException` in a Debug build
and compiles away in Release:

```csharp
NodeEditor.BeginNodeEditor();
NodeEditor.BeginNode(1);
NodeEditor.Link(5, 2, 4);   // a link inside a node
// Debug: InvalidOperationException,
// "Node editor: Link outside BeginNodeEditor (or inside a node)"
```

[frame-and-threads.md](frame-and-threads.md#debug-checks) lists what is
checked.

**One slip is not kept.** When imnodes makes a context, it starts the new
context's attribute-flag stack from the *current* context's flags. The two
differ only when a second context is made while the first has flags pushed.
ImPatch starts each context's stack from that context's own default flags.

**And the rest.**

- The minimap's hover callback is a delegate,
  `MiniMapNodeHoveringCallback(int nodeId, object? userData)`, and its user
  data an `object` rather than a `void*`. As in imnodes, it is kept for the
  frame `MiniMap` is called in only.
- `EditorContextFree` does nothing, since the garbage collector frees an
  editor context. It is kept so the calls match imnodes'.
- `DestroyContext` likewise does no more than stop the context being
  current, if it is; nothing else needs freeing.

## The canvas's hover

Of the changes on this page, this is the one every imnodes app gets
without asking. It is always on.

imnodes counted the mouse as the canvas's while the mouse was inside the
canvas and the canvas's window was hovered *or focused*. Once the canvas had
the focus, a press on another window lying over it, a tool window say, also
reached the canvas beneath. It selected, dragged or detached what lay there,
began a box selection, or panned.

ImPatch counts the mouse as the canvas's while it is inside the canvas and
either:

- the canvas's child window is hovered, or
- a press begun on the canvas is still under way: a node, a link or a bend
  point dragged, a box selection, a pan, or an ImGui item inside a node
  held.

So a press on another window over the canvas stays that window's. A drag
under way still counts wherever the canvas's rectangle holds the mouse: it
crosses another window without auto-panning, and a dragged link still drops
on a pin beside or beneath one. A held link (see
[click-click links](cable-features.md#click-click-links)) is no press under
way, since no button is down. It has the mouse only where the canvas is hovered, so a
press on another window over the canvas never reaches a pin beneath it.

`IsEditorHovered()` follows the same rule.

## The top node takes the mouse

imnodes stacks the nodes in its depth order when it draws them, but leaves
the order their ImGui content is submitted in to the app. ImGui gives the
mouse to the first item submitted under it. So where nodes overlapped, a
control of a node behind, submitted first, took a press meant for the node
in front of it. Where the front node had no control of its own there, any
control behind it did.

ImPatch can make the topmost node under the mouse take it. Before the
frame's first `BeginNode`, pass the ids of the nodes the frame will submit
to `GetNodeSubmissionOrder`, and begin them in the order it gives:

```csharp
NodeEditor.BeginNodeEditor();

// nodeIds: the app's node ids, in any order. order: as long, kept by the app.
NodeEditor.GetNodeSubmissionOrder(nodeIds.AsSpan(0, count), order);
for (int i = 0; i < count; i++)
    DrawNode(nodeIds[order[i]]);   // the app's BeginNode ... EndNode

// links, minimap, EndNodeEditor as usual
```

`order` receives positions in `nodeIds`, top node first. Ids the editor has
no node for come first, in the order given, since a new node goes on top
when it is begun. The rest follow from the top of the depth order down.
`order` must be at least as long as `nodeIds`, and an id given twice is
misuse.

In that order, each node's controls are submitted before those of every
node below it. And each node, as it ends, holds the mouse wherever it lies
over a node below: over its own rectangle, and over the hover circle of any
of its pins that no node above covers. The hold is a disabled ImGui item
that draws nothing. ImGui treats a press on it as a press on empty space, so
ImPatch still drags the node or begins a link from the pin. After `EndNode`,
ImGui's last item is still the node, so `ImGui.IsItemHovered()` there means
what it did.

Nothing else changes. The nodes are drawn in depth order whatever order
they were begun in, as in imnodes. Begun in any other order, the nodes
behave as in imnodes, which is why an imnodes app sees no change until it
asks.

## Per-link styles

imnodes takes each link's colours when the link is submitted, so a colour
pushed around one `Link` call colours that link alone. But it read the
link thickness once, from the style, when the editor ended, and drew every
link at that one value. ImPatch takes the thickness when each link is
submitted, as it takes the colours:

```cpp
// imnodes: every link is drawn at the thickness the style has at EndNodeEditor
ImNodes::PushStyleVar(ImNodesStyleVar_LinkThickness, 6.0f);
ImNodes::Link(id, start_attr, end_attr);
ImNodes::PopStyleVar();
```

```csharp
// ImPatch: this link alone is 6 px thick
NodeEditor.PushStyleVar(ImPatchStyleVar.LinkThickness, 6f);
NodeEditor.Link(id, startAttr, endAttr);
NodeEditor.PopStyleVar();
```

The minimap scales each link's own thickness, where imnodes scaled the
style's for every link. The link being made (dragged from a pin) takes the
style as it stands when the editor ends, as in imnodes.

With the style left alone between the links and `EndNodeEditor`, each link
takes the value imnodes would have read, so it draws as imnodes did. Only an
app that changes the thickness after its `Link` calls, and before the
editor ends, sees a difference. The
[outline and its colours](cable-features.md#link-thickness-and-outline) and
the [sag](cable-features.md#sag) are taken per link the same way.

## Checked against imnodes

`tests/ImPatch.Tests/NodeEditorOracleTests.cs` holds ImPatch to imnodes. It
drives a long scripted session through ImPatch, frame by frame, in a
headless ImGui context: nodes and pins hovered, nodes dragged and stacked,
pans and auto-pans, box selections, links made from either end, refused,
dropped and detached, a node coming and one going, and the minimap hovered
and pressed. It runs in three variants: imnodes' defaults; grid snapping
with the attribute flags and other sizes; and a styled one, with every
style variable pushed.

Each frame is compared with a recording of native imnodes running the same
script, through its C bindings. A line of the recording is one frame: a
fingerprint of every draw list ImGui rendered (its counts of commands,
vertices and indices, and a SHA-256 of their contents) and the state the
library reported: hover, positions, panning, selection, the link events,
the minimap's callback, and `IsAttributeActive` for every attribute. They
must match bit for bit.

The recordings were made while native imnodes still ran beside the port in
the test, once the port matched every line of all three. To change what
ImPatch draws on purpose, set `IMPATCH_RERECORD_ORACLE=1` and run the test.
It writes this CPU's recordings into the source tree and then fails, so a
rerecording can't pass unnoticed. Review the diff, commit it, and run again
without the variable; then rerecord the other CPU's set on such a CPU. From
then on the recording is ImPatch's own; git history keeps imnodes'.

The fingerprints capture native ImGui's floating point to the last bit, and
ImGui sets out the edges of its lines with SSE's approximate reciprocal
square root, whose low bits differ between Intel and AMD processors. Where
imnodes itself calls that function (to auto-pan), ImPatch issues the same
instruction, so it matches native code on the same processor. So there is a
set of recordings for each maker of CPU, in `Reference/nodeoracle/intel/`
and `amd/`, and the test reads the one for the CPU it runs on. Native
imnodes was recorded on Intel. The AMD set is ImPatch's own, recorded on
GitHub's runners from a build that matched the Intel set; EPYC processors
of three generations gave the same frames. The two sets differ in every
draw list's fingerprint and, once the view auto-pans, in the last bits of
positions, but every hover, selection and link event is the same.
`EveryCpusSetRecordsTheSameSession` holds them to that, so a set
rerecorded without the other fails on any machine.

The same file's `WarmFramesOfThePortAllocateNothing` runs the script
through five times and checks that the last two runs allocate nothing; see
[frame-and-threads.md](frame-and-threads.md#allocation).
