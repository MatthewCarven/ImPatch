// Ported from imnodes (commit b2ec254): ImClickInteractionState,
// ImNodesColElement, ImNodesStyleVarElement, ImNodesEditorContext and
// ImNodesContext, imnodes_internal.h. imnodes is MIT-licensed, Copyright (c)
// 2019 Johann Muszynski: see LICENSE-imnodes.md beside this file.

using System.Numerics;
using Hexa.NET.ImGui;

namespace ImPatch;

/// <summary>Called for each minimap node the mouse is over (imnodes'
/// <c>ImNodesMiniMapNodeHoveringCallback</c>).</summary>
public delegate void MiniMapNodeHoveringCallback(int nodeId, object? userData);

/// <summary>The link being made or detached (part of imnodes'
/// <c>ImClickInteractionState</c>).</summary>
internal struct LinkCreationState
{
    public int StartPinIdx;

    /// <summary>The pin the link has snapped to, or -1 (imnodes'
    /// <c>ImOptionalIndex</c>).</summary>
    public int EndPinIdx;
    public LinkCreationType Type;

    /// <summary>The link is held: begun by a click on its pin, it follows
    /// the mouse with no button down until a press ends it
    /// (<see cref="ImPatchIO.HoldLinksOnClick"/>, plan step W3; not in imnodes).
    /// True only while the interaction is <see cref="ClickInteractionType.LinkCreation"/>,
    /// or <see cref="ClickInteractionType.Panning"/> begun while it was
    /// held.</summary>
    public bool Held;

    /// <summary>The link being made branches from a dot on another link, its
    /// trunk, rather than from its pin (plan step W6; not in imnodes): begun
    /// with <see cref="ImPatchIO.LinkBranchModifier"/>, or a branch detached
    /// or picked up by its other end. Its start pin is the trunk's
    /// output's.</summary>
    public bool FromJunction;

    /// <summary>The trunk's two attributes: it is found by them each frame,
    /// as its slot and id may change while the branch is made.</summary>
    public int JunctionTrunkStartAttr, JunctionTrunkEndAttr;

    /// <summary>The trunk's bend point the branch hangs from, counted from
    /// the trunk's output end.</summary>
    public int JunctionPoint;

    /// <summary>The point is not the trunk's yet: it is added, at
    /// <see cref="JunctionPoint"/>, when the branch is made or left
    /// loose.</summary>
    public bool JunctionNewPoint;

    /// <summary>The new point has been reported added: it is added once,
    /// however often the link is made (a pin with
    /// <see cref="AttributeFlags.EnableLinkCreationOnSnap"/> makes it at each
    /// snap).</summary>
    public bool JunctionPointAdded;

    /// <summary>The dot, in grid space, and the way the trunk runs through
    /// it, which the branch leaves on.</summary>
    public Vector2 JunctionGridPos, JunctionWay;
}

/// <summary>The bend point being dragged (plan step W4; not in
/// imnodes).</summary>
internal struct LinkPointDragState
{
    /// <summary>The link's slot.</summary>
    public int LinkIdx;

    /// <summary>The point's index, from the link's output end.</summary>
    public int PointIdx;

    /// <summary>Where the point is, as last reported, in grid space.</summary>
    public Vector2 Position;

    /// <summary>Where the point and the mouse were at the press, in grid
    /// space: the point moves as far as the mouse has since, so it keeps its
    /// place under the mouse, and a mouse that hasn't moved moves it by
    /// exactly nothing.</summary>
    public Vector2 StartPosition, StartMouse;
}

/// <summary>imnodes' <c>ImClickInteractionState</c>: what the current press
/// is doing.</summary>
internal struct ClickInteractionState
{
    public ClickInteractionType Type;
    public LinkCreationState LinkCreation;

    /// <summary>The bend point being dragged, while <see cref="Type"/> is
    /// <see cref="ClickInteractionType.LinkPoint"/>.</summary>
    public LinkPointDragState LinkPoint;

    /// <summary>The box selector, in grid space.</summary>
    public Rect BoxSelectorRect;

    public static ClickInteractionState Initial => new()
    {
        Type = ClickInteractionType.None,
        LinkCreation = new LinkCreationState { EndPinIdx = -1 },
    };
}

/// <summary>A colour pushed with <see cref="NodeEditor.PushColorStyle"/>: the
/// value to restore.</summary>
internal readonly record struct ColElement(uint Color, ImPatchCol Item);

/// <summary>A style value pushed with <see cref="NodeEditor.PushStyleVar(ImPatchStyleVar, float)"/>:
/// the value to restore (a float in <c>X</c>, or a vector).</summary>
internal readonly record struct StyleVarElement(ImPatchStyleVar Item, Vector2 Value);

/// <summary>
/// One canvas's nodes, pins, links, selection, panning and minimap (imnodes'
/// <c>ImNodesEditorContext</c>). Make one per canvas with
/// <see cref="NodeEditor.EditorContextCreate"/>; a context also has a default
/// one.
/// </summary>
public sealed class EditorContext
{
    internal readonly ObjectPool<NodeData> Nodes = new();
    internal readonly ObjectPool<PinData> Pins = new();
    internal readonly ObjectPool<LinkData> Links = new();

    /// <summary>Node slots from bottom to top.</summary>
    internal readonly List<int> NodeDepthOrder = [];

    // ui related fields
    internal Vector2 Panning;
    internal Vector2 AutoPanningDelta;

    /// <summary>The smallest and largest extents of all content, in grid
    /// space. Valid after the last <c>EndNode</c> of a frame.</summary>
    internal Rect GridContentBounds;

    internal readonly List<int> SelectedNodeIndices = [];
    internal readonly List<int> SelectedLinkIndices = [];

    /// <summary>The selected nodes' origins relative to the dragged node's,
    /// for snapping dragged nodes.</summary>
    internal readonly List<Vector2> SelectedNodeOffsets = [];

    /// <summary>The dragged node's origin relative to the mouse.</summary>
    internal Vector2 PrimaryNodeOffset;

    internal ClickInteractionState ClickInteraction = ClickInteractionState.Initial;

    /// <summary>The bend points of a link detached from a pin, in grid space
    /// from its output end, so the link being dragged from its other end
    /// still passes through them; empty for a link begun from a pin (plan
    /// step W4; not in imnodes).</summary>
    internal readonly List<Vector2> LinkCreationPoints = [];

    /// <summary>Where the link being made ended when last drawn, in screen
    /// space: the far end of a trunk being re-plugged, for the branches
    /// hanging from it (plan step W6; not in imnodes).</summary>
    internal Vector2 LinkCreationEnd;

    /// <summary>The link being made's rope (plan step W9; not in imnodes).</summary>
    internal LinkRope RopeBeingMade = new();

    /// <summary>Counts the frames the links' ropes have stepped: the link
    /// being made's rope starts at rest when it wasn't stepped the frame
    /// before.</summary>
    internal int SwingFrame;

    /// <summary>This frame's moves are the view's
    /// (<see cref="NodeEditor.CarryLinkSwing"/>), every rope rests
    /// (<see cref="NodeEditor.SettleLinks"/>), or every rope is shaken
    /// (<see cref="NodeEditor.ShakeLinks"/>). Cleared as a frame that lays
    /// the canvas out ends, so a frame ImGui skips hands them on to the
    /// next.</summary>
    internal bool SwingCarried, SwingSettled, SwingShaken;

    /// <summary>The link being made was made, or left loose, last frame, from
    /// pin <see cref="SwingHandOverStart"/> to <see cref="SwingHandOverEnd"/>
    /// (-1 for loose): the link submitted for it takes its rope.</summary>
    internal bool SwingHandOver;
    internal int SwingHandOverStart, SwingHandOverEnd;

    // Mini-map state set by MiniMap()
    internal bool MiniMapEnabled;
    internal MiniMapLocation MiniMapLocation;
    internal float MiniMapSizeFraction;
    internal MiniMapNodeHoveringCallback? MiniMapNodeHoveringCallback;
    internal object? MiniMapNodeHoveringCallbackUserData;

    // Mini-map state set during EndNodeEditor()
    internal Rect MiniMapRectScreenSpace;
    internal Rect MiniMapContentScreenSpace;
    internal float MiniMapScaling;
}

/// <summary>
/// The editor's global state (imnodes' <c>ImNodesContext</c>): the current
/// editor context, the style and IO, the push stacks, and what is hovered and
/// happening this frame. Make one with <see cref="NodeEditor.CreateContext"/>.
/// </summary>
public sealed class ImPatchContext
{
    internal EditorContext DefaultEditorCtx = null!;
    internal EditorContext? EditorCtx;

    // Canvas draw list and helper state
    internal ImDrawListPtr CanvasDrawList;
    internal readonly Dictionary<int, int> NodeIdxToSubmissionIdx = [];
    internal readonly List<int> NodeIdxSubmissionOrder = [];
    internal readonly List<int> NodeIndicesOverlappingWithMouse = [];
    internal readonly List<int> OccludedPinIndices = [];

    // Canvas extents
    internal Vector2 CanvasOriginScreenSpace;
    internal Rect CanvasRectScreenSpace;

    /// <summary>ImGui laid nothing out in the canvas this frame: its child
    /// window skips its items (its window minimised to nothing, collapsed or
    /// clipped away), so every node and pin measures as an empty box at its
    /// node's corner. The links' ropes don't step on such a frame. Not in
    /// imnodes.</summary>
    internal bool CanvasSkipped;

    // Debug helpers
    internal Scope CurrentScope;

    // Configuration state
    internal readonly ImPatchIO Io = new();
    internal readonly ImPatchStyle Style = new();
    internal readonly List<ColElement> ColorModifierStack = [];
    internal readonly List<StyleVarElement> StyleModifierStack = [];

    internal AttributeFlags CurrentAttributeFlags;
    internal readonly List<AttributeFlags> AttributeFlagStack = [];

    // UI element state
    internal int CurrentNodeIdx;
    internal int CurrentPinIdx;
    internal int CurrentAttributeId;

    // -1 for none (imnodes' ImOptionalIndex)
    internal int HoveredNodeIdx = -1;
    internal int HoveredLinkIdx = -1;
    internal int HoveredPinIdx = -1;

    /// <summary>The hovered link's bend point under the mouse, or -1 (plan
    /// step W4; not in imnodes).</summary>
    internal int HoveredLinkPointIdx = -1;

    /// <summary>The hovered link is loose and the mouse is on the plug at its
    /// free end (plan step W5; not in imnodes).</summary>
    internal bool HoveredLooseEnd;

    /// <summary>Where a link left loose this frame ends, in grid space (plan
    /// step W5; not in imnodes): valid while <see cref="UIState"/> has
    /// <c>LinkLeftLoose</c>.</summary>
    internal Vector2 LooseEndPosition;

    internal int DeletedLinkIdx = -1;
    internal int SnapLinkIdx = -1;

    /// <summary>This frame's edits to links' bend points, in the order they
    /// were made (plan step W4; not in imnodes). Emptied at
    /// <c>BeginNodeEditor</c>; keeps its capacity.</summary>
    internal readonly List<LinkPointEdit> LinkPointEdits = [];

    /// <summary>A link's knots (its output pin, its bend points, its input
    /// pin) in screen or minimap space, filled for one link at a time to
    /// build its curve (plan step W4). Keeps its capacity, and starts with
    /// room for a link with a few bend points, so the first link drawn
    /// through it (the link being made, since plan step W9) allocates
    /// nothing.</summary>
    internal readonly List<Vector2> KnotScratch = new(16);

    /// <summary>A link's knots with its pins moved in to their nodes'
    /// corners, for <see cref="NodeEditor.ShakeLinks"/>: grows to the most
    /// knots a link has had, and keeps that room.</summary>
    internal Vector2[] ShakeScratch = new Vector2[16];

    /// <summary>The label the next link or loose link submitted takes, or
    /// null (<c>SetNextLinkLabel</c>, plan step W7; not in imnodes). Taken
    /// and cleared by that link, and cleared at <c>BeginNodeEditor</c>.</summary>
    internal string? NextLinkLabel;

    /// <summary>The label the next pin attribute begun takes, or null
    /// (<c>SetNextPinLabel</c>, plan step W7; not in imnodes). Taken and
    /// cleared by that pin, and cleared at <c>BeginNodeEditor</c>.</summary>
    internal string? NextPinLabel;

    /// <summary>The minimap's window had the mouse this frame (set as the
    /// minimap is drawn): a press there moves the view and keeps a held
    /// link. Not in imnodes.</summary>
    internal bool MiniMapWindowHovered;

    // Event helper state
    internal UIState UIState;

    internal int ActiveAttributeId;
    internal bool ActiveAttribute;

    // ImGui::IO cache
    internal Vector2 MousePos;

    internal bool LeftMouseClicked;

    /// <summary>The left press is the second of a double-click (ImGui's
    /// rule: within <c>MouseDoubleClickTime</c> and
    /// <c>MouseDoubleClickMaxDist</c> of the first). Not in imnodes.</summary>
    internal bool LeftMouseDoubleClicked;
    internal bool LeftMouseReleased;
    internal bool AltMouseClicked;
    internal bool LeftMouseDragging;
    internal bool AltMouseDragging;
    internal float AltMouseScrollDelta;
    internal bool MultipleSelectModifier;
}
