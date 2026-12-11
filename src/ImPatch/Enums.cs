// Ported from imnodes (commit b2ec254), imnodes.h and imnodes_internal.h.
// imnodes is MIT-licensed, Copyright (c) 2019 Johann Muszynski: see
// LICENSE-imnodes.md beside this file.

namespace CSharpSynthRack.Nodes;

/// <summary>The colours in <see cref="NodesStyle.Colors"/> (imnodes'
/// <c>ImNodesCol_</c>), in imnodes' order, then this library's own
/// (<see cref="LinkOutline"/>, <see cref="LinkOutlineHovered"/>,
/// <see cref="LinkOutlineSelected"/>).</summary>
public enum NodesCol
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
    /// <see cref="NodesStyleVar.LinkOutlineThickness"/> is above zero. Taken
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
    Count,
}

/// <summary>The style values <see cref="NodeEditor.PushStyleVar(NodesStyleVar, float)"/>
/// can change (imnodes' <c>ImNodesStyleVar_</c>, then this library's own,
/// <see cref="LinkOutlineThickness"/>). <see cref="NodePadding"/>,
/// <see cref="MiniMapPadding"/> and <see cref="MiniMapOffset"/> are vectors;
/// the rest are floats.</summary>
public enum NodesStyleVar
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
    Count,
}

/// <summary>imnodes' <c>ImNodesStyleFlags_</c>. Bit 1 is unused, as in
/// imnodes.</summary>
[Flags]
public enum NodesStyleFlags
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
}

/// <summary>What a press on the canvas started (imnodes'
/// <c>ImNodesClickInteractionType_</c>), in imnodes' order, then this
/// library's own (<see cref="WaitForRelease"/>).</summary>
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
}

/// <summary>imnodes' <c>ImNodesLinkCreationType_</c>.</summary>
internal enum LinkCreationType
{
    Standard,
    FromDetach,
}
