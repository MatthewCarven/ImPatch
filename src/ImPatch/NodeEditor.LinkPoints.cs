// Not from imnodes: bend points on links (plan step W4,
// docs/cimnodes-replacement-plan.md §7; a departure from imnodes, editor-design
// §8). The app passes a link's points with Link each frame, and the curve
// passes through them; with ImPatchIO.EditableLinkPoints on, the user adds,
// drags and removes them, and the library reports each edit for the app to
// make. The library keeps no points of its own between frames.
//
// The curve: the link's knots are its output pin, its points from the output
// end, and its input pin. Between two knots runs one cubic piece, its handles
// a quarter of the piece's straight length long, as imnodes' one piece is. At
// a pin the curve is level, as imnodes'; at a point it runs along the line
// halfway between the directions to the knots either side, so the pieces
// meet smoothly. A link with no points takes imnodes' own code everywhere, so
// it draws and hit-tests exactly as before.

using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

namespace ImPatch;

public static partial class NodeEditor
{
    /// <summary>Which way the curve runs at a pin: level, rightwards from
    /// the output and into the input, as imnodes'.</summary>
    private static readonly Vector2 Level = new(1f, 0f);

    /// <summary>
    /// This frame's edits to links' bend points (<see cref="ImPatchIO.EditableLinkPoints"/>),
    /// in the order they were made: at most one added or removed point, the
    /// moves of a dragged point, or the moves of the points carried by a node
    /// drag. The app makes them to its own copy, in order, and passes the
    /// result to <see cref="Link(int, int, int, ReadOnlySpan{Vector2})"/>
    /// from the next frame. Valid until the next <see cref="BeginNodeEditor"/>.
    /// Call after <see cref="EndNodeEditor"/>. Not in imnodes.
    /// </summary>
    public static ReadOnlySpan<LinkPointEdit> GetLinkPointEdits()
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.None, "call after EndNodeEditor");
        return CollectionsMarshal.AsSpan(g.LinkPointEdits);
    }

    /// <summary>Whether the mouse is over a link's bend point
    /// (<see cref="ImPatchIO.EditableLinkPoints"/> on), and which: the link,
    /// which is hovered too, and the point's index from its output end. Call
    /// after <see cref="EndNodeEditor"/>. Not in imnodes.</summary>
    public static bool IsLinkPointHovered(out int linkId, out int pointIndex)
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.None, "call after EndNodeEditor");
        bool hovered = g.HoveredLinkPointIdx != -1 && g.HoveredLinkIdx != -1;
        linkId = hovered ? Editor.Links.Pool[g.HoveredLinkIdx].Id : 0;
        pointIndex = hovered ? g.HoveredLinkPointIdx : 0;
        return hovered;
    }

    /// <summary>
    /// A point on a link's curve at rest: <paramref name="t"/> of the way (0
    /// to 1, by the curve's parameter) along piece <paramref name="piece"/> of
    /// the curve through <paramref name="knots"/> (a link's output pin, its
    /// bend points from the output end, and its input pin or free end), as
    /// the library draws a link that leaves its pin level, hangs by
    /// <paramref name="slack"/> (<see cref="ImPatchStyle.LinkSlack"/>) and
    /// isn't swinging. Piece 0 runs from the first knot to the second. The
    /// knots may be in screen or grid space, since the shape is the same in
    /// both. With two knots and no slack, it is imnodes' own curve. Needs no
    /// context. An app can use it to place things on a link, and tests to
    /// find one. Plan step W10; not in imnodes.
    /// </summary>
    public static Vector2 GetLinkCurvePoint(ReadOnlySpan<Vector2> knots, int piece, float t, float slack = 0f)
    {
        if (knots.Length < 2)
        {
            throw new ArgumentException("a link's curve needs at least two knots", nameof(knots));
        }
        ArgumentOutOfRangeException.ThrowIfNegative(piece);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(piece, knots.Length - 1);
        CubicBezier curve = GetLinkPiece(knots, piece, 1f, Level, slack);
        return EvalCurve(curve, t);
    }

    // ----- the curve

    /// <summary>
    /// A link's knots in screen space: its output pin, its bend points (grid
    /// space, from the output end), its input pin. A link that starts at an
    /// input is turned round, as imnodes' curve is. The span is the context's
    /// scratch list, good until the next call.
    /// </summary>
    private static Span<Vector2> LinkKnots(
        EditorContext editor, Vector2 startPos, Vector2 endPos, AttributeType startType, List<Vector2> gridPoints)
    {
        List<Vector2> knots = G.KnotScratch;
        knots.Clear();
        knots.Add(startType == AttributeType.Input ? endPos : startPos);
        for (int i = 0; i < gridPoints.Count; ++i)
        {
            knots.Add(GridSpaceToScreenSpace(editor, gridPoints[i]));
        }
        knots.Add(startType == AttributeType.Input ? startPos : endPos);
        return CollectionsMarshal.AsSpan(knots);
    }

    /// <summary>
    /// The piece of a link's curve from knot <paramref name="piece"/> to the
    /// next: level at a pin, along <see cref="KnotTangent"/> at a point, its
    /// handles a quarter of its straight length, and as many segments as
    /// imnodes gives a link of that length. With two knots it is imnodes'
    /// own curve.
    /// </summary>
    internal static CubicBezier GetLinkPiece(ReadOnlySpan<Vector2> knots, int piece, float lineSegmentsPerLength) =>
        GetLinkPiece(knots, piece, lineSegmentsPerLength, Level);

    /// <summary>
    /// As <see cref="GetLinkPiece(ReadOnlySpan{Vector2}, int, float)"/>, the
    /// curve leaving its first knot on <paramref name="startWay"/> rather than
    /// level: a branch leaves its dot on the way its trunk runs there (plan
    /// step W6). With its slack above zero the piece sags by its own
    /// horizontal span (<see cref="SagFor"/>, plan step W8): each piece hangs
    /// between its two knots as a cable between two pegs, and still leaves
    /// and reaches them on the same ways. With its rope swinging (W9), it
    /// swings, its knots staying put.
    /// </summary>
    internal static CubicBezier GetLinkPiece(
        ReadOnlySpan<Vector2> knots, int piece, float lineSegmentsPerLength, Vector2 startWay, LinkHang hang = default)
    {
        Vector2 p0 = knots[piece], p3 = knots[piece + 1];
        float length = MathF.Sqrt(LengthSqr(p3 - p0));
        Vector2 t0 = piece == 0 ? startWay : KnotTangent(knots[piece - 1], p0, p3);
        Vector2 t3 = piece + 2 == knots.Length ? Level : KnotTangent(p0, p3, knots[piece + 2]);
        float handle = 0.25f * length;
        CubicBezier cubicBezier;
        cubicBezier.P0 = p0;
        cubicBezier.P1 = p0 + t0 * handle;
        cubicBezier.P2 = p3 - t3 * handle;
        cubicBezier.P3 = p3;
        cubicBezier.NumSegments = Math.Max((int)(length * lineSegmentsPerLength), 1);
        cubicBezier.Sag = SagFor(MathF.Abs(p3.X - p0.X), hang.Slack);
        cubicBezier.Swing = null;
        cubicBezier.SwingAt = 0;
        cubicBezier.SwingScale = 0f;
        cubicBezier.SwingReach = 0f;
        SetSwing(ref cubicBezier, hang, piece, knots.Length - 1);
        return cubicBezier;
    }

    /// <summary>
    /// The way the curve runs through a bend point: halfway between the
    /// directions from the knot before and to the knot after, so it turns
    /// smoothly. Where those are opposite (the link doubles back), along the
    /// line from the knot before to the knot after; failing that, level.
    /// </summary>
    internal static Vector2 KnotTangent(Vector2 before, Vector2 knot, Vector2 after)
    {
        Vector2 sum = Unit(knot - before) + Unit(after - knot);
        float sumSqr = LengthSqr(sum);
        if (sumSqr > 1e-6f)
        {
            return sum / MathF.Sqrt(sumSqr);
        }
        Vector2 chord = Unit(after - before);
        return LengthSqr(chord) > 0f ? chord : Level;
    }

    private static Vector2 Unit(Vector2 v)
    {
        float lengthSqr = LengthSqr(v);
        return lengthSqr > 0f ? v / MathF.Sqrt(lengthSqr) : Vector2.Zero;
    }

    /// <summary>The distance from <paramref name="pos"/> to the curve through
    /// the knots, tested piece by piece as imnodes tests its one piece (the
    /// box round a piece's control points, grown by the hover distance,
    /// first); <see cref="float.MaxValue"/> where no piece's box holds
    /// it.</summary>
    private static float GetDistanceToLinkPath(ReadOnlySpan<Vector2> knots, Vector2 startWay, LinkHang hang, Vector2 pos)
    {
        float lineSegmentsPerLength = G.Style.LinkLineSegmentsPerLength;
        float smallest = float.MaxValue;
        for (int i = 0; i + 1 < knots.Length; ++i)
        {
            CubicBezier piece = GetLinkPiece(knots, i, lineSegmentsPerLength, startWay, hang);
            if (!GetContainingRectForCubicBezier(piece).Contains(pos))
            {
                continue;
            }
            float distance = GetDistanceToCubicBezier(pos, piece, piece.NumSegments);
            if (distance < smallest)
            {
                smallest = distance;
            }
        }
        return smallest;
    }

    /// <summary>Whether the box selector touches the curve through the
    /// knots: a knot inside it, or a segment of a piece whose control points'
    /// box (reaching down as far as the piece sags, and out as far as it
    /// swings) it overlaps.</summary>
    private static bool RectangleOverlapsLinkPath(Rect rectangle, ReadOnlySpan<Vector2> knots, Vector2 startWay, LinkHang hang)
    {
        for (int i = 0; i < knots.Length; ++i)
        {
            if (rectangle.Contains(knots[i]))
            {
                return true;
            }
        }

        float lineSegmentsPerLength = G.Style.LinkLineSegmentsPerLength;
        for (int i = 0; i + 1 < knots.Length; ++i)
        {
            CubicBezier piece = GetLinkPiece(knots, i, lineSegmentsPerLength, startWay, hang);
            Rect hull = new(piece.P0, piece.P0);
            hull.Add(piece.P1);
            hull.Add(piece.P2);
            hull.Add(piece.P3);
            hull.Max.Y += piece.Sag;
            hull.Expand(1f + piece.SwingReach);
            if (rectangle.Overlaps(hull) && RectangleOverlapsBezier(rectangle, piece))
            {
                return true;
            }
        }
        return false;
    }

    // ----- drawing

    /// <summary>The curve through the knots at its thickness, over its outline
    /// when it has one (as <see cref="DrawLinkCurve"/> draws one piece): each
    /// a single stroke along every piece, so the pieces join without a
    /// seam.</summary>
    private static void DrawLinkPath(
        ReadOnlySpan<Vector2> knots, Vector2 startWay, uint color, float thickness, uint outlineColor, float outlineThickness,
        float lineSegmentsPerLength, LinkHang hang)
    {
        if (outlineThickness > 0f)
        {
            StrokeLinkPath(knots, startWay, outlineColor, thickness + 2f * outlineThickness, lineSegmentsPerLength, hang);
        }
        StrokeLinkPath(knots, startWay, color, thickness, lineSegmentsPerLength, hang);
    }

    private static void StrokeLinkPath(
        ReadOnlySpan<Vector2> knots, Vector2 startWay, uint color, float thickness, float lineSegmentsPerLength, LinkHang hang)
    {
        ImDrawListPtr drawList = G.CanvasDrawList;
        drawList.PathLineTo(knots[0]);
        for (int i = 0; i + 1 < knots.Length; ++i)
        {
            CubicBezier piece = GetLinkPiece(knots, i, lineSegmentsPerLength, startWay, hang);
            PathCurveTo(drawList, piece);
        }
        drawList.PathStroke(color, ImDrawFlags.None, thickness);
    }

    /// <summary>A link's bend points, as filled circles in the link's colour
    /// for its state over its outline, <see cref="ImPatchStyle.LinkPointRadius"/>
    /// across, the one at <paramref name="bigPoint"/> (hovered or dragged)
    /// half as large again.</summary>
    private static void DrawLinkPoints(
        EditorContext editor, LinkData link, uint color, uint outlineColor, float outlineThickness, int bigPoint)
    {
        ImDrawListPtr drawList = G.CanvasDrawList;
        float radius = G.Style.LinkPointRadius;
        for (int k = 0; k < link.Points.Count; ++k)
        {
            Vector2 center = GridSpaceToScreenSpace(editor, link.Points[k]);
            float r = k == bigPoint ? 1.5f * radius : radius;
            if (outlineThickness > 0f)
            {
                drawList.AddCircleFilled(center, r + outlineThickness, outlineColor);
            }
            drawList.AddCircleFilled(center, r, color);
        }
    }

    /// <summary>
    /// A link with bend points, drawn through them, or a branch (plan step
    /// W6), drawn from its dot; with points editable, the points too, while
    /// the link is hovered or selected or one of its points is dragged.
    /// </summary>
    private static void DrawLinkWithPoints(
        EditorContext editor, int linkIdx, PinData startPin, PinData endPin, bool hovered, bool selected,
        uint color, uint outlineColor)
    {
        ImPatchContext g = G;
        LinkData link = editor.Links.Pool[linkIdx];
        Span<Vector2> knots = LinkKnots(editor, startPin.Pos, endPin.Pos, startPin.Type, link.Points);
        Vector2 startWay = HangFromJunction(editor, link, knots);
        DrawLinkPath(
            knots, startWay, color, link.LayoutStyle.Thickness, outlineColor, link.LayoutStyle.OutlineThickness,
            g.Style.LinkLineSegmentsPerLength, HangOf(link));
        DrawLinkPointsWhileShown(editor, linkIdx, hovered, selected, color, outlineColor);
    }

    /// <summary>With points editable, a link's bend points, while the link
    /// is hovered or selected or one of its points is dragged.</summary>
    private static void DrawLinkPointsWhileShown(
        EditorContext editor, int linkIdx, bool hovered, bool selected, uint color, uint outlineColor)
    {
        ImPatchContext g = G;
        LinkData link = editor.Links.Pool[linkIdx];
        if (!g.Io.EditableLinkPoints)
        {
            return;
        }

        bool dragged =
            editor.ClickInteraction.Type == ClickInteractionType.LinkPoint &&
            editor.ClickInteraction.LinkPoint.LinkIdx == linkIdx;
        if (!hovered && !selected && !dragged)
        {
            return;
        }

        int bigPoint = dragged ? editor.ClickInteraction.LinkPoint.PointIdx : hovered ? g.HoveredLinkPointIdx : -1;
        DrawLinkPoints(editor, link, color, outlineColor, link.LayoutStyle.OutlineThickness, bigPoint);
    }

    // ----- hovering

    /// <summary>
    /// With points editable, the nearest bend point of any link within
    /// <see cref="ImPatchStyle.LinkPointHoverRadius"/> of the mouse, and with
    /// loose ends on (plan step W5), the nearest loose link's plug within
    /// <see cref="ImPatchStyle.LooseEndHoverRadius"/> of its free end, the
    /// nearer of the two winning: its link's slot (or -1), and a point's
    /// index in <paramref name="pointIdx"/> (or -1; a plug sets
    /// <see cref="ImPatchContext.HoveredLooseEnd"/> instead). Called when no
    /// pin and no node is hovered, before the links' curves are tested: a
    /// point or a plug takes the mouse before any link's curve.
    /// </summary>
    private static int ResolveHoveredLinkPoint(EditorContext editor, out int pointIdx)
    {
        ImPatchContext g = G;
        pointIdx = -1;
        bool points = g.Io.EditableLinkPoints, plugs = g.Io.LooseLinkEnds;
        if (!points && !plugs)
        {
            return -1;
        }

        float radiusSqr = g.Style.LinkPointHoverRadius * g.Style.LinkPointHoverRadius;
        float plugRadiusSqr = g.Style.LooseEndHoverRadius * g.Style.LooseEndHoverRadius;
        float smallest = float.MaxValue;
        int hoveredLink = -1;
        bool looseEnd = false;
        ObjectPool<LinkData> links = editor.Links;
        for (int idx = 0; idx < links.Pool.Count; ++idx)
        {
            if (!links.InUse[idx])
            {
                continue;
            }
            LinkData link = links.Pool[idx];
            for (int k = 0; points && k < link.Points.Count; ++k)
            {
                float distanceSqr = LengthSqr(GridSpaceToScreenSpace(editor, link.Points[k]) - g.MousePos);
                if (distanceSqr < radiusSqr && distanceSqr < smallest)
                {
                    smallest = distanceSqr;
                    hoveredLink = idx;
                    pointIdx = k;
                    looseEnd = false;
                }
            }
            if (plugs && link.EndPinIdx == -1)
            {
                float distanceSqr = LengthSqr(GridSpaceToScreenSpace(editor, link.LooseEnd) - g.MousePos);
                if (distanceSqr < plugRadiusSqr && distanceSqr < smallest)
                {
                    smallest = distanceSqr;
                    hoveredLink = idx;
                    pointIdx = -1;
                    looseEnd = true;
                }
            }
        }
        g.HoveredLooseEnd = looseEnd;
        return hoveredLink;
    }

    // ----- editing

    private static void RecordLinkPointEdit(LinkPointEditKind kind, int linkId, int index, Vector2 position) =>
        G.LinkPointEdits.Add(new LinkPointEdit(kind, linkId, index, position));

    /// <summary>
    /// A left press on a link's bend point: it selects the link, as a press
    /// on the link does, and drags the point; the second press of a
    /// double-click removes the point instead, and does nothing else till
    /// the button is up.
    /// </summary>
    private static void BeginLinkPointInteraction(EditorContext editor, int linkIdx, int pointIdx)
    {
        LinkData link = editor.Links.Pool[linkIdx];
        Vector2 point = link.Points[pointIdx];
        BeginLinkSelection(editor, linkIdx);
        if (G.LeftMouseDoubleClicked)
        {
            RecordLinkPointEdit(LinkPointEditKind.Removed, link.Id, pointIdx, point);
            editor.ClickInteraction.Type = ClickInteractionType.WaitForRelease;
            return;
        }
        BeginLinkPointDrag(editor, linkIdx, pointIdx, point);
    }

    /// <summary>
    /// The second press of a double-click on a link, away from its points:
    /// adds a point where the curve passes nearest the mouse, between the
    /// knots of that piece, selects the link, and drags the new point while
    /// the button is held.
    /// </summary>
    private static void AddLinkPointAtMouse(EditorContext editor, int linkIdx)
    {
        LinkData link = editor.Links.Pool[linkIdx];
        Span<Vector2> knots = KnotsOf(editor, link, out Vector2 startWay);
        NearestPlaceOnLink(knots, startWay, HangOf(link), out int nearestPiece, out Vector2 nearest);

        Vector2 point = ScreenSpaceToGridSpace(editor, nearest);
        BeginLinkSelection(editor, linkIdx);
        RecordLinkPointEdit(LinkPointEditKind.Added, link.Id, nearestPiece, point);
        BeginLinkPointDrag(editor, linkIdx, nearestPiece, point);
    }

    /// <summary>Where the curve through the knots passes nearest the mouse,
    /// as drawn (sagging, plan step W8, and swinging, W9), and on which piece
    /// (the first, where two are as near).</summary>
    private static void NearestPlaceOnLink(
        ReadOnlySpan<Vector2> knots, Vector2 startWay, LinkHang hang, out int nearestPiece, out Vector2 nearest)
    {
        ImPatchContext g = G;
        nearestPiece = 0;
        nearest = knots[0];
        float smallest = float.MaxValue;
        for (int i = 0; i + 1 < knots.Length; ++i)
        {
            CubicBezier piece = GetLinkPiece(knots, i, g.Style.LinkLineSegmentsPerLength, startWay, hang);
            Vector2 onPiece = GetClosestPointOnCubicBezier(piece.NumSegments, g.MousePos, piece);
            float distanceSqr = LengthSqr(onPiece - g.MousePos);
            if (distanceSqr < smallest)
            {
                smallest = distanceSqr;
                nearestPiece = i;
                nearest = onPiece;
            }
        }
    }

    private static void BeginLinkPointDrag(EditorContext editor, int linkIdx, int pointIdx, Vector2 point)
    {
        editor.ClickInteraction.Type = ClickInteractionType.LinkPoint;
        ref LinkPointDragState drag = ref editor.ClickInteraction.LinkPoint;
        drag.LinkIdx = linkIdx;
        drag.PointIdx = pointIdx;
        drag.Position = point;
        drag.StartPosition = point;
        drag.StartMouse = ScreenSpaceToGridSpace(editor, G.MousePos);
    }

    /// <summary>
    /// A bend point being dragged: it moves as far as the mouse has since the
    /// press, reported each frame it moves, until the button is up. With grid
    /// snapping on it snaps to the grid, and, as a node does, only once the
    /// mouse has moved a little from the press, so a press alone never moves
    /// it. After the press's own frame the point must still be there (its
    /// link submitted, with that many points): if the app took it away, the
    /// drag ends and the press does nothing more.
    /// </summary>
    private static void UpdateLinkPointDrag(EditorContext editor)
    {
        ImPatchContext g = G;
        ref LinkPointDragState drag = ref editor.ClickInteraction.LinkPoint;
        if (!g.LeftMouseClicked &&
            (!editor.Links.InUse[drag.LinkIdx] || drag.PointIdx >= editor.Links.Pool[drag.LinkIdx].Points.Count))
        {
            editor.ClickInteraction.Type = ClickInteractionType.WaitForRelease;
            return;
        }

        bool shouldMove = (g.Style.Flags & ImPatchStyleFlags.GridSnapping) == 0 ||
            ImGui.GetIO().MouseDragMaxDistanceSqr[0] > 5.0;
        Vector2 position = shouldMove
            ? SnapOriginToGrid(drag.StartPosition + (ScreenSpaceToGridSpace(editor, g.MousePos) - drag.StartMouse))
            : drag.Position;
        if (position != drag.Position)
        {
            drag.Position = position;
            RecordLinkPointEdit(LinkPointEditKind.Moved, editor.Links.Pool[drag.LinkIdx].Id, drag.PointIdx, position);
        }

        if (g.LeftMouseReleased)
        {
            editor.ClickInteraction.Type = ClickInteractionType.None;
        }
    }

    /// <summary>
    /// After a node drag has moved the selected nodes this frame: with
    /// points editable, the bend points of every link whose two nodes both
    /// moved go with them, by as far as its start node went (a link with one
    /// node left behind keeps its points where they are); with loose ends on
    /// (plan step W5), every loose link hanging from a moved node goes with
    /// it, free end and points.
    /// </summary>
    private static void TranslateLinkPointsWithNodes(EditorContext editor)
    {
        ImPatchContext g = G;
        ObjectPool<LinkData> links = editor.Links;
        for (int linkIdx = 0; linkIdx < links.Pool.Count; ++linkIdx)
        {
            if (!links.InUse[linkIdx])
            {
                continue;
            }
            LinkData link = links.Pool[linkIdx];
            if (link.EndPinIdx == -1)
            {
                if (g.Io.LooseLinkEnds)
                {
                    CarryLooseLinkWithItsNode(editor, link);
                }
                continue;
            }
            if (link.Points.Count == 0 || !g.Io.EditableLinkPoints)
            {
                continue;
            }
            int startNode = editor.Pins.Pool[link.StartPinIdx].ParentNodeIdx;
            int endNode = editor.Pins.Pool[link.EndPinIdx].ParentNodeIdx;
            if (!MovedByTheDrag(editor, startNode) || !MovedByTheDrag(editor, endNode))
            {
                continue;
            }
            Vector2 by = editor.Nodes.Pool[startNode].TranslatedBy;
            if (by == Vector2.Zero)
            {
                continue;
            }
            for (int k = 0; k < link.Points.Count; ++k)
            {
                RecordLinkPointEdit(LinkPointEditKind.Moved, link.Id, k, link.Points[k] + by);
            }
        }
    }

    /// <summary>Whether a node drag moves the node: it is selected and
    /// draggable.</summary>
    private static bool MovedByTheDrag(EditorContext editor, int nodeIdx) =>
        editor.Nodes.Pool[nodeIdx].Draggable && editor.SelectedNodeIndices.Contains(nodeIdx);
}
