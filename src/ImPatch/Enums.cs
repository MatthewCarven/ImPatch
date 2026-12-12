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
    NodeBackground = 0,
    NodeBackgroundHovered,
    NodeBackgroundSelected,
    NodeOutline,
    TitleBar,
    TitleBarHovered,
    TitleBarSelected,
    Link,
    LinkHovered,
    LinkSelected,
    Pin,
    PinHovered,
    BoxSelector,
    BoxSelectorOutline,
    GridBackground,
    GridLine,
    GridLinePrimary,
    MiniMapBackground,
    MiniMapBackgroundHovered,
    MiniMapOutline,
    MiniMapOutlineHovered,
    MiniMapNodeBackground,
    MiniMapNodeBackgroundHovered,
    MiniMapNodeBackgroundSelected,
    MiniMapNodeOutline,
    MiniMapLink,
    MiniMapLinkSelected,
    MiniMapCanvas,
    MiniMapCanvasOutline,

    /// <summary>The outline drawn round a link, under it, when its
    /// <see cref="ImPatchStyleVar.LinkOutlineThickness"/> is above zero. Taken
    /// per link at <see cref="NodeEditor.Link"/>, as the link colours are.
    /// Not in imnodes.</summary>
    LinkOutline,

    /// <summary>The outline of a hovered link, so an outline can suit the
    /// link's hover colour as <see cref="LinkOutline"/> suits its own. Taken
    /// per link at <see cref="NodeEditor.Link"/>; the presets give it
    /// <see cref="LinkOutline"/>'s colour. Not in imnodes.</summary>
    LinkOutlineHovered,

    /// <summary>The outline of a selected link (as
    /// <see cref="LinkOutlineHovered"/> for <see cref="LinkSelected"/>). Not
    /// in imnodes.</summary>
    LinkOutlineSelected,

    /// <summary>The text of a link's label
    /// (<see cref="NodeEditor.SetNextLinkLabel"/>), on a tag in the link's
    /// colour for its state. Taken per link at <see cref="NodeEditor.Link"/>,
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
    Count,
}

/// <summary>The style values <see cref="NodeEditor.PushStyleVar(ImPatchStyleVar, float)"/>
/// can change (imnodes' <c>ImNodesStyleVar_</c>, then this library's own,
/// <see cref="LinkOutlineThickness"/>). <see cref="NodePadding"/>,
/// <see cref="MiniMapPadding"/> and <see cref="MiniMapOffset"/> are vectors;
/// the rest are floats.</summary>
public enum ImPatchStyleVar
{
    GridSpacing = 0,
    NodeCornerRounding,
    NodePadding,
    NodeBorderThickness,

    /// <summary>A link's thickness, taken per link at
    /// <see cref="NodeEditor.Link"/>, so a value pushed around one link draws
    /// that link alone thicker or thinner. imnodes read it once for every
    /// link when the editor ended.</summary>
    LinkThickness,
    LinkLineSegmentsPerLength,
    LinkHoverDistance,
    PinCircleRadius,
    PinQuadSideLength,
    PinTriangleSideLength,
    PinLineThickness,
    PinHoverRadius,
    PinOffset,
    MiniMapPadding,
    MiniMapOffset,

    /// <summary>How far a link's outline shows on each side of it, taken per
    /// link at <see cref="NodeEditor.Link"/>. Zero, the default, draws no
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
    /// <see cref="NodeEditor.Link"/>. Zero, the default, draws imnodes'
    /// curve. Not in imnodes.</summary>
    LinkSlack,
    Count,
}

/// <summary>imnodes' <c>ImNodesStyleFlags_</c>. Bit 1 is unused, as in
/// imnodes.</summary>
[Flags]
public enum ImPatchStyleFlags
{
    None = 0,
    NodeOutline = 1 << 0,
    GridLines = 1 << 2,
    GridLinesPrimary = 1 << 3,
    GridSnapping = 1 << 4,
}

/// <summary>How a pin is drawn (imnodes' <c>ImNodesPinShape_</c>).</summary>
public enum PinShape
{
    Circle,
    CircleFilled,
    Triangle,
    TriangleFilled,
    Quad,
    QuadFilled,
}

/// <summary>How an attribute's pin behaves (imnodes'
/// <c>ImNodesAttributeFlags_</c>).</summary>
[Flags]
public enum AttributeFlags
{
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
    BottomLeft,
    BottomRight,
    TopLeft,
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
    Ctrl,
    Shift,
    Alt,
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
