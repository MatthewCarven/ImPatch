// Not from imnodes: junctions, for branching links (plan step W6,
// docs/cimnodes-replacement-plan.md §7; a departure from imnodes, editor-design
// §8). A branch is a link like any other, from an output to an input. The app
// submits it with a junction: another link from the same output (its trunk)
// and the trunk's bend point it hangs from. Its curve leaves from that point
// rather than from its output pin, on the way the trunk runs through the
// point, and a dot is drawn there, so it reads as forking off the trunk. The
// library keeps no junctions between frames: what a branch hangs from is only
// how it is drawn and hit-tested, and the app's to keep.
//
// With NodesIO.LinkBranchModifier held (and EditableLinkPoints on), a press on
// a link starts a new link from its output, branching from the bend point
// under the mouse, or from a point added where the curve passes nearest. The
// app asks IsLinkBranching when the link is made or left loose, and submits it
// as a branch from the next frame. A branch detached or picked up by its far
// end keeps its junction while it is dragged; and while a trunk is being
// re-plugged, the app may hang its branches from the link being made
// (LinkJunction.OnLinkBeingMade). A link without a junction takes the code it
// took before, so it draws and hit-tests exactly as before.

using System.Numerics;
using Hexa.NET.ImGui;

namespace CSharpSynthRack.Nodes;

/// <summary>
/// Where a branch hangs from (plan step W6; not in imnodes): a bend point of
/// another link, its trunk, which runs from the branch's own output. Pass it
/// to <see cref="NodeEditor.Link(int, int, int, System.ReadOnlySpan{Vector2}, LinkJunction)"/>
/// or <see cref="NodeEditor.LooseLink(int, int, Vector2, System.ReadOnlySpan{Vector2}, LinkJunction)"/>.
/// </summary>
/// <param name="TrunkLinkId">The trunk's id, as passed to <c>Link</c>.
/// Ignored with <paramref name="OnLinkBeingMade"/>.</param>
/// <param name="PointIndex">The trunk's bend point, counted from its output
/// end.</param>
/// <param name="OnLinkBeingMade">The trunk is the link being made, not a
/// submitted one: a trunk the app has taken off its input (detached) and
/// that the user is plugging in again, whose branches hang from it while it
/// is dragged. See <see cref="NodeEditor.IsLinkBranching"/>.</param>
public readonly record struct LinkJunction(int TrunkLinkId, int PointIndex, bool OnLinkBeingMade = false)
{
    /// <summary>A junction on the link being made's bend point
    /// <paramref name="pointIndex"/>.</summary>
    public static LinkJunction BeingMade(int pointIndex) => new(0, pointIndex, true);
}

public static partial class NodeEditor
{
    /// <summary>A branch's <see cref="LinkData.TrunkIdx"/> while it hangs
    /// from the link being made.</summary>
    internal const int TrunkBeingMade = -2;

    /// <summary>How many trunks may stand above a branch, each hanging from
    /// the next, before the chain is taken for a loop: a branch whose
    /// trunks never reach a link that leaves its pin hangs from
    /// nothing.</summary>
    internal const int MaxJunctionDepth = 16;

    /// <summary>
    /// Submits a branch: a link from one attribute's pin to another's, as
    /// <see cref="Link(int, int, int, ReadOnlySpan{Vector2})"/>, that hangs
    /// from <paramref name="junction"/> rather than leaving its output pin
    /// (plan step W6; not in imnodes).
    /// </summary>
    /// <param name="id">The link's id.</param>
    /// <param name="startAttributeId">One pin's attribute.</param>
    /// <param name="endAttributeId">The other pin's attribute.</param>
    /// <param name="points">The bend points, in grid space, from the output
    /// end (here the junction) to the input end.</param>
    /// <param name="junction">The trunk and its bend point.</param>
    /// <remarks>
    /// <para>The junction holds when the trunk is submitted this frame, joins
    /// two pins (a loose link is no trunk), runs from this link's output,
    /// and has the point; and when the trunk's own trunks, if it is a
    /// branch, reach a link that leaves its pin within
    /// <see cref="MaxJunctionDepth"/>. Otherwise the link is drawn from its
    /// pin, as if it had none.</para>
    /// <para>Where it holds, the curve leaves the trunk's point on the way
    /// the trunk runs through it, as a link's leaves its pin level, and a dot
    /// (<see cref="NodesStyle.JunctionDotRadius"/>) is drawn there over both
    /// links, in the trunk's colour for its state over its outline, half as
    /// large again while the trunk's point is hovered or dragged. The branch
    /// is hovered and box-selected along that curve, and is not hovered by
    /// its output pin, which it no longer reaches; the minimap draws the
    /// curve without the dot. The dot is the trunk's bend point: dragging it
    /// moves the fork, and the junction is the app's to follow when the
    /// point moves up or down the trunk's list or goes.</para>
    /// </remarks>
    public static void Link(int id, int startAttributeId, int endAttributeId, ReadOnlySpan<Vector2> points, LinkJunction junction)
    {
        Link(id, startAttributeId, endAttributeId, points);
        HangFrom(id, junction);
    }

    /// <summary>
    /// Submits a loose link that hangs from <paramref name="junction"/>
    /// rather than leaving its pin, which must be an output's: a branch left
    /// loose (plan step W6; not in imnodes). As
    /// <see cref="LooseLink(int, int, Vector2, ReadOnlySpan{Vector2})"/>
    /// otherwise, and the junction as
    /// <see cref="Link(int, int, int, ReadOnlySpan{Vector2}, LinkJunction)"/>'s.
    /// </summary>
    public static void LooseLink(int id, int startAttributeId, Vector2 end, ReadOnlySpan<Vector2> points, LinkJunction junction)
    {
        LooseLink(id, startAttributeId, end, points);
        HangFrom(id, junction);
    }

    private static void HangFrom(int id, LinkJunction junction)
    {
        EditorContext editor = Editor;
        LinkData link = editor.Links.Pool[editor.Links.IdToIndex(id)];
        link.HasJunction = true;
        link.Junction = junction;
    }

    /// <summary>
    /// Whether the link being made branches from a dot on another link (plan
    /// step W6; not in imnodes): begun with <see cref="NodesIO.LinkBranchModifier"/>,
    /// or a branch detached or picked up by its far end. Says which link it
    /// hangs from (its id this frame) and which of that link's bend points,
    /// counted from its output end: a point the press added is reported as
    /// an <see cref="LinkPointEditKind.Added"/> edit in the frame the branch
    /// is made or left loose, and this is its index once added. Valid while
    /// the link is being made or held, and in the frame it is made, left
    /// loose or dropped; false when that link is no longer submitted, or no
    /// longer runs from the same output. Call after
    /// <see cref="EndNodeEditor"/>.
    /// </summary>
    public static bool IsLinkBranching(out int trunkLinkId, out int pointIndex)
    {
        NodesContext g = G;
        Check.Assert(g.CurrentScope == Scope.None, "call after EndNodeEditor");
        EditorContext editor = Editor;
        bool underWay =
            IsMakingLink(editor) ||
            (g.UIState & (UIState.LinkCreated | UIState.LinkLeftLoose | UIState.LinkDropped)) != 0;
        int trunkIdx = underWay ? TrunkOfLinkBeingMade(editor) : -1;
        trunkLinkId = trunkIdx != -1 ? editor.Links.Pool[trunkIdx].Id : 0;
        pointIndex = trunkIdx != -1 ? editor.ClickInteraction.LinkCreation.JunctionPoint : 0;
        return trunkIdx != -1;
    }

    /// <summary>A link is being made: dragged, or held (a pan begun while it
    /// is held included).</summary>
    private static bool IsMakingLink(EditorContext editor) =>
        editor.ClickInteraction.Type == ClickInteractionType.LinkCreation || editor.ClickInteraction.LinkCreation.Held;

    // ----- which links hang from which

    /// <summary>The link's output pin, or -1 (a loose link hanging from an
    /// input).</summary>
    private static int OutputPinOf(EditorContext editor, LinkData link)
    {
        if (editor.Pins.Pool[link.StartPinIdx].Type == AttributeType.Output)
        {
            return link.StartPinIdx;
        }
        return link.EndPinIdx != -1 && editor.Pins.Pool[link.EndPinIdx].Type == AttributeType.Output
            ? link.EndPinIdx
            : -1;
    }

    /// <summary>
    /// Once every link of the frame is submitted: each branch's trunk, if its
    /// junction holds (<see cref="TrunkOf"/>) and the chain of trunks above
    /// it reaches a link that leaves its pin, or the link being made, within
    /// <see cref="MaxJunctionDepth"/>. Looked at the same way whatever order
    /// the links lie in.
    /// </summary>
    private static void ResolveJunctions(EditorContext editor)
    {
        ObjectPool<LinkData> links = editor.Links;
        for (int idx = 0; idx < links.Pool.Count; ++idx)
        {
            LinkData link = links.Pool[idx];
            link.TrunkIdx = -1;
            link.TrunkCandidate = links.InUse[idx] && link.HasJunction ? TrunkOf(editor, idx) : -1;
        }

        for (int idx = 0; idx < links.Pool.Count; ++idx)
        {
            LinkData link = links.Pool[idx];
            if (!links.InUse[idx] || link.TrunkCandidate == -1)
            {
                continue;
            }
            int above = link.TrunkCandidate;
            for (int depth = 0; above >= 0 && depth < MaxJunctionDepth; ++depth)
            {
                above = links.Pool[above].TrunkCandidate;
            }
            if (above < 0)
            {
                link.TrunkIdx = link.TrunkCandidate;
            }
        }
    }

    /// <summary>The trunk a branch's junction names, if it holds on its own:
    /// submitted, between two pins, from the branch's output, with the
    /// point; or the link being made, from the branch's output, with the
    /// point. Otherwise -1.</summary>
    private static int TrunkOf(EditorContext editor, int branchIdx)
    {
        ObjectPool<LinkData> links = editor.Links;
        LinkData branch = links.Pool[branchIdx];
        LinkJunction junction = branch.Junction;
        int output = OutputPinOf(editor, branch);
        if (output == -1 || junction.PointIndex < 0)
        {
            return -1;
        }

        if (junction.OnLinkBeingMade)
        {
            return IsMakingLink(editor) &&
                editor.ClickInteraction.LinkCreation.StartPinIdx == output &&
                junction.PointIndex < editor.LinkCreationPoints.Count
                ? TrunkBeingMade
                : -1;
        }

        int trunkIdx = links.IdToIndex(junction.TrunkLinkId);
        if (trunkIdx < 0 || trunkIdx == branchIdx || !links.InUse[trunkIdx])
        {
            return -1;
        }
        LinkData trunk = links.Pool[trunkIdx];
        if (trunk.EndPinIdx == -1 || junction.PointIndex >= trunk.Points.Count)
        {
            return -1;
        }
        return OutputPinOf(editor, trunk) == output ? trunkIdx : -1;
    }

    /// <summary>
    /// The link a link being made branches from (<see cref="LinkCreationState.FromJunction"/>),
    /// found by its two pins: still submitted, from the same output, with
    /// the point (or room for it, while the press is to add it). Otherwise
    /// -1.
    /// </summary>
    private static int TrunkOfLinkBeingMade(EditorContext editor)
    {
        ref LinkCreationState creation = ref editor.ClickInteraction.LinkCreation;
        if (!creation.FromJunction)
        {
            return -1;
        }
        int startPin = editor.Pins.IdToIndex(creation.JunctionTrunkStartAttr);
        int endPin = editor.Pins.IdToIndex(creation.JunctionTrunkEndAttr);
        if (startPin == -1 || endPin == -1)
        {
            return -1;
        }
        int trunkIdx = FindDuplicateLink(editor, startPin, endPin);
        if (trunkIdx == -1)
        {
            return -1;
        }
        LinkData trunk = editor.Links.Pool[trunkIdx];
        int room = trunk.Points.Count + (creation.JunctionNewPoint ? 1 : 0);
        return creation.JunctionPoint < room && OutputPinOf(editor, trunk) == creation.StartPinIdx ? trunkIdx : -1;
    }

    // ----- the dot

    /// <summary>
    /// The dot a branch hangs from, in screen space, and the way its trunk
    /// runs through it (<see cref="KnotTangent"/> of the trunk's knots either
    /// side), which the branch leaves on. Call for a branch whose
    /// <see cref="LinkData.TrunkIdx"/> is set.
    /// </summary>
    private static Vector2 JunctionDot(EditorContext editor, LinkData branch, out Vector2 way)
    {
        int k = branch.Junction.PointIndex;
        List<Vector2> points;
        Vector2 outputEnd, inputEnd;
        if (branch.TrunkIdx == TrunkBeingMade)
        {
            points = editor.LinkCreationPoints;
            outputEnd = k == 0 ? StartOfLinkBeingMade(editor) : default;
            inputEnd = editor.LinkCreationEnd;
        }
        else
        {
            LinkData trunk = editor.Links.Pool[branch.TrunkIdx];
            int output = OutputPinOf(editor, trunk);
            points = trunk.Points;
            outputEnd = k == 0 ? OutputEndOf(editor, trunk, output) : default;
            inputEnd = editor.Pins.Pool[trunk.StartPinIdx == output ? trunk.EndPinIdx : trunk.StartPinIdx].Pos;
        }

        Vector2 dot = GridSpaceToScreenSpace(editor, points[k]);
        Vector2 before = k == 0 ? outputEnd : GridSpaceToScreenSpace(editor, points[k - 1]);
        Vector2 after = k + 1 == points.Count ? inputEnd : GridSpaceToScreenSpace(editor, points[k + 1]);
        way = KnotTangent(before, dot, after);
        return dot;
    }

    /// <summary>Where a trunk's curve leaves from: its own dot, if it is a
    /// branch too, or its output pin.</summary>
    private static Vector2 OutputEndOf(EditorContext editor, LinkData link, int outputPin)
    {
        if (link.TrunkIdx == -1)
        {
            return editor.Pins.Pool[outputPin].Pos;
        }
        List<Vector2> trunkPoints = link.TrunkIdx == TrunkBeingMade
            ? editor.LinkCreationPoints
            : editor.Links.Pool[link.TrunkIdx].Points;
        return GridSpaceToScreenSpace(editor, trunkPoints[link.Junction.PointIndex]);
    }

    /// <summary>Where the link being made leaves from: its dot, if it
    /// branches from a link still there, or its pin.</summary>
    private static Vector2 StartOfLinkBeingMade(EditorContext editor)
    {
        ref LinkCreationState creation = ref editor.ClickInteraction.LinkCreation;
        return TrunkOfLinkBeingMade(editor) != -1
            ? GridSpaceToScreenSpace(editor, creation.JunctionGridPos)
            : editor.Pins.Pool[creation.StartPinIdx].Pos;
    }

    /// <summary>For a branch, puts its dot in place of its output end in its
    /// knots (the first, as knots run from the output end) and gives the way
    /// it leaves the dot; for any other link, <see cref="Level"/>.</summary>
    private static Vector2 HangFromJunction(EditorContext editor, LinkData link, Span<Vector2> knots)
    {
        if (link.TrunkIdx == -1)
        {
            return Level;
        }
        knots[0] = JunctionDot(editor, link, out Vector2 way);
        return way;
    }

    /// <summary>Whether a link is drawn and hit-tested piece by piece
    /// through its knots: it has bend points, or hangs from a
    /// junction.</summary>
    private static bool TakesAPath(LinkData link) => link.Points.Count != 0 || link.TrunkIdx != -1;

    /// <summary>A link's colour and outline colour for its state, as
    /// <see cref="DrawLink"/> picks them.</summary>
    private static void LinkStateColors(EditorContext editor, int linkIdx, out uint color, out uint outlineColor)
    {
        LinkData link = editor.Links.Pool[linkIdx];
        if (editor.SelectedLinkIndices.Contains(linkIdx))
        {
            color = link.ColorStyle.Selected;
            outlineColor = link.ColorStyle.OutlineSelected;
        }
        else if (G.HoveredLinkIdx == linkIdx && editor.ClickInteraction.Type != ClickInteractionType.BoxSelection)
        {
            color = link.ColorStyle.Hovered;
            outlineColor = link.ColorStyle.OutlineHovered;
        }
        else
        {
            color = link.ColorStyle.Base;
            outlineColor = link.ColorStyle.Outline;
        }
    }

    private static void DrawJunctionDot(Vector2 center, uint color, uint outlineColor, float outlineThickness, bool big)
    {
        ImDrawListPtr drawList = G.CanvasDrawList;
        float radius = G.Style.JunctionDotRadius * (big ? 1.5f : 1f);
        if (outlineThickness > 0f)
        {
            drawList.AddCircleFilled(center, radius + outlineThickness, outlineColor);
        }
        drawList.AddCircleFilled(center, radius, color);
    }

    /// <summary>
    /// After the links: a dot wherever a branch hangs, over the trunk and its
    /// branches, once for each point however many branches hang there, in
    /// the trunk's colour for its state (the link being made's, from the
    /// style, for a trunk being re-plugged), big while the trunk's point is
    /// hovered or dragged.
    /// </summary>
    private static void DrawJunctionDots(EditorContext editor)
    {
        NodesContext g = G;
        ObjectPool<LinkData> links = editor.Links;
        for (int idx = 0; idx < links.Pool.Count; ++idx)
        {
            if (!links.InUse[idx])
            {
                continue;
            }
            LinkData branch = links.Pool[idx];
            if (branch.TrunkIdx == -1 || g.DeletedLinkIdx == idx || DotDrawnBefore(editor, idx))
            {
                continue;
            }

            Vector2 dot = JunctionDot(editor, branch, out _);
            int trunkIdx = branch.TrunkIdx;
            if (trunkIdx == TrunkBeingMade)
            {
                DrawJunctionDot(
                    dot,
                    g.Style.Colors[(int)NodesCol.Link],
                    g.Style.Colors[(int)NodesCol.LinkOutline],
                    g.Style.LinkOutlineThickness,
                    big: false);
                continue;
            }

            int k = branch.Junction.PointIndex;
            bool big =
                (g.HoveredLinkIdx == trunkIdx && g.HoveredLinkPointIdx == k) ||
                (editor.ClickInteraction.Type == ClickInteractionType.LinkPoint &&
                 editor.ClickInteraction.LinkPoint.LinkIdx == trunkIdx &&
                 editor.ClickInteraction.LinkPoint.PointIdx == k);
            LinkStateColors(editor, trunkIdx, out uint color, out uint outlineColor);
            DrawJunctionDot(dot, color, outlineColor, links.Pool[trunkIdx].LayoutStyle.OutlineThickness, big);
        }
    }

    /// <summary>An earlier link hangs from the same point, so its dot is
    /// drawn.</summary>
    private static bool DotDrawnBefore(EditorContext editor, int branchIdx)
    {
        ObjectPool<LinkData> links = editor.Links;
        LinkData branch = links.Pool[branchIdx];
        for (int idx = 0; idx < branchIdx; ++idx)
        {
            LinkData other = links.Pool[idx];
            if (links.InUse[idx] && idx != G.DeletedLinkIdx &&
                other.TrunkIdx == branch.TrunkIdx && other.Junction.PointIndex == branch.Junction.PointIndex)
            {
                return true;
            }
        }
        return false;
    }

    // ----- making a branch

    /// <summary>
    /// A press on a link between two pins with <see cref="NodesIO.LinkBranchModifier"/>
    /// held: a link is begun from its output, as from a press on the
    /// output's pin, hanging from the bend point under the mouse
    /// (<paramref name="pointIdx"/>), or, away from its points, from a new
    /// point where the curve passes nearest the mouse, added once the branch
    /// is made or left loose. The trunk is neither selected nor changed by
    /// the press.
    /// </summary>
    private static void BeginLinkBranch(EditorContext editor, int trunkIdx, int pointIdx)
    {
        LinkData trunk = editor.Links.Pool[trunkIdx];
        Span<Vector2> knots = KnotsOf(editor, trunk, out Vector2 startWay);
        int point;
        bool newPoint = pointIdx == -1;
        Vector2 dot, way, gridPos;
        if (!newPoint)
        {
            point = pointIdx;
            dot = knots[point + 1];
            way = KnotTangent(knots[point], dot, knots[point + 2]);
            gridPos = trunk.Points[point];
        }
        else
        {
            NearestPlaceOnLink(knots, startWay, trunk.LayoutStyle.Slack, out point, out dot);
            way = KnotTangent(knots[point], dot, knots[point + 1]);
            gridPos = ScreenSpaceToGridSpace(editor, dot);
        }

        BeginLinkCreation(editor, OutputPinOf(editor, trunk));
        ref LinkCreationState creation = ref editor.ClickInteraction.LinkCreation;
        creation.FromJunction = true;
        creation.JunctionTrunkStartAttr = editor.Pins.Pool[trunk.StartPinIdx].Id;
        creation.JunctionTrunkEndAttr = editor.Pins.Pool[trunk.EndPinIdx].Id;
        creation.JunctionPoint = point;
        creation.JunctionNewPoint = newPoint;
        creation.JunctionPointAdded = false;
        creation.JunctionGridPos = gridPos;
        creation.JunctionWay = way;
    }

    /// <summary>
    /// A branch detached, or picked up, with its output end the one that
    /// stays (<paramref name="fixedPinIdx"/>): the link being made keeps its
    /// junction, so it is still drawn from its dot, and is made a branch
    /// again (<see cref="IsLinkBranching"/>). Any other link being detached
    /// or picked up branches from nothing.
    /// </summary>
    private static void CarryJunction(EditorContext editor, LinkData link, int fixedPinIdx)
    {
        ref LinkCreationState creation = ref editor.ClickInteraction.LinkCreation;
        creation.FromJunction = false;
        if (link.TrunkIdx < 0 || fixedPinIdx != OutputPinOf(editor, link))
        {
            return;
        }

        LinkData trunk = editor.Links.Pool[link.TrunkIdx];
        JunctionDot(editor, link, out Vector2 way);
        creation.FromJunction = true;
        creation.JunctionTrunkStartAttr = editor.Pins.Pool[trunk.StartPinIdx].Id;
        creation.JunctionTrunkEndAttr = editor.Pins.Pool[trunk.EndPinIdx].Id;
        creation.JunctionPoint = link.Junction.PointIndex;
        creation.JunctionNewPoint = false;
        creation.JunctionPointAdded = false;
        creation.JunctionGridPos = trunk.Points[link.Junction.PointIndex];
        creation.JunctionWay = way;
    }

    /// <summary>
    /// As the link being made is made or left loose: the point a branch's
    /// press is to add goes onto its trunk now, reported as an
    /// <see cref="LinkPointEditKind.Added"/> edit, once.
    /// </summary>
    private static void AddTheBranchPoint(EditorContext editor)
    {
        ref LinkCreationState creation = ref editor.ClickInteraction.LinkCreation;
        if (!creation.JunctionNewPoint || creation.JunctionPointAdded)
        {
            return;
        }
        int trunkIdx = TrunkOfLinkBeingMade(editor);
        if (trunkIdx == -1)
        {
            return;
        }
        creation.JunctionPointAdded = true;
        RecordLinkPointEdit(LinkPointEditKind.Added, editor.Links.Pool[trunkIdx].Id, creation.JunctionPoint, creation.JunctionGridPos);
    }

    /// <summary>
    /// The link being made, when it branches from a link still there: its
    /// knots with the dot in place of its start, and the way it leaves the
    /// dot; the dot is drawn too, in the trunk's colours. Returns false for
    /// any other link being made.
    /// </summary>
    private static bool BranchBeingMade(EditorContext editor, PinData startPin, Span<Vector2> knots, out Vector2 startWay)
    {
        startWay = Level;
        if (startPin.Type != AttributeType.Output)
        {
            return false;
        }
        int trunkIdx = TrunkOfLinkBeingMade(editor);
        if (trunkIdx == -1)
        {
            return false;
        }
        ref LinkCreationState creation = ref editor.ClickInteraction.LinkCreation;
        knots[0] = GridSpaceToScreenSpace(editor, creation.JunctionGridPos);
        startWay = creation.JunctionWay;
        return true;
    }

    /// <summary>The dot of the link being made, drawn over it, in its
    /// trunk's colours for its state.</summary>
    private static void DrawDotOfLinkBeingMade(EditorContext editor, Vector2 dot)
    {
        int trunkIdx = TrunkOfLinkBeingMade(editor);
        LinkStateColors(editor, trunkIdx, out uint color, out uint outlineColor);
        DrawJunctionDot(dot, color, outlineColor, editor.Links.Pool[trunkIdx].LayoutStyle.OutlineThickness, big: false);
    }
}
