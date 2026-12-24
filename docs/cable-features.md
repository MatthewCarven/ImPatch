# Cable features

ImPatch adds features for the links between pins, the cables of a patch
editor. A link can have its own thickness, outline and colour. It can be made
with two clicks instead of a drag, bent through points the user places, left
loose with a plug on its free end, or branched from another link. It can
carry a label, hang like a cable, and swing like a rope when its ends move.

Each feature is off until the app asks for it, and with all of them off
ImPatch draws and behaves as imnodes does. The rules for the canvas's hover
and for overlapping nodes are in
[the differences from imnodes](differences-from-imnodes.md); threads and
allocation are in [frames and threads](frame-and-threads.md).

The app keeps its own cables: which pins each joins, its bend points, a loose
cable's free end, what a branch hangs from, its colour and its label. It
submits every cable every frame, between the nodes and `EndNodeEditor`, and
ImPatch keeps no copy from one frame to the next. When the user changes a
cable, ImPatch reports the change after `EndNodeEditor`, and the app makes it
to its own data, much as it reads back a dragged node's position to keep.
ImPatch draws the result from the next frame. Every query in this guide is
asked after `EndNodeEditor`, in the same frame. Points and free ends are in
grid space, the space of `SetNodeGridSpacePos`, which panning doesn't move.

| Feature | Drawn when the app... | The user's edits switched on by |
|---|---|---|
| Thickness and outline | pushes `ImPatchStyleVar.LinkThickness`, `LinkOutlineThickness` | (no edits) |
| Colours | pushes `ImPatchCol.Link`, `LinkHovered`, `LinkSelected` | (no edits) |
| Click-click links | (nothing to draw) | `ImPatchIO.HoldLinksOnClick` |
| Bend points | passes points to `Link` | `ImPatchIO.EditableLinkPoints` |
| Loose links | calls `LooseLink` | `ImPatchIO.LooseLinkEnds` |
| Junctions | passes a `LinkJunction` | `ImPatchIO.LinkBranchModifier`, with bend points editable |
| Labels | calls `SetNextLinkLabel`, `SetNextPinLabel` | (no edits) |
| Sag | sets `ImPatchStyle.LinkSlack` above zero | (no edits) |
| Swing | (needs sag) | `ImPatchIO.SwingingLinks` |
| Points on a curve | calls `GetLinkCurvePoint` | (no edits) |

The examples share this cable type and submit helper, which are the app's
code, not ImPatch's. `0xC8E0853D` is the dark preset's link colour, packed as
ImGui packs colours: `0xAABBGGRR`.

```csharp
using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using ImPatch;

sealed class Cable
{
    public int Id;
    public int From;                  // the output, or the pin a loose cable hangs from
    public int To = -1;               // the input; -1 for a loose cable
    public Vector2 LooseEnd;          // a loose cable's free end
    public readonly List<Vector2> Points = new(); // bend points, from the output end
    public LinkJunction? Junction;    // the trunk point a branch hangs from
    public uint Colour = 0xC8E0853D;
    public float Slack = 0.05f;
    public string? Label;
}

static void Submit(Cable c)
{
    NodeEditor.PushColorStyle(ImPatchCol.Link, c.Colour);
    NodeEditor.PushStyleVar(ImPatchStyleVar.LinkSlack, c.Slack);
    if (c.Label is not null)
        NodeEditor.SetNextLinkLabel(c.Label);

    ReadOnlySpan<Vector2> points = CollectionsMarshal.AsSpan(c.Points);
    if (c.To != -1)
    {
        if (c.Junction is LinkJunction j) NodeEditor.Link(c.Id, c.From, c.To, points, j);
        else NodeEditor.Link(c.Id, c.From, c.To, points);
    }
    else if (c.Junction is LinkJunction j) NodeEditor.LooseLink(c.Id, c.From, c.LooseEnd, points, j);
    else NodeEditor.LooseLink(c.Id, c.From, c.LooseEnd, points);

    NodeEditor.PopStyleVar();
    NodeEditor.PopColorStyle();
}
```

Thickness, outline, colour, labels and sag report nothing: the app has
nothing to do for them after `EndNodeEditor`.

## Link thickness and outline

Each link can have its own thickness, and an outline: a band of another
colour along both edges, drawn under the link, so a link the colour of the
canvas or of another link still stands out.

| Style value | Default | Style variable or colour |
|---|---|---|
| `ImPatchStyle.LinkThickness` | 3 | `ImPatchStyleVar.LinkThickness` |
| `ImPatchStyle.LinkOutlineThickness` | 0, no outline | `ImPatchStyleVar.LinkOutlineThickness` |
| outline colours | from the preset | `ImPatchCol.LinkOutline`, `LinkOutlineHovered`, `LinkOutlineSelected` |

Each link takes these as they stand at its `Link` or `LooseLink` call. Set
them on `NodeEditor.GetStyle()` for every link, or push them around one call
for that link alone. imnodes read the thickness once, when the editor ended,
for all links; an app that pushes nothing between its links and
`EndNodeEditor` gets the same picture.

The outline is the link's curve drawn again, `2 × LinkOutlineThickness`
wider, underneath. Each link is drawn whole, outline first, so a link
crossing an earlier one crosses that link's line with its own outline. The
outline follows the link's state as its colour does: `LinkOutline` at rest,
`LinkOutlineHovered` under the mouse, `LinkOutlineSelected` when selected,
with selection winning. The presets give all three the same colour: light
grey on the dark and classic presets, dark grey on the light one. For one
link's own outline, push all three (the same colour three times if it
shouldn't change with the state). The link's bend points, a loose link's
plug and its label's tag are drawn over the outline too, and a junction dot
over its trunk's.

The link being made, dragged or held, takes the style as it stands when
`EndNodeEditor` runs. The minimap draws each link at its own thickness,
scaled, without an outline.

```csharp
// A thick cable with a dark edge in every state.
uint edge = 0xFF141414;
NodeEditor.PushStyleVar(ImPatchStyleVar.LinkThickness, 5f);
NodeEditor.PushStyleVar(ImPatchStyleVar.LinkOutlineThickness, 1.5f);
NodeEditor.PushColorStyle(ImPatchCol.LinkOutline, edge);
NodeEditor.PushColorStyle(ImPatchCol.LinkOutlineHovered, edge);
NodeEditor.PushColorStyle(ImPatchCol.LinkOutlineSelected, edge);
NodeEditor.Link(cable.Id, cable.From, cable.To);
NodeEditor.PopColorStyle();
NodeEditor.PopColorStyle();
NodeEditor.PopColorStyle();
NodeEditor.PopStyleVar(2);
```

## Link colours

Each link can have its own colour, and its own colours when hovered and
selected. Push `ImPatchCol.Link`, `LinkHovered` and `LinkSelected` with
`PushColorStyle` around a link's `Link` or `LooseLink` call, and pop each
with `PopColorStyle`; the link takes them as they stand at that call. Leave
`LinkHovered` and `LinkSelected` on the style for one hover and selection
colour across all links. Colours are `uint`s packed as ImGui's `IM_COL32`
packs them, red in the low byte and alpha in the high one.

A selected link shows its selected colour even under the mouse, and no link
shows its hovered colour while a box selection is being dragged. The link's
colour for its state also fills its bend points, the barrel of a loose
link's plug and its label's tag; the label's text takes
`ImPatchCol.LinkLabelText`, also per link. A junction dot takes its trunk's
colour for the trunk's state.

The link being made is drawn in `ImPatchCol.Link` as it stands when
`EndNodeEditor` runs, so to draw it in the colour the new cable will get,
push that colour around `EndNodeEditor`. The minimap draws every link in
`ImPatchCol.MiniMapLink`, or `MiniMapLinkSelected`; a link's own colour
doesn't reach it.

```csharp
foreach (Cable c in cables)
    Submit(c);                          // pushes c.Colour as ImPatchCol.Link
NodeEditor.PushColorStyle(ImPatchCol.Link, nextCableColour);
NodeEditor.EndNodeEditor();             // the link being made in the next cable's colour
NodeEditor.PopColorStyle();
```

## Click-click links

The user clicks a pin, moves the mouse with no button held while the new link
follows, and clicks another pin to make the link. A click is a press and
release with the mouse kept within ImGui's drag threshold
(`io.MouseDragThreshold`). Press, drag and release still works as in imnodes.

Switch it on with `NodeEditor.GetIO().HoldLinksOnClick = true` (off by
default). While a link is held:

- it follows the mouse and snaps to pins, as a dragged link does;
- a left press on a pin it snaps to and may join (a pin of the other kind,
  on another node, not already joined to it) makes the link;
- any other left press, a right press, Escape, or its own pin no longer
  being submitted lets it go;
- on the canvas, the press that ends it does nothing else: it doesn't
  select, drag or start a box, no control in a node takes it, and nothing new
  begins until both buttons are up. A press on another window, or on a
  control outside the canvas, lets the link go and reaches what it lands on
  as usual;
- a left press in the minimap moves the view and the pan button pans,
  keeping the link held. The view never pans by itself while a link is held.

A link begun by detaching one, with `ImPatchIO.LinkDetachWithModifierClick` or
`AttributeFlags.EnableLinkDetachWithDragClick`, is never held: a click on it
does what it does in imnodes. With loose ends on, though, a click that
detaches a link holds the detached end (see [Loose links](#loose-links)).

The events are a dragged link's. `IsLinkStarted` reports the press on the
pin, `IsLinkCreated` the made link (output first), and `IsLinkDropped` a link
let go; with loose ends on, a left press on free canvas leaves the link loose
instead (`IsLinkLeftLoose`). `IsLinkHeld(out int startedAtAttributeId)` adds
whether a link is held, and from which attribute. It is false in the frame a
press ends the link. The app handles made and dropped links as before, and
can use `IsLinkHeld` for a hint.

```csharp
NodeEditor.GetIO().HoldLinksOnClick = true;

// After EndNodeEditor:
if (NodeEditor.IsLinkCreated(out int output, out int input))
    cables.Add(new Cable { Id = nextId++, From = output, To = input });
status = NodeEditor.IsLinkHeld(out _) ? "Click a pin to connect. Esc cancels." : "";
```

A held link has the mouse only while the canvas's window is hovered (see
[the differences from imnodes](differences-from-imnodes.md)).

## Bend points

A link can pass through points the app keeps. With editing on, the user adds
them, drags them and removes them.

The app passes the points every frame to
`Link(int id, int startAttributeId, int endAttributeId, ReadOnlySpan<Vector2> points)`,
in grid space, listed from the link's output end whichever attribute comes
first. ImPatch copies them, so the app's buffer may change after the call.
The curve passes through them whether editing is on or off, and a link with
no points draws and hit-tests as in imnodes.

Between two knots (pins and points) runs one cubic piece, its handles a
quarter of its straight length, as imnodes' one piece has. The curve is level
at a pin and at a point runs halfway between the directions to the knots
either side, so the pieces meet smoothly. Hover and the box selector test it
piece by piece. The points count towards the minimap's content; the minimap
draws the curve but not the points.

Switch editing on with `NodeEditor.GetIO().EditableLinkPoints = true` (off by
default). Then:

- a link's points show while it is hovered or selected, or one of its points
  is dragged: dots in the link's colour of radius
  `ImPatchStyle.LinkPointRadius` (4 screen pixels), the one hovered or
  dragged half as large again;
- the mouse within `LinkPointHoverRadius` (8) of a point hovers it. A point
  takes the mouse before any link's curve, but not from a pin or a node;
  `IsLinkPointHovered(out int linkId, out int pointIndex)` says which;
- a double-click on a link, away from its points, adds a point where the
  curve passes nearest the mouse, selects the link, and drags the new point
  while the button stays down. With editing off, a double-click selects the
  link, as in imnodes;
- a press on a point selects its link and drags the point. With
  `ImPatchStyleFlags.GridSnapping` on, the point snaps to the grid once the
  mouse has moved a little, as a node does. Dragged off the canvas, it pans
  the view;
- a double-click on a point removes it;
- a node drag carries the points of every link whose two nodes it moves (both
  selected and draggable); a link with a node left behind keeps its points;
- a press on a point with the detach modifier held detaches the link, as on
  its curve, and edits no point.

`LinkPointRadius` and `LinkPointHoverRadius` are read when the editor ends,
for every link, so set them on the style.

After `EndNodeEditor`, `GetLinkPointEdits()` returns the frame's edits as a
`ReadOnlySpan<LinkPointEdit>`, in the order they were made, valid until the
next `BeginNodeEditor`. A frame holds at most one added or removed point, the
moves of one dragged point, or the moves of the points a node drag carried.
Each `LinkPointEdit` has a `Kind`, the `LinkId`, an `Index` counted from the
output end, and a `Position` in grid space:

| `LinkPointEditKind` | `Index` | `Position` |
|---|---|---|
| `Added` | where it goes; the points from there on move up one | the new point |
| `Moved` | the point that moved | its new place |
| `Removed` | the point that went | where it was |
| `EndMoved` | -1: a loose link's free end ([Loose links](#loose-links)) | the end's new place |

The app makes each edit to its own copy, in order, and passes the result from
the next frame. ImPatch draws a point where the app passes it, so an edit the
app refuses leaves the point where it was. If the app takes away a point the
user is dragging, the drag ends.

```csharp
NodeEditor.GetIO().EditableLinkPoints = true;

// After EndNodeEditor (Find is the app's lookup by id):
foreach (LinkPointEdit edit in NodeEditor.GetLinkPointEdits())
{
    if (Find(edit.LinkId) is not Cable c)
        continue;
    switch (edit.Kind)
    {
        case LinkPointEditKind.Added: c.Points.Insert(edit.Index, edit.Position); break;
        case LinkPointEditKind.Moved: c.Points[edit.Index] = edit.Position; break;
        case LinkPointEditKind.Removed: c.Points.RemoveAt(edit.Index); break;
        case LinkPointEditKind.EndMoved: c.LooseEnd = edit.Position; break;
    }
}
```

A link pulled off a pin is dragged on through its points, but ImPatch keeps
no copy of them: for the link the drag makes to keep them, the app copies
them from the link it removed on `IsLinkDestroyed`
([Junctions](#junctions) shows how).

## Loose links

A link let go of on empty canvas stays there, hanging from its pin with a
plug on its free end. The user picks it up by the plug and plugs it in
somewhere, or leaves it loose elsewhere.

The app submits it with `LooseLink(int id, int startAttributeId, Vector2 end)`,
or with bend points as
`LooseLink(int id, int startAttributeId, Vector2 end, ReadOnlySpan<Vector2> points)`,
every frame it should exist. Its id is a link id, unlike any other link's,
and the free end is in grid space. The points run from the output end: from
the pin when it is an output, from the free end when it is an input.

The curve runs from the pin to the free end, level at both. The plug is a
barrel `ImPatchStyle.LooseEndPlugSize` (8) tall and half as long again,
centred on the free end in the link's colour for its state, with a smaller
tip beyond it on the way the link runs. The tip is always in the link's
outline colour, even when the link has no outline. The free end and points
count towards the minimap's content; the minimap draws no plug. A press on
the curve selects the link, the box selector takes it by curve or plug, and
its bend points are edited as a link's. It is hovered along its curve, never
by its pin. With the switch below off, a loose link is drawn, hovered and
selected as a link, and can't be picked up.

Switch the interaction on with `NodeEditor.GetIO().LooseLinkEnds = true` (off
by default). Then:

- a link being made that is let go of on free canvas (released there after a
  drag, or a held link pressed there) is left loose there. Free canvas is
  inside the canvas, on no pin and no node, and not on the minimap; a link's
  curve, a bend point or a plug counts. Let go of anywhere else, a link is
  dropped as before. With `ImPatchStyleFlags.GridSnapping` on, the free end
  snaps to the grid;
- Escape or a right press lets go of a dragged link, as of a held one,
  reported as dropped;
- the mouse within `LooseEndHoverRadius` (12) of a free end hovers its plug,
  after pins and nodes, the nearer of a plug and a bend point winning.
  `IsLooseEndHovered(out int linkId)` says which link, which is hovered too;
- a press on the plug, or anywhere on the link with
  `ImPatchIO.LinkDetachWithModifierClick` held, picks the link up. It is
  reported destroyed, as a detached link is, and a link is made from its pin
  through its points, as from a press on the pin, though `IsLinkStarted`
  doesn't report it. With `HoldLinksOnClick` on, a click on the plug holds it;
- with `HoldLinksOnClick` on too, a click that detaches a link holds the
  detached end, for the next press to plug in or leave loose;
- a node drag carries the free ends and points of loose links hanging from
  the nodes it moves, as `EndMoved` and `Moved` edits, whether or not points
  are editable.

`LooseEndPlugSize` and `LooseEndHoverRadius` are read when the editor ends.

`IsLinkLeftLoose(out int startedAtAttributeId, out Vector2 endGridSpacePos)`
reports a link left loose this frame, the attribute it came from and its free
end; `IsLinkDropped` doesn't. A picked-up loose link comes back from
`IsLinkDestroyed`, and a carried free end from `GetLinkPointEdits` as an
`EndMoved` edit. The app submits a link left loose from the next frame, or
ignores it (it may refuse one hanging from an input, say). It stops
submitting a picked-up link, and can give its points to what the drag
becomes.

```csharp
// After EndNodeEditor, `carried` being the cable removed on IsLinkDestroyed
// when the drag began from one:
if (NodeEditor.IsLinkLeftLoose(out int hangsFrom, out Vector2 end))
{
    var loose = new Cable { Id = nextId++, From = hangsFrom, LooseEnd = end };
    if (carried is not null)
        loose.Points.AddRange(carried.Points);
    cables.Add(loose);
    carried = null;
}
```

A loose link is never a trunk: pressed with the branch modifier held, it does
what it would without. A branch can be left loose, though (see
[Junctions](#junctions)). A loose link swings between its pin and its plug,
and the plug stays put.

## Junctions

A branch forks from a dot on another link from the same output, its trunk,
instead of leaving its own output pin, so the patch reads as one cable
splitting in two. It is a link like any other, from an output to an input;
its junction only changes how it is drawn and hit-tested, and the app keeps
it.

The app submits a branch with
`Link(int id, int startAttributeId, int endAttributeId, ReadOnlySpan<Vector2> points, LinkJunction junction)`,
or a loose one, hanging from an output, with
`LooseLink(int id, int startAttributeId, Vector2 end, ReadOnlySpan<Vector2> points, LinkJunction junction)`.
`LinkJunction(int TrunkLinkId, int PointIndex, bool OnLinkBeingMade = false)`
names the trunk and which of its bend points, counted from its output end,
the branch hangs from. The branch's own points run from the junction, its
output end, to its input or free end.

A junction holds when the trunk is submitted this frame, joins two pins (a
loose link is never a trunk), runs from the branch's output and has that
point. A trunk may be a branch too, if the chain of trunks above reaches a
link leaving its pin within 16 trunks; a longer chain is taken for a loop.
ImPatch checks once every link is submitted, so the order of submission
doesn't matter. Where the junction doesn't hold, the branch runs from its
pin as if it had none.

Where it holds, the branch leaves the trunk's point on the way the trunk runs
through it. A dot of radius `ImPatchStyle.JunctionDotRadius` (5 screen
pixels) is drawn there over both links, once however many branches share the
point, in the trunk's colour for its state, half as large again while the
point is hovered or dragged. The branch is hovered and box-selected along its
own curve, not by its output pin; the minimap draws no dot. Dragging the
trunk's point moves the fork. As the junction names the point by index, the
app keeps it right when the trunk gains or loses points.

To let the user branch, set `NodeEditor.GetIO().LinkBranchModifier` to a
`ModifierKey` (`ModifierKey.None`, the default, is off), with
`EditableLinkPoints` on. Holding it, a left press on a link between two pins,
away from its pins, starts a new link from the link's output. On a bend
point the branch hangs from that point. Elsewhere it hangs from a new point
where the curve passes nearest the mouse, added to the trunk as an `Added`
edit only once the branch is made or left loose. The new link is dragged,
held, made, left loose or let go of as one from the output's pin, and
`IsLinkStarted` reports that pin. The press neither selects nor changes the
trunk. With the detach modifier held as well, the press detaches instead.

`IsLinkBranching(out int trunkLinkId, out int pointIndex)` says that the link
being made branches, from which link (by its id this frame) and which point.
It is valid while the link is being made or held, and in the frame it is
made, left loose or dropped; it is false once the trunk is no longer
submitted, or no longer runs from the same output. A point the press is
adding counts as added in `pointIndex`, so the app makes the frame's point
edits first, then adds the new link with its junction.

A branch detached or picked up by its far end keeps its junction while
dragged: it is still drawn from its dot, and `IsLinkBranching` reports it, so
the app makes it a branch again. For the detach modifier, a branch's output
end is its dot.

A trunk being re-plugged can keep its branches. When the app removes it on
`IsLinkDestroyed`, it hangs the branches from the link being made with
`LinkJunction.BeingMade(pointIndex)`. That holds while the link being made
runs from the branches' output and has the point, so a trunk detached at its
output end holds none up. Made again from the same output, the app points
the branches at the new link; dropped, left loose or made from another
output, it clears their junctions and they run from their own pins.

The handler below covers bend points, loose links and junctions together.
`cables`, `carried` and `nextId` are the app's fields, and `IsOutput` its own
knowledge of which attributes are outputs.

```csharp
NodeEditor.GetIO().EditableLinkPoints = true;
NodeEditor.GetIO().LooseLinkEnds = true;
NodeEditor.GetIO().LinkBranchModifier = ModifierKey.Alt;

// After EndNodeEditor:
// 1. The point edits, as in Bend points, calling ShiftJunctions(c.Id,
//    edit.Index, +1) after an Added edit and (..., -1) after a Removed one.

// 2. A link pulled off or picked up: take it away, keep it to hand,
//    and hang its branches from the link being made.
if (NodeEditor.IsLinkDestroyed(out int goneId) && Find(goneId) is Cable gone)
{
    cables.Remove(gone);
    carried = gone;
    foreach (Cable c in cables)
        if (c.Junction is LinkJunction j && !j.OnLinkBeingMade && j.TrunkLinkId == goneId)
            c.Junction = LinkJunction.BeingMade(j.PointIndex);
}

// 3. The link being made has ended.
bool branching = NodeEditor.IsLinkBranching(out int trunkId, out int pointIndex);
bool made = NodeEditor.IsLinkCreated(out int output, out int input);
bool leftLoose = NodeEditor.IsLinkLeftLoose(out int hangsFrom, out Vector2 end);
if (made || leftLoose)
{
    var c = made
        ? new Cable { Id = nextId++, From = output, To = input }
        : new Cable { Id = nextId++, From = hangsFrom, LooseEnd = end };
    if (carried is not null)
        c.Points.AddRange(carried.Points);
    if (branching)
        c.Junction = new LinkJunction(trunkId, pointIndex);
    cables.Add(c);
    bool sameOutput = made && carried is not null &&
        output == (IsOutput(carried.From) ? carried.From : carried.To);
    Replug(sameOutput ? c : null);
}
else if (NodeEditor.IsLinkDropped())
{
    Replug(null);
}

void ShiftJunctions(int trunk, int index, int by)
{
    foreach (Cable c in cables)
    {
        if (c.Junction is not LinkJunction j || j.OnLinkBeingMade || j.TrunkLinkId != trunk)
            continue;
        if (by < 0 && j.PointIndex == index)
            c.Junction = null;                    // its point went
        else if (j.PointIndex > index || (by > 0 && j.PointIndex == index))
            c.Junction = j with { PointIndex = j.PointIndex + by };
    }
}

// Branches on the link being made follow the link it became, or go home.
void Replug(Cable? becomes)
{
    foreach (Cable c in cables)
        if (c.Junction is LinkJunction { OnLinkBeingMade: true } j)
            c.Junction = becomes is null ? null : new LinkJunction(becomes.Id, j.PointIndex);
    carried = null;
}
```

A branch sags by its own slack, swings from its dot, which stays put, and
carries its label on its own curve.

## Labels

A label is a short text on a small round-ended tag, on a link at the middle
of its curve or beside a pin on the side away from its node: a channel count
on a cable, say.

`SetNextLinkLabel(string? text)` labels the next link submitted, by `Link` or
`LooseLink` (any overload), for this frame. Call it between `BeginNodeEditor`
and that call, outside any node. `SetNextPinLabel(string? text)` labels the
next pin attribute begun (`BeginInputAttribute` or `BeginOutputAttribute`):
call it inside a node, just before the attribute. A static attribute has no
pin and doesn't take one. Null or empty gives no label, and only the next
link or pin takes it. A pin label no pin of its node takes is dropped when
the node ends, and a link label nothing takes at the next
`BeginNodeEditor`. The app sets labels every frame they should show.

A link's tag sits on the middle, by length, of the longest piece of its drawn
curve (between two of its pins, free end, bend points or branch dot),
centred on the curve and level whichever way the curve runs. So it never sits
on a bend point or dot, and on a cable bent round a sharp corner it sits
halfway along the longer piece. On a sagging link it sits on the piece as it
hangs. On a swinging link it keeps to the piece longest at rest, so it never
hops between pieces, and rides that piece's middle as it swings. A pin's tag
starts `ImPatchStyle.PinLabelOffset` (8) from the pin's centre, away from the
node (right of an output, left of an input), centred on the pin's height.

| | Link label | Pin label |
|---|---|---|
| Tag | the link's colour for its state | the pin's colour, hovered with the pin |
| Under the tag | the link's outline, if any | `ImPatchCol.PinLabelOutline`, `PinLabelOutlineThickness` (1) each side, keeping it apart from the pin's links |
| Text | `ImPatchCol.LinkLabelText`, taken at `Link` | `ImPatchCol.PinLabelText`; both pin colours taken as the attribute begins |

A tag is its text's size at `ImPatchStyle.LabelFontSize`, plus `LabelPadding`
(3, 1) each side, in screen pixels; a `LabelFontSize` of 0, the default,
takes ImGui's font size when the editor ends. `LabelFontSize`,
`LabelPadding`, `PinLabelOffset` and `PinLabelOutlineThickness` are style
fields, not style variables, read when the editor ends for every label.

Labels take no mouse: a press on one reaches whatever is under it. After
`EndNodeEditor`, `TryGetLinkLabelRect(int linkId, out Vector2 min, out Vector2 max)`
and `TryGetPinLabelRect(int attributeId, out Vector2 min, out Vector2 max)`
give where a tag was drawn this frame, in screen space, and return false for
a link not submitted this frame or for one, or a pin, with no label. An app
can use them for a tooltip, or to give labels a mouse of its own. ImPatch
keeps a label's string by reference for the frame; see
[frames and threads](frame-and-threads.md) for what that means.

```csharp
// Inside a node: a label beside its output pin.
NodeEditor.SetNextPinLabel("2");
NodeEditor.BeginOutputAttribute(outId);
ImGui.TextUnformatted("out");
NodeEditor.EndOutputAttribute();

// After EndNodeEditor: a tooltip over a cable's label.
if (NodeEditor.TryGetLinkLabelRect(cable.Id, out Vector2 min, out Vector2 max) &&
    ImGui.IsMouseHoveringRect(min, max) && ImGui.BeginTooltip())
{
    ImGui.TextUnformatted("Channels on this cable");
    ImGui.EndTooltip();
}
```

## Sag

A link can hang like a cable: a little longer than its straight path, so it
droops, most at its middle.

`ImPatchStyle.LinkSlack` says how much longer than its straight path a link
hangs, as a fraction: 0.05 is 5 % longer. The default, 0, draws and
hit-tests exactly imnodes' curve, as does a value below zero or not a number.
Each link takes the slack at its `Link` call, so push
`ImPatchStyleVar.LinkSlack` around one link to give it its own; the link
being made takes the style's value when the editor ends.

Each piece of the curve between two knots (pins, bend points, a free end, a
branch's dot) droops below the curve imnodes would draw. At its middle it
droops by its horizontal span times √(105 · slack / 256), which makes a level
piece about `slack` longer than a straight line: a level link 300 px wide
with a slack of 0.05 droops about 43 px. The droop is spread along the piece
as 16 t²(1 − t)², zero at both ends with no slope there. So:

- a wider piece droops further, a piece running straight up or down not at
  all, and a steep one only a little;
- the curve leaves and reaches every knot as before, level at a pin and along
  the bisector at a bend point, and the pieces still meet smoothly;
- an app that zooms by scaling its node positions keeps the same shape, as
  the droop grows with the span.

Hover, the box selector, the minimap, a point added by a double-click, a
branch's new point and a label all follow the curve as it hangs. With bend
points, each piece hangs between its own two knots, like a cable slung over
pegs. A loose link hangs down to its plug, which stays level. A branch leaves
its dot on the trunk's way, which sag doesn't change, then sags itself.
[Swing](#swing) needs sag: a taut link has nothing to swing.

```csharp
NodeEditor.GetStyle().LinkSlack = 0.05f;    // every link, and the link being made

NodeEditor.PushStyleVar(ImPatchStyleVar.LinkSlack, 0f);   // one link pulled tight
NodeEditor.Link(cable.Id, cable.From, cable.To);
NodeEditor.PopStyleVar();
```

## Swing

A hanging link swings when its ends move: drag a node and its cables lag
behind, swing to and fro, and settle back onto the curve they hang in. The
link being made swings behind the mouse, and goes on swinging as the link it
becomes.

Each piece of a hanging link, between two knots, is a rope of 16 points. Each
step, every point carries on as it was moving, damped, while a spring pulls it
back towards its place on the curve the link hangs in at rest, and it is kept
at its spacing from its neighbours, so a point swung sideways rises, as a
chain's link does. The knots (pins, a free end, bend points, a branch's dot)
never swing. Once every point is within 0.05 px of its place and moving less
than that a step, the rope rests, and the link is drawn and hit-tested
exactly as it hangs still; a resting link costs a comparison of its knots.
Every link comes to rest. A few would not by themselves: one that doubles
back can stop with a small fold beside its curve, and one that is slow, or far
from the grid's origin, can sway on once its damping is too small for a float
to hold. So a link still off its curve when any swing would have died down,
6.5 seconds after its knots last moved with the default period and fade, is
eased onto it.

Switch it on with `NodeEditor.GetIO().SwingingLinks = true` (off by default;
off, links hang still). Only links with a slack above zero swing.

| Setting | Default | What it does |
|---|---|---|
| `ImPatchIO.LinkSwingStep` | 1/60 s | How far the ropes step each frame; taken as at most 1/20; 0 or less holds every swing still. |
| `ImPatchStyle.LinkSwingPeriod` | 0.8 s | How long a swing to and fro takes (the spring's period); at least 0.05. |
| `ImPatchStyle.LinkSwingFade` | 0.3 s | How fast a swing dies down: the time for a point's speed to fall to about a third (1/e). |

The period and fade are style fields, not style variables, read when the
editor ends. At a fade of 0 a point keeps none of its motion from one step to
the next, so a link doesn't swing to and fro; the spring eases it back onto
its curve instead. The ropes step once per `EndNodeEditor` by
`LinkSwingStep`, never by ImGui's measured frame time, so the same frames
give the same picture every time, and 1/60 s is real time on a 60 Hz
display. For real time at another refresh rate, set `LinkSwingStep` to
`ImGui.GetIO().DeltaTime` each frame; a changing step carries the swing over.

A link swings when its knots move: a node dragged or moved by the app, a
bend point dragged, a free end moved, or its slack changed. Links new to the
editor start at rest, as do links whose pins, junction or number of knots
change, and every link when swing is switched on. A pan never sets a link
swinging: the ropes live in grid space. A link made or left loose takes over
the swing of the link being made if the app submits it in the next frame,
and a link pulled off a pin or picked up hands its swing to the link being
made. Hover, the box selector, the minimap, a point added by a double-click,
a branch begun and a label all follow a link as it swings.

After `EndNodeEditor`, `GetLinkSwing(int linkId)` gives how far a link swings
from its curve this frame, at its furthest, in pixels: 0 while it rests,
doesn't swing (swing off, or no slack) or wasn't submitted.
`GetSwingOfLinkBeingMade()` gives the same for the link being made, 0 when
there is none. An app that redraws only when something changes can go on
redrawing while any of these is above zero. To skip the frames that look like
the last without working out why, use a `FrameGuard`
([frame-and-threads.md](frame-and-threads.md#a-frame-that-looks-like-the-last)).

Three calls, made between `BeginNodeEditor` and `EndNodeEditor`, act on the
frame they are made in:

- `CarryLinkSwing()`: this frame's moves are the view's, not the links' own.
  An app that zooms by scaling its node positions (with its bend points and
  free ends) calls it in the frame it rescales. A swinging link keeps its
  swing, scaled with each piece; a link at rest stays at rest. A pan needs
  no call;
- `SettleLinks()`: every link, the link being made too, stops swinging and
  rests on its curve. It is for an app that puts a different graph into the
  same editor context; a new context starts at rest anyway;
- `ShakeLinks()`: every link that swings flails as though its nodes had a
  moment ago shrunk to empty boxes at their corners, pulling its pins in,
  then falls back and settles. An app can call it as its window comes back
  from being minimised, to have the cables drop back into place. Links that
  don't swing, links new this frame and the link being made are left alone,
  a settle or carry in the same frame outweighs a shake, and with swing off
  a shake does nothing.

Sometimes ImGui skips the canvas for a frame: its window is minimised,
collapsed or clipped away, and `BeginChild` returns false. A minimised window
does this when its platform backend reports a display of zero size, as many
do. ImGui lays nothing out on such a frame, so every node measures as an
empty box at its corner, its pins pulled in. Were the ropes to step then,
every hanging link would be yanked towards those corners and flail when the
window came back. So a frame ImGui skips moves nothing: the ropes don't step,
a link at rest stays at rest, and a swinging one holds still and swings on
once frames are laid out again. A carry, settle or shake asked for on a
skipped frame holds for the next frame laid out, so the app can call
`ShakeLinks` as soon as it learns the window is coming back. That flail is
what `ShakeLinks` gives, on purpose.

```csharp
NodeEditor.GetIO().SwingingLinks = true;
NodeEditor.BeginNodeEditor();
if (patchReplaced) NodeEditor.SettleLinks();   // another graph in this editor context
if (zoomed) NodeEditor.CarryLinkSwing();       // positions were scaled this frame
if (windowRestored) NodeEditor.ShakeLinks();   // flail and drop back
// ... nodes, then Submit for each cable ...
NodeEditor.EndNodeEditor();

bool moving = NodeEditor.GetSwingOfLinkBeingMade() > 0f;
foreach (Cable c in cables)
    moving |= NodeEditor.GetLinkSwing(c.Id) > 0f;
if (moving)
    RequestRedraw();                           // the app's own
```

## Points on a link's curve

`GetLinkCurvePoint(ReadOnlySpan<Vector2> knots, int piece, float t, float slack = 0f)`
gives a point on a link's curve as ImPatch draws it at rest. An app can use
it to place something on a link, and a test to find one.

- `knots` are the link's knots from its output end: its output pin, its bend
  points, and its input pin or free end (a loose link hanging from an input
  starts at its free end). There must be at least two.
- `piece` picks the piece, from 0 (first knot to second) to
  `knots.Length - 2`.
- `t` runs from 0 to 1 along the piece, by the curve's parameter, not by
  length.
- `slack` is the link's `LinkSlack`, for the curve as it hangs.

With two knots and no slack it is imnodes' own curve. The knots may be in
screen or grid space, since the curve has the same shape in both. A drawn
link is this curve cut into straight segments, its vertices on the curve.
The call needs no context; it throws `ArgumentException` for fewer than two
knots and `ArgumentOutOfRangeException` for a piece out of range.

It gives the curve at rest, so a swinging link is drawn off it until it
settles. It always leaves the first knot level, as from a pin, whereas a
branch leaves its dot along the trunk: for a branch's first piece the result
is not the drawn curve, though its later pieces match.

ImPatch has no call that returns where a pin is. A pin stands on its node's
left edge for an input or right edge for an output, `ImPatchStyle.PinOffset`
outside it, level with the vertical middle of its attribute's ImGui item. The
app can read that middle with `ImGui.GetItemRectMin()` and
`ImGui.GetItemRectMax()` straight after `EndInputAttribute` or
`EndOutputAttribute`, and the edges from `GetNodeScreenSpacePos` and
`GetNodeDimensions`, as the tests do.

```csharp
// Knots in grid space, from the output end.
Span<Vector2> knots = stackalloc Vector2[cable.Points.Count + 2];
knots[0] = outputPinGrid;
for (int i = 0; i < cable.Points.Count; i++)
    knots[i + 1] = cable.Points[i];
knots[^1] = cable.To != -1 ? inputPinGrid : cable.LooseEnd;

// A quarter of the way along the first piece, hanging as the link does.
Vector2 at = NodeEditor.GetLinkCurvePoint(knots, 0, 0.25f, cable.Slack);
```
