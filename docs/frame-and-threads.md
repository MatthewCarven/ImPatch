# Frames and threads

ImPatch works in immediate-mode style, as ImGui does: the app keeps its own
nodes and links, submits them every frame, and asks afterwards what the
user did. This page covers how an app drives it, frame by frame. The cable
features are in [cable-features.md](cable-features.md), and what differs
from imnodes in [differences-from-imnodes.md](differences-from-imnodes.md).

## Contexts

ImPatch keeps its state at two levels.

An **ImPatch context** (`ImPatchContext`) holds the style, the IO, the push
stacks, and what the last frame found: what the mouse is over, and the
link events.

- `CreateContext()` makes one, with imnodes' dark colours and a default
  editor context, and makes it current if no context is current yet.
- `SetCurrentContext(ctx)` and `GetCurrentContext()` set and read the
  context the calls work on. There is one current context for the whole
  process.
- `DestroyContext(ctx)` destroys a context (the current one if you pass
  none) and, if it was current, leaves none current. The garbage collector
  does the rest.

An **editor context** (`EditorContext`) is one canvas: its nodes, pins and
links, its selection, panning and minimap, the press under way, and the
links' swing. `EditorContextCreate()` makes one, and
`EditorContextSet(editor)` makes it the canvas the calls that follow work
on. An app with one canvas needs neither, since each ImPatch context starts
with a default editor context set. `EditorContextFree` does nothing, and is
kept to match imnodes. `EditorContextGetPanning`,
`EditorContextResetPanning` and `EditorContextMoveToNode` read and set the
current canvas's view.

An app with two canvases sets each one's editor context before its
`BeginNodeEditor`. The canvases share the ImPatch context's style and IO,
and its record of the frame too, which refers into the editor context that
was set when the frame ran. So read a canvas's queries after its
`EndNodeEditor`, before the next `BeginNodeEditor`, with its editor context
still set:

```csharp
NodeEditor.EditorContextSet(graph);   // made once with EditorContextCreate()
NodeEditor.BeginNodeEditor();
// ... the graph's nodes and links, EndNodeEditor, then the graph's queries;
// then the same for the next canvas, in its own window ...
```

**ImGui's one context.** ImPatch has no ImGui context of its own. It calls
ImGui through Hexa.NET.ImGui, as the app does, and draws into whichever
ImGui context is current. An app that runs more than one ImGui context
switches ImPatch's with it. The tests give each ImGui context its own
ImPatch context, and set all three before each frame:

```csharp
ImGui.SetCurrentContext(gui);
NodeEditor.SetCurrentContext(nodes);
NodeEditor.EditorContextSet(editor);
```

## A frame

```csharp
// Every frame, between ImGui.NewFrame() and ImGui.Render():
ImGui.Begin("Node editor");
NodeEditor.BeginNodeEditor();

NodeEditor.GetNodeSubmissionOrder(nodeIds, order);   // optional: top node first
for (int i = 0; i < nodeIds.Length; i++)
{
    int id = nodeIds[order[i]];
    NodeEditor.BeginNode(id);
    NodeEditor.BeginNodeTitleBar();                  // first, if there is one
    ImGui.TextUnformatted("Filter");
    NodeEditor.EndNodeTitleBar();
    NodeEditor.BeginInputAttribute(id * 10 + 1);     // a pin on the left edge
    ImGui.TextUnformatted("in");
    NodeEditor.EndInputAttribute();
    NodeEditor.BeginStaticAttribute(id * 10 + 2);    // content with no pin
    ImGui.Button("Reset");
    NodeEditor.EndStaticAttribute();
    NodeEditor.BeginOutputAttribute(id * 10 + 3);    // a pin on the right edge
    ImGui.TextUnformatted("out");
    NodeEditor.EndOutputAttribute();
    NodeEditor.EndNode();
}

foreach (var link in links)                          // after the nodes
    NodeEditor.Link(link.Id, link.From, link.To);

NodeEditor.MiniMap();                                // optional
NodeEditor.EndNodeEditor();
// The frame's queries go here: see the next section.
ImGui.End();
```

What goes inside what:

- **The editor.** `BeginNodeEditor` and `EndNodeEditor` go inside an ImGui
  window. The canvas is a child window that fills the space left in it.
  Editors don't nest.
- **Nodes** go between them, one after another. A node is made the first
  time its id is seen, on top of the others, and forgotten after a frame
  that doesn't submit it.
- **Inside a node**, the title bar comes first, if there is one. Then come
  the attributes, each closed by its own `End` call, never one inside
  another, with the node's ImGui content inside them. A pin is known by its
  attribute's id, so pin ids must differ across the whole canvas.
- **Links** come after the nodes, outside any node: `Link`, or `LooseLink`
  for one with a free end. Submit each one every frame it should exist. A
  branch may come before the link it hangs from: which hangs from which is
  worked out as the editor ends.
- **The minimap** may be asked for anywhere in the editor outside a node.
  `EndNodeEditor` draws it over everything.
- **Labels.** `SetNextLinkLabel` goes outside any node, before its link;
  `SetNextPinLabel` inside a node, before its pin's attribute.
- **The swing's requests** (`CarryLinkSwing`, `SettleLinks`, `ShakeLinks`)
  go anywhere between `BeginNodeEditor` and `EndNodeEditor`.
- **`GetNodeSubmissionOrder`** goes before the frame's first `BeginNode`
  (see [differences-from-imnodes.md](differences-from-imnodes.md#the-top-node-takes-the-mouse)).
- **`IsAttributeActive()`** goes inside a node, after the attribute's `End`
  call and before the next attribute begins. **`IsEditorHovered()`** goes
  inside the editor.

**Pushed styles** apply where a thing takes its style as it is submitted. A
node takes its colours, corner rounding, padding and border thickness at
`BeginNode`; a pin its colours and the attribute flags at its attribute's
`Begin` call; a link its colours, thickness, outline and slack at `Link`.
`BeginNodeEditor` draws the grid with the style as it stands then. Most of
the rest (pin sizes, hover distances, the link being made, the minimap) is
read as the editor ends.

**Node positions.** `SetNodeGridSpacePos` and the other setters make the
node if it doesn't exist yet. Call them between frames, or inside the
editor for a node that frame begins. Setting one inside the editor that the
frame then doesn't begin trips a Debug check.

## After the frame

`EndNodeEditor` works out what the mouse is over and what the user did.
The queries read what it found, so they describe that frame. They hold
until the next `BeginNodeEditor` on the same ImPatch context, which clears
them.

- **Links made and lost:** `IsLinkStarted`, `IsLinkDropped`,
  `IsLinkCreated` (with or without the nodes, and whether it was made by
  snapping), `IsLinkDestroyed`; with the cable features, `IsLinkHeld`,
  `IsLinkLeftLoose`, `IsLinkBranching` and `GetLinkPointEdits`.
- **What the mouse is over:** `IsNodeHovered`, `IsLinkHovered`,
  `IsPinHovered`; with the cable features, `IsLinkPointHovered` and
  `IsLooseEndHovered`.
- **The selection:** `NumSelectedNodes`, `NumSelectedLinks`,
  `GetSelectedNodes`, `GetSelectedLinks`, `IsNodeSelected`,
  `IsLinkSelected`; and to change it, `SelectNode`, `SelectLink`,
  `ClearNodeSelection` and `ClearLinkSelection`. The selection belongs to
  the editor context and lasts from frame to frame.
- **Attributes:** `IsAnyAttributeActive`, with or without the id.
- **Where things are:** `GetNodeGridSpacePos` (and its screen and editor
  space twins), `GetNodeDimensions`, `EditorContextGetPanning`,
  `TryGetLinkLabelRect`, `TryGetPinLabelRect`, `GetLinkSwing` and
  `GetSwingOfLinkBeingMade`.

The app then changes its own data, and submits the change from the next
frame:

```csharp
if (NodeEditor.IsLinkCreated(out int from, out int to))
    links.Add(new(nextId++, from, to));      // drawn from the next frame

if (NodeEditor.IsLinkDestroyed(out int gone))
    for (int i = links.Count - 1; i >= 0; i--)
        if (links[i].Id == gone)
            links.RemoveAt(i);
```

There is no event for a node drag. ImPatch moves the node itself, and the
app reads the position back with `GetNodeGridSpacePos` when it wants it.
`GetLinkPointEdits` returns a span over ImPatch's own list, good until the
next `BeginNodeEditor`: apply the edits in order, and don't keep the span.

## A frame ImGui skips

Sometimes ImGui lays nothing out in the canvas's child window: its window
is minimised to nothing (a minimised app window usually gives ImGui a
display size of zero), collapsed, or clipped away. ImGui then skips the
child's items, and ImPatch marks the frame as skipped. imnodes ignored
this.

On such a frame every node and pin measures as an empty box at its node's
corner, a node's height being just its padding. Taken at face value, that
would yank every hanging link towards those corners and set it flailing
when the window came back. So on a skipped frame:

- the links' ropes don't step. Links at rest stay at rest, through the
  frame and after it. A link already swinging holds still, then swings on
  from where it was. The link being made doesn't step either;
- a `CarryLinkSwing`, `SettleLinks` or `ShakeLinks` asked for in that frame
  is not used up. It waits for the next frame that is laid out.

The rest of the frame runs as usual. Node positions don't depend on the
layout, but `GetNodeDimensions` read after a skipped frame gives the empty
box, not the node's real size.

The flail itself is kept on purpose, as `ShakeLinks`: every link that
swings moves as though its nodes had just shrunk to their corners, then
drops back into place. An app can call it as its window comes back from
being minimised. Called on a frame that is still skipped, it waits:

```csharp
Vector2 display = ImGui.GetIO().DisplaySize;
bool minimised = display.X <= 0f || display.Y <= 0f;
NodeEditor.BeginNodeEditor();
if (wasMinimised && !minimised)
    NodeEditor.ShakeLinks();
wasMinimised = minimised;
```

## A frame that looks like the last

ImGui builds every frame's draw lists afresh, so neither the app nor ImPatch
can leave a frame out and keep its picture. But most frames of an idle window
come out the same as the one before, and drawing and presenting them again is
where a still window's GPU time goes. A `FrameGuard` finds them. Make one for
each window, and ask it after `ImGui.Render()`:

```csharp
var guard = new FrameGuard();
bool shown = true;
while (running)
{
    // After a frame that wasn't shown, no present paced the loop: wait for
    // input, a display's frame at the most.
    ProcessEvents(waitMilliseconds: shown ? 0 : 16);   // the app's own

    ImGui.NewFrame();
    // ... the app's windows, BeginNodeEditor to EndNodeEditor ...
    ImGui.Render();

    shown = guard.HasChanged(ImGui.GetDrawData());
    if (shown)
    {
        RenderDrawData(ImGui.GetDrawData());           // the app's renderer
        SwapBuffers();
    }
}
```

`HasChanged` compares the frame's draw data, byte for byte, with the last
frame it returned true for: every vertex, index and draw command, and the
display's size and scale. So it sees a node that moved, a hover, a swinging
link or a readout in another of the app's windows alike, and two different
pictures are never taken for one. True means draw this frame and present it.
False means the screen shows it already.

It can't see everything. Call `Invalidate()` to have the next frame count as
changed when:

- the window needs its picture again: exposed, resized, restored, moved to
  another display. Calling it on every window event is simplest;
- the app changed the pixels of a texture of its own that it draws with
  ImGui;
- anything the app draws outside ImGui changed.

A frame with a texture of ImGui's waiting for the renderer (new glyphs, say)
counts as changed, as the renderer uploads it when it draws. So does every
frame with a draw callback, which may draw anything.

The frame is still built, which costs CPU time but no GPU time. An app that
can tell that nothing will change until the next input can stop building
frames too, and wait: the canvas changes by itself only while a link swings
(see [cable-features.md](cable-features.md#swing)) and while a drag past its
edge pans it. Anything that changes a little on every frame, such as a load
readout with a decimal, makes every frame a new picture: round it, or update
it a few times a second.

The guard keeps a copy of the last shown frame, in a buffer that grows to
hold the largest one seen. A canvas of 22 busy nodes came to some 430 KB,
and took about 0.03 ms to compare.

## One thread

Use ImPatch from the thread that draws ImGui, and only from that thread.
ImGui is not thread-safe, and neither is ImPatch: its current context is a
single static field shared by every thread, its state is plain objects, and
it takes no locks. That goes for every call: the frame, the queries, and
changes to the style and the IO.

An app with other threads (an audio thread, say) passes data between them
and the UI thread its own way. ImPatch holds no reference to the app's
data, since the app submits it every frame, so the UI thread can submit
whatever copy of the graph it holds. `GetLinkCurvePoint` needs no context:
it works only on the points passed to it, and touches no shared state.

## Allocation

Once its pools are warm, a frame of ImPatch allocates nothing on the
managed heap. A garbage collection briefly suspends every managed thread,
real-time ones included, so an app with an audio thread never gets a pause
from ImPatch's frames.

"Warm" means ImPatch has already grown to the size the app's frames need:

- **Object pools.** Nodes, pins and links live in pools of slots. A slot's
  object is made the first time the pool grows into it, and is reset in
  place each time the slot is reused. A pool grows to the most nodes, pins
  or links shown at once, and keeps that size.
- **Lists that keep their capacity.** The selection, the depth order, each
  link's bend points, the frame's edits and the like are cleared and
  refilled, never replaced.
- **The frame guard.** A `FrameGuard`'s copy of the last shown frame grows to
  the largest frame it has seen.
- **Scratch arrays.** Each link's swing buffers start with room for four
  pieces of curve, and grow only past what they have held. The scratch for
  a link's knots starts with room for a few bend points, and the shake's
  grows to the most knots a link has had.

What still allocates:

- **First use:** the contexts and editor contexts, and each pool, list or
  buffer as it first grows to a new size: more nodes, pins or links at once
  than before, or a link with more bend points than its slot has carried.
- **New ids:** each pool's map from ids to slots keeps every id it has
  seen. An id never seen before adds an entry, which now and then grows the
  map. An app that numbers its links from a counter that only rises grows
  these maps slowly for as long as it runs.
- **The app's own code:** a label string built each frame (ImPatch keeps
  the app's strings by reference and draws them without allocating), a
  delegate made afresh each frame for the minimap's callback, a value type
  boxed as its user data, LINQ, and lambdas that capture.

ImGui's draw lists, and the draw channels ImPatch adds to them, grow in
ImGui's own native memory, which the garbage collector never sees.

The tests measure `GC.GetAllocatedBytesForCurrentThread()` around warm
frames and require zero. `WarmFramesOfThePortAllocateNothing` runs the
oracle test's script five times, nodes coming and going and links made and
destroyed so freed slots are reused, and measures the last two runs.
`WarmFramesAllocateNothingWhileLinksSwing` does the same with every link
swinging, a link dragged, a zoom carried, a shake and a skipped frame. Each
feature's test class has one of its own. An app can check its frames the
same way:

```csharp
long before = GC.GetAllocatedBytesForCurrentThread();
DrawEditorFrame();
long bytes = GC.GetAllocatedBytesForCurrentThread() - before;   // 0 once warm
```

## Time

The swing keeps its own time. The links' ropes step once per
`EndNodeEditor` that lays the canvas out, by `ImPatchIO.LinkSwingStep`
seconds, 1/60 by default. ImPatch never uses ImGui's measured frame time
for this unless the app sets it so. The same frames therefore give the same
picture every time, and the swing runs in real time on a 60 Hz display.

- A step longer than 1/20 of a second is taken as 1/20, so a hitch never
  makes a rope overshoot wildly. A step of zero or less holds every swing
  still.
- An app that wants real time at any frame rate can set
  `NodeEditor.GetIO().LinkSwingStep = ImGui.GetIO().DeltaTime` each frame,
  giving up the repeatability. A step changed mid-swing carries the swing
  on.

How fast a link swings to and fro, and how fast it dies down, are in the
style (`LinkSwingPeriod`, `LinkSwingFade`): see
[cable-features.md](cable-features.md#swing).

Auto-panning keeps imnodes' clock: as a drag passes the canvas's edge, the
view moves by ImGui's `DeltaTime` times `ImPatchIO.AutoPanningSpeed` (1000
pixels a second by default).

## Debug checks

Where imnodes has an `IM_ASSERT`, ImPatch has a check, `Check.Assert`. It
is marked `[Conditional("DEBUG")]`, so it runs only when ImPatch itself is
built in Debug; a project reference, as the README sets one up, builds
ImPatch in the app's configuration. A failed check throws
`InvalidOperationException`, with a message that begins `Node editor:`.

In Release the checks compile away and misuse runs on. Some of it fails
later with a .NET exception, such as an index out of range; some of it
quietly does the wrong thing. A `PushStyleVar` of the wrong kind, say,
pushes nothing.

The checks cover:

- **Contexts:** a current ImPatch context (`CreateContext` first), and an
  editor context set.
- **Order:** the editor and nodes begun and ended in pairs, not nested;
  title bars and attributes inside a node, attributes not nested; `Link`,
  `LooseLink`, `SetNextLinkLabel` and `MiniMap` in the editor, outside any
  node; `SetNextPinLabel` in a node, outside its attributes; the swing's
  requests inside the editor; `IsAttributeActive` inside a node, and
  `IsAnyAttributeActive` outside one.
- **Queries:** the hover and link-event queries, `NumSelectedNodes`,
  `NumSelectedLinks`, the label rectangles, the bend-point edits,
  `GetLinkSwing` and `GetSwingOfLinkBeingMade`, all after `EndNodeEditor`.
- **Stacks:** a pop with nothing pushed; a style variable out of range; a
  float pushed for a vector variable, or a vector for a float.
- **Ids:** a position or size asked of a node that doesn't exist; a node or
  link selected that is unknown or selected already; one deselected by id
  that isn't selected.
- **Nodes:** a node positioned inside the editor but not begun that frame.
- **Arguments:** a minimap size fraction outside (0, 1];
  `GetNodeSubmissionOrder` with an order span shorter than its ids, or an
  id given twice.

A few more check ImPatch's own bookkeeping, and should never fire unless
one of the above went wrong first. Not every check is a `Check.Assert`:
`GetLinkCurvePoint` checks its arguments in every build, and throws
`ArgumentException` or `ArgumentOutOfRangeException`.
