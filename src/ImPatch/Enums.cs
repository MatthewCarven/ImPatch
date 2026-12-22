// Ported from imnodes (commit b2ec254), imnodes.h and imnodes_internal.h.
// imnodes is MIT-licensed, Copyright (c) 2019 Johann Muszynski: see
// LICENSE-imnodes.md beside this file.

namespace ImPatch;

/// <summary>The colours in <see cref="ImPatchStyle.Colors"/> (imnodes'
/// <c>ImNodesCol_</c>), in imnodes' order, then this library's own
/// (<see cref="LinkOutline"/>, <see cref="LinkOutlineHovered"/>,
/// <see cref="LinkOutlineSelected"/>).</summary>
public enum ImPatchCol
{
    /// <summary>A node's body.</summary>
    NodeBackground = 0,

    /// <summary>A node's body while the mouse is over it.</summary>
    NodeBackgroundHovered,

    /// <summary>A selected node's body.</summary>
    NodeBackgroundSelected,

    /// <summary>The line round a node, drawn with
    /// <see cref="ImPatchStyleFlags.NodeOutline"/> on.</summary>
    NodeOutline,

    /// <summary>A node's title bar (<see cref="NodeEditor.BeginNodeTitleBar"/>).</summary>
    TitleBar,

    /// <summary>A node's title bar while the mouse is over the node.</summary>
    TitleBarHovered,

    /// <summary>A selected node's title bar.</summary>
    TitleBarSelected,

    /// <summary>A link. Taken per link at <see cref="NodeEditor.Link(int, int, int)"/>,
    /// so a colour pushed around one call colours that link alone.</summary>
    Link,

    /// <summary>A link while the mouse is over it. Taken per link, as
    /// <see cref="Link"/>.</summary>
    LinkHovered,

    /// <summary>A selected link. Taken per link, as <see cref="Link"/>.</summary>
    LinkSelected,

    /// <summary>A pin. Taken per pin as its attribute begins.</summary>
    Pin,

    /// <summary>A pin while the mouse is over it.</summary>
    PinHovered,

    /// <summary>The inside of the box drawn by a drag on empty canvas.</summary>
    BoxSelector,

    /// <summary>The edge of the box drawn by a drag on empty canvas.</summary>
    BoxSelectorOutline,

    /// <summary>The canvas behind everything.</summary>
    GridBackground,

    /// <summary>The grid's lines, drawn with
    /// <see cref="ImPatchStyleFlags.GridLines"/> on.</summary>
    GridLine,

    /// <summary>The two grid lines through the grid's origin, drawn with
    /// <see cref="ImPatchStyleFlags.GridLinesPrimary"/> on.</summary>
    GridLinePrimary,

    /// <summary>The minimap's background (<see cref="NodeEditor.MiniMap"/>).</summary>
    MiniMapBackground,

    /// <summary>The minimap's background while the mouse is over it.</summary>
    MiniMapBackgroundHovered,

    /// <summary>The line round the minimap.</summary>
    MiniMapOutline,

    /// <summary>The line round the minimap while the mouse is over it.</summary>
    MiniMapOutlineHovered,

    /// <summary>A node, drawn small in the minimap.</summary>
    MiniMapNodeBackground,

    /// <summary>A node in the minimap while the mouse is over it there.</summary>
    MiniMapNodeBackgroundHovered,

    /// <summary>A selected node in the minimap.</summary>
    MiniMapNodeBackgroundSelected,

    /// <summary>The line round a node in the minimap.</summary>
    MiniMapNodeOutline,

    /// <summary>A link in the minimap.</summary>
    MiniMapLink,

    /// <summary>A selected link in the minimap.</summary>
    MiniMapLinkSelected,

    /// <summary>The part of the graph the canvas shows, drawn over the
    /// minimap.</summary>
    MiniMapCanvas,

    /// <summary>The edge of the part of the graph the canvas shows, in the
    /// minimap.</summary>
    MiniMapCanvasOutline,

    /// <summary>The outline drawn round a link, under it, when its
    /// <see cref="ImPatchStyleVar.LinkOutlineThickness"/> is above zero. Taken
    /// per link at <see cref="NodeEditor.Link(int, int, int)"/>, as the link colours are.
    /// Not in imnodes.</summary>
    LinkOutline,

    /// <summary>The outline of a hovered link, so an outline can suit the
    /// link's hover colour as <see cref="LinkOutline"/> suits its own. Taken
    /// per link at <see cref="NodeEditor.Link(int, int, int)"/>; the presets give it
    /// <see cref="LinkOutline"/>'s colour. Not in imnodes.</summary>
    LinkOutlineHovered,

    /// <summary>The outline of a selected link (as
    /// <see cref="LinkOutlineHovered"/> for <see cref="LinkSelected"/>). Not
    /// in imnodes.</summary>
    LinkOutlineSelected,

    /// <summary>The text of a link's label
    /// (<see cref="NodeEditor.SetNextLinkLabel"/>), on a tag in the link's
    /// colour for its state. Taken per link at <see cref="NodeEditor.Link(int, int, int)"/>,
    /// as the link colours are, so an app can push one that reads on each
    /// link's colour. Not in imnodes.</summary>
    LinkLabelText,

    /// <summary>The text of a pin's label
    /// (<see cref="NodeEditor.SetNextPinLabel"/>), on a tag in the pin's
    /// colour for its state. Taken per pin as the attribute begins, as the
    /// pin colours are. Not in imnodes.</summary>
    PinLabelText,

    /// <summary>The outline round a pin's label tag,
    /// <see cref="ImPatchStyle.PinLabelOutlineThickness"/> each side, so the
    /// tag stands off the links leaving its pin, which are often the pin's
    /// colour too. Taken per pin as the attribute begins. Not in
    /// imnodes.</summary>
    PinLabelOutline,

    /// <summary>How many colours there are: the length of
    /// <see cref="ImPatchStyle.Colors"/>. Not a colour.</summary>
    Count,
}

/// <summary>The style values <see cref="NodeEditor.PushStyleVar(ImPatchStyleVar, float)"/>
/// can change (imnodes' <c>ImNodesStyleVar_</c>, then this library's own,
/// <see cref="LinkOutlineThickness"/>). <see cref="NodePadding"/>,
/// <see cref="MiniMapPadding"/> and <see cref="MiniMapOffset"/> are vectors;
/// the rest are floats.</summary>
public enum ImPatchStyleVar
{
    /// <summary><see cref="ImPatchStyle.GridSpacing"/>, a float.</summary>
    GridSpacing = 0,

    /// <summary><see cref="ImPatchStyle.NodeCornerRounding"/>, a float.</summary>
    NodeCornerRounding,

    /// <summary><see cref="ImPatchStyle.NodePadding"/>, a vector.</summary>
    NodePadding,

    /// <summary><see cref="ImPatchStyle.NodeBorderThickness"/>, a float.</summary>
    NodeBorderThickness,

    /// <summary>A link's thickness, taken per link at
    /// <see cref="NodeEditor.Link(int, int, int)"/>, so a value pushed around one link draws
    /// that link alone thicker or thinner. imnodes read it once for every
    /// link when the editor ended.</summary>
    LinkThickness,

    /// <summary><see cref="ImPatchStyle.LinkLineSegmentsPerLength"/>, a float.</summary>
    LinkLineSegmentsPerLength,

    /// <summary><see cref="ImPatchStyle.LinkHoverDistance"/>, a float.</summary>
    LinkHoverDistance,

    /// <summary><see cref="ImPatchStyle.PinCircleRadius"/>, a float.</summary>
    PinCircleRadius,

    /// <summary><see cref="ImPatchStyle.PinQuadSideLength"/>, a float.</summary>
    PinQuadSideLength,

    /// <summary><see cref="ImPatchStyle.PinTriangleSideLength"/>, a float.</summary>
    PinTriangleSideLength,

    /// <summary><see cref="ImPatchStyle.PinLineThickness"/>, a float.</summary>
    PinLineThickness,

    /// <summary><see cref="ImPatchStyle.PinHoverRadius"/>, a float.</summary>
    PinHoverRadius,

    /// <summary><see cref="ImPatchStyle.PinOffset"/>, a float.</summary>
    PinOffset,

    /// <summary><see cref="ImPatchStyle.MiniMapPadding"/>, a vector.</summary>
    MiniMapPadding,

    /// <summary><see cref="ImPatchStyle.MiniMapOffset"/>, a vector.</summary>
    MiniMapOffset,

    /// <summary>How far a link's outline shows on each side of it, taken per
    /// link at <see cref="NodeEditor.Link(int, int, int)"/>. Zero, the default, draws no
    /// outline. Not in imnodes.</summary>
    LinkOutlineThickness,

    /// <summary>The radius a link's bend points are drawn at, in screen
    /// pixels (plan step W4). Not in imnodes.</summary>
    LinkPointRadius,

    /// <summary>How near the mouse must be to a link's bend point to hover
    /// it, in screen pixels (plan step W4). Not in imnodes.</summary>
    LinkPointHoverRadius,

    /// <summary>The size of the plug drawn at a loose link's free end, in
    /// screen pixels (plan step W5). Not in imnodes.</summary>
    LooseEndPlugSize,

    /// <summary>How near the mouse must be to a loose link's free end to
    /// hover its plug, in screen pixels (plan step W5). Not in
    /// imnodes.</summary>
    LooseEndHoverRadius,

    /// <summary>The radius of the dot a branch hangs from, in screen pixels
    /// (plan step W6). Not in imnodes.</summary>
    JunctionDotRadius,

    /// <summary>How much longer than its straight path a link hangs, as a
    /// fraction, so it sags (plan step W8); taken per link at
    /// <see cref="NodeEditor.Link(int, int, int)"/>. Zero, the default, draws imnodes'
    /// curve. Not in imnodes.</summary>
    LinkSlack,

    /// <summary>How many style values there are. Not a value.</summary>
    Count,
}

/// <summary>Switches in <see cref="ImPatchStyle.Flags"/> (imnodes'
/// <c>ImNodesStyleFlags_</c>). Bit 1 is unused, as in imnodes.</summary>
[Flags]
public enum ImPatchStyleFlags
{
    /// <summary>None of them.</summary>
    None = 0,

    /// <summary>Draws a line round each node (<see cref="ImPatchCol.NodeOutline"/>,
    /// <see cref="ImPatchStyle.NodeBorderThickness"/>). On by default.</summary>
    NodeOutline = 1 << 0,

    /// <summary>Draws the grid's lines on the canvas, every
    /// <see cref="ImPatchStyle.GridSpacing"/>. On by default.</summary>
    GridLines = 1 << 2,

    /// <summary>Draws the two grid lines through the grid's origin in
    /// <see cref="ImPatchCol.GridLinePrimary"/>.</summary>
    GridLinesPrimary = 1 << 3,

    /// <summary>A dragged node's origin snaps to the nearest grid point, and
    /// <see cref="NodeEditor.SnapNodeToGrid"/> snaps a node's; off, that call
    /// does nothing.</summary>
    GridSnapping = 1 << 4,
}

/// <summary>How a pin is drawn (imnodes' <c>ImNodesPinShape_</c>), sized by
/// <see cref="ImPatchStyle.PinCircleRadius"/>,
/// <see cref="ImPatchStyle.PinTriangleSideLength"/> and
/// <see cref="ImPatchStyle.PinQuadSideLength"/>.</summary>
public enum PinShape
{
    /// <summary>A circle's outline, <see cref="ImPatchStyle.PinLineThickness"/>
    /// thick.</summary>
    Circle,

    /// <summary>A filled circle. The default.</summary>
    CircleFilled,

    /// <summary>An equilateral triangle's outline, pointing right whichever
    /// side of its node the pin is on.</summary>
    Triangle,

    /// <summary>A filled equilateral triangle, pointing right.</summary>
    TriangleFilled,

    /// <summary>A square's outline.</summary>
    Quad,

    /// <summary>A filled square.</summary>
    QuadFilled,
}

/// <summary>How an attribute's pin behaves (imnodes'
/// <c>ImNodesAttributeFlags_</c>), set with
/// <see cref="NodeEditor.PushAttributeFlag"/> around the attributes they
/// apply to.</summary>
[Flags]
public enum AttributeFlags
{
    /// <summary>None of them: the default.</summary>
    None = 0,

    /// <summary>A left press and drag on a pin detaches a link connected to
    /// it. The caller deletes the link, on <see cref="NodeEditor.IsLinkDestroyed"/>.</summary>
    EnableLinkDetachWithDragClick = 1 << 0,

    /// <summary>A link being dragged reports created and destroyed events as
    /// it snaps to pins and leaves them, so the caller can preview it.</summary>
    EnableLinkCreationOnSnap = 1 << 1,
}

/// <summary>The corner of the canvas the minimap sits in (imnodes'
/// <c>ImNodesMiniMapLocation_</c>).</summary>
public enum MiniMapLocation
{
    /// <summary>The canvas's bottom left corner.</summary>
    BottomLeft,

    /// <summary>The canvas's bottom right corner.</summary>
    BottomRight,

    /// <summary>The canvas's top left corner, the default.</summary>
    TopLeft,

    /// <summary>The canvas's top right corner.</summary>
    TopRight,
}

/// <summary>
/// A keyboard modifier, read from ImGui's IO each frame. imnodes takes a
/// pointer to a <c>bool</c> such as <c>&amp;ImGui::GetIO().KeyCtrl</c>
/// instead; this names the same four flags without unsafe code.
/// </summary>
public enum ModifierKey
{
    /// <summary>No modifier: the feature is off (imnodes' null pointer).</summary>
    None,

    /// <summary>Ctrl (ImGui's <c>KeyCtrl</c>).</summary>
    Ctrl,

    /// <summary>Shift (ImGui's <c>KeyShift</c>).</summary>
    Shift,

    /// <summary>Alt (ImGui's <c>KeyAlt</c>).</summary>
    Alt,

    /// <summary>Super (ImGui's <c>KeySuper</c>): the Windows key on
    /// Windows.</summary>
    Super,
}

/// <summary>Where in the API calls the context is (imnodes'
/// <c>ImNodesScope_</c>), for checking call order.</summary>
[Flags]
internal enum Scope
{
    None = 1,
    Editor = 1 << 1,
    Node = 1 << 2,
    Attribute = 1 << 3,
}

/// <summary>imnodes' <c>ImNodesAttributeType_</c>.</summary>
internal enum AttributeType
{
    None,
    Input,
    Output,
}

/// <summary>The link events of one frame (imnodes' <c>ImNodesUIState_</c>).</summary>
[Flags]
internal enum UIState
{
    None = 0,
    LinkStarted = 1 << 0,
    LinkDropped = 1 << 1,
    LinkCreated = 1 << 2,

    /// <summary>A link was let go of on free canvas and left loose there
    /// (<see cref="ImPatchIO.LooseLinkEnds"/>, plan step W5). Not in
    /// imnodes.</summary>
    LinkLeftLoose = 1 << 3,
}

/// <summary>What a press on the canvas started (imnodes'
/// <c>ImNodesClickInteractionType_</c>), in imnodes' order, then this
/// library's own (<see cref="WaitForRelease"/>, <see cref="LinkPoint"/>).</summary>
internal enum ClickInteractionType
{
    Node,
    Link,
    LinkCreation,
    Panning,
    BoxSelection,
    ImGuiItem,
    None,

    /// <summary>A press ended a held link (plan step W3): nothing else
    /// happens until the left and right buttons are both up, so the press
    /// neither selects, drags nor boxes anything, the minimap doesn't move
    /// the view under it, and a right-button release opens no menu on what
    /// it lies over. Not in imnodes.</summary>
    WaitForRelease,

    /// <summary>A link's bend point is being dragged (plan step W4,
    /// <see cref="ImPatchIO.EditableLinkPoints"/>). Not in imnodes.</summary>
    LinkPoint,
}

/// <summary>What happened to a link's bend point (plan step W4; not in
/// imnodes): see <see cref="LinkPointEdit"/>.</summary>
public enum LinkPointEditKind
{
    /// <summary>A point was added, by a double-click on the link.</summary>
    Added,

    /// <summary>A point moved: dragged, or carried with both of the link's
    /// nodes as they were dragged.</summary>
    Moved,

    /// <summary>A point was removed, by a double-click on it.</summary>
    Removed,

    /// <summary>A loose link's free end moved, carried with its node as the
    /// node was dragged (<see cref="ImPatchIO.LooseLinkEnds"/>, plan step W5).
    /// The index is -1 and the position is the end's new place.</summary>
    EndMoved,
}

/// <summary>
/// An edit to a link's bend points that the app makes to its own copy (plan
/// step W4; not in imnodes): the library keeps no points of its own, and
/// draws next frame what the app then passes to <see cref="NodeEditor.Link(int, int, int, System.ReadOnlySpan{System.Numerics.Vector2})"/>.
/// Read with <see cref="NodeEditor.GetLinkPointEdits"/> after
/// <see cref="NodeEditor.EndNodeEditor"/>, and apply in order.
/// </summary>
/// <param name="Kind">Added, moved or removed.</param>
/// <param name="LinkId">The link's id, as passed to <c>Link</c>.</param>
/// <param name="Index">The point's index, counted from the link's output
/// end: where an added point goes (the points from there on move up one),
/// which point moved, or which went.</param>
/// <param name="Position">Where the point now is, in grid space (the space of
/// <see cref="NodeEditor.SetNodeGridSpacePos"/>); for a removed point, where
/// it was.</param>
public readonly record struct LinkPointEdit(LinkPointEditKind Kind, int LinkId, int Index, System.Numerics.Vector2 Position);

/// <summary>imnodes' <c>ImNodesLinkCreationType_</c>.</summary>
internal enum LinkCreationType
{
    Standard,
    FromDetach,
}
