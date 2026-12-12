// Not from imnodes: loose links (plan step W5,
// docs/cimnodes-replacement-plan.md §7; a departure from imnodes, editor-design
// §8). A loose link hangs from one pin, its other end free on the canvas with
// a plug drawn there. The app submits it each frame with LooseLink, as it
// submits a link with Link, and keeps it: the library keeps none between
// frames.
//
// With ImPatchIO.LooseLinkEnds on, a link being made that is let go of on free
// canvas is reported as left loose (IsLinkLeftLoose) rather than dropped, so
// the app can submit it as a loose link from the next frame; a press on a
// loose link's plug picks it up again, reported as destroyed, as a detached
// link is, and makes a link from its pin as a press on the pin does; Escape or
// a right press lets go of a link being dragged; and a node drag carries its
// loose links' free ends. Off, a loose link is drawn, hovered and selected
// like any link, and imnodes' own rules stand.

using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

namespace ImPatch;

public static partial class NodeEditor
{
    /// <summary>
    /// Submits a loose link: one that hangs from one attribute's pin, its
    /// other end free at <paramref name="end"/>, where a plug is drawn (plan
    /// step W5; not in imnodes). As <see cref="Link(int, int, int)"/> it is
    /// drawn under the nodes in the link style as it stands now, and must be
    /// submitted every frame it should exist. Its id shares the links' ids.
    /// </summary>
    /// <param name="id">The link's id, unlike any other link's.</param>
    /// <param name="startAttributeId">The attribute whose pin it hangs
    /// from.</param>
    /// <param name="end">The free end, in grid space (the space of
    /// <see cref="SetNodeGridSpacePos"/>).</param>
    public static void LooseLink(int id, int startAttributeId, Vector2 end) =>
        LooseLink(id, startAttributeId, end, ReadOnlySpan<Vector2>.Empty);

    /// <summary>
    /// Submits a loose link that bends through <paramref name="points"/>, as
    /// <see cref="LooseLink(int, int, Vector2)"/> otherwise (plan step W5;
    /// not in imnodes).
    /// </summary>
    /// <param name="id">The link's id, unlike any other link's.</param>
    /// <param name="startAttributeId">The attribute whose pin it hangs
    /// from.</param>
    /// <param name="end">The free end, in grid space.</param>
    /// <param name="points">The bend points, in grid space, listed from the
    /// output end as a link's are: from the pin when it is an output's, from
    /// the free end when it is an input's. Copied, as
    /// <see cref="Link(int, int, int, ReadOnlySpan{Vector2})"/> copies
    /// them.</param>
    /// <remarks>
    /// <para>The curve runs from the pin to the free end as a link's runs
    /// between two pins, level at both ends, and a plug
    /// (<see cref="ImPatchStyle.LooseEndPlugSize"/>) is drawn centred on the
    /// free end, its tip pointing on the way the link runs, in the link's
    /// colour for its state, over its outline when it has one, the tip in
    /// the outline's colour. The free end and the points count towards the
    /// content the minimap shows, and the minimap draws the curve without a
    /// plug. A press on the curve selects it, the box selector takes it where
    /// it touches the curve or the plug, and its bend points are edited as a
    /// link's are (<see cref="ImPatchIO.EditableLinkPoints"/>).</para>
    /// <para>With <see cref="ImPatchIO.LooseLinkEnds"/> on, the mouse on the
    /// plug (within <see cref="ImPatchStyle.LooseEndHoverRadius"/> of the free
    /// end, after pins and nodes, the nearer of a plug and a bend point
    /// winning) hovers it (<see cref="IsLooseEndHovered"/>), and a press
    /// there, or anywhere on the link with
    /// <see cref="ImPatchIO.LinkDetachWithModifierClick"/> held, picks it up:
    /// <see cref="IsLinkDestroyed"/> reports it, for the app to stop
    /// submitting it, and a link is made from its pin through its points, as
    /// from a press on the pin. A node drag carries its free end and points
    /// when it moves the node it hangs from.</para>
    /// </remarks>
    public static void LooseLink(int id, int startAttributeId, Vector2 end, ReadOnlySpan<Vector2> points)
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.Editor, "LooseLink outside BeginNodeEditor (or inside a node)");

        EditorContext editor = Editor;
        LinkData link = ObjectPools.FindOrCreateObject(editor.Links, id);
        link.Id = id;
        link.StartPinIdx = ObjectPools.FindOrCreateIndex(editor.Pins, startAttributeId);
        link.EndPinIdx = -1;
        link.LooseEnd = end;
        TakeLinkStyleAndPoints(editor, link, points);
        editor.GridContentBounds.Add(end);
    }

    /// <summary>
    /// Whether a link being made was let go of on free canvas this frame and
    /// left loose there (<see cref="ImPatchIO.LooseLinkEnds"/>), the attribute
    /// it started at, and where its free end is, in grid space (snapped to
    /// the grid with <see cref="ImPatchStyleFlags.GridSnapping"/> on). The app
    /// submits it with <see cref="LooseLink(int, int, Vector2)"/> from the
    /// next frame, or forgets it. Call after <see cref="EndNodeEditor"/>. Not
    /// in imnodes.
    /// </summary>
    public static bool IsLinkLeftLoose(out int startedAtAttributeId, out Vector2 endGridSpacePos)
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.None, "call after EndNodeEditor");
        bool leftLoose = (g.UIState & UIState.LinkLeftLoose) != 0;
        EditorContext editor = Editor;
        startedAtAttributeId = leftLoose ? editor.Pins.Pool[editor.ClickInteraction.LinkCreation.StartPinIdx].Id : 0;
        endGridSpacePos = leftLoose ? g.LooseEndPosition : Vector2.Zero;
        return leftLoose;
    }

    /// <summary>Whether the mouse is on a loose link's plug
    /// (<see cref="ImPatchIO.LooseLinkEnds"/> on), and which link, which is
    /// hovered too. Call after <see cref="EndNodeEditor"/>. Not in
    /// imnodes.</summary>
    public static bool IsLooseEndHovered(out int linkId)
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.None, "call after EndNodeEditor");
        bool hovered = g.HoveredLooseEnd && g.HoveredLinkIdx != -1;
        linkId = hovered ? Editor.Links.Pool[g.HoveredLinkIdx].Id : 0;
        return hovered;
    }

    // ----- the curve and the plug

    /// <summary>Any link's knots in screen space (<see cref="LinkKnots"/>): a
    /// loose link's free end stands where its other pin would, and a
    /// branch's dot where its output pin would (plan step W6), with the way
    /// the curve leaves its first knot.</summary>
    private static Span<Vector2> KnotsOf(EditorContext editor, LinkData link, out Vector2 startWay)
    {
        PinData startPin = editor.Pins.Pool[link.StartPinIdx];
        Vector2 endPos = link.EndPinIdx == -1
            ? GridSpaceToScreenSpace(editor, link.LooseEnd)
            : editor.Pins.Pool[link.EndPinIdx].Pos;
        Span<Vector2> knots = LinkKnots(editor, startPin.Pos, endPos, startPin.Type, link.Points);
        startWay = HangFromJunction(editor, link, knots);
        return knots;
    }

    /// <summary>
    /// The plug at a loose link's free end, in screen space: a barrel
    /// <see cref="ImPatchStyle.LooseEndPlugSize"/> tall and half as long again,
    /// centred on the end, and a tip half the barrel's length and two fifths
    /// its height, beyond it on the way the link runs into its free end
    /// (rightwards from an output's pin, leftwards from an input's, as the
    /// curve is level there).
    /// </summary>
    private static void GetLooseEndPlug(Vector2 end, AttributeType startType, out Rect barrel, out Rect tip)
    {
        float size = G.Style.LooseEndPlugSize;
        float way = startType == AttributeType.Input ? -1f : 1f;
        barrel = new Rect(end.X - 0.75f * size, end.Y - 0.5f * size, end.X + 0.75f * size, end.Y + 0.5f * size);
        float tipFrom = end.X + way * 0.75f * size;
        float tipTo = end.X + way * 1.5f * size;
        tip = new Rect(MathF.Min(tipFrom, tipTo), end.Y - 0.2f * size, MathF.Max(tipFrom, tipTo), end.Y + 0.2f * size);
    }

    /// <summary>The plug, in the link's colour for its state over its
    /// outline (when it has one), the tip in the outline's colour.</summary>
    private static void DrawLooseEndPlug(Vector2 end, AttributeType startType, uint color, uint outlineColor, float outlineThickness)
    {
        ImDrawListPtr drawList = G.CanvasDrawList;
        GetLooseEndPlug(end, startType, out Rect barrel, out Rect tip);
        float rounding = 0.25f * G.Style.LooseEndPlugSize;
        if (outlineThickness > 0f)
        {
            Vector2 grow = new(outlineThickness, outlineThickness);
            drawList.AddRectFilled(barrel.Min - grow, barrel.Max + grow, outlineColor, rounding + outlineThickness);
        }
        drawList.AddRectFilled(tip.Min, tip.Max, outlineColor);
        drawList.AddRectFilled(barrel.Min, barrel.Max, color, rounding);
    }

    /// <summary>A loose link: its curve from its pin to its free end through
    /// its bend points, the plug at the end, and its points while they
    /// show.</summary>
    private static void DrawLooseLink(EditorContext editor, int linkIdx, bool hovered, bool selected, uint color, uint outlineColor)
    {
        ImPatchContext g = G;
        LinkData link = editor.Links.Pool[linkIdx];
        PinData startPin = editor.Pins.Pool[link.StartPinIdx];
        Span<Vector2> knots = KnotsOf(editor, link, out Vector2 startWay);
        DrawLinkPath(
            knots, startWay, color, link.LayoutStyle.Thickness, outlineColor, link.LayoutStyle.OutlineThickness,
            g.Style.LinkLineSegmentsPerLength, HangOf(link));
        DrawLooseEndPlug(GridSpaceToScreenSpace(editor, link.LooseEnd), startPin.Type, color, outlineColor, link.LayoutStyle.OutlineThickness);
        DrawLinkPointsWhileShown(editor, linkIdx, hovered, selected, color, outlineColor);
    }

    /// <summary>A loose link in the minimap: its curve, scaled, without the
    /// plug.</summary>
    private static void MiniMapDrawLooseLink(EditorContext editor, LinkData link, uint color)
    {
        Span<Vector2> knots = KnotsOf(editor, link, out Vector2 startWay);
        for (int i = 0; i < knots.Length; ++i)
        {
            knots[i] = ScreenSpaceToMiniMapSpace(editor, knots[i]);
        }
        StrokeLinkPath(
            knots,
            startWay,
            color,
            link.LayoutStyle.Thickness * editor.MiniMapScaling,
            G.Style.LinkLineSegmentsPerLength / editor.MiniMapScaling,
            HangOf(link, editor.MiniMapScaling));
    }

    /// <summary>Whether the box selector touches a loose link: its curve, or
    /// its plug.</summary>
    private static bool RectangleOverlapsLooseLink(EditorContext editor, LinkData link, Rect box)
    {
        PinData startPin = editor.Pins.Pool[link.StartPinIdx];
        GetLooseEndPlug(GridSpaceToScreenSpace(editor, link.LooseEnd), startPin.Type, out Rect barrel, out Rect tip);
        if (box.Overlaps(barrel) || box.Overlaps(tip))
        {
            return true;
        }
        Span<Vector2> knots = KnotsOf(editor, link, out Vector2 startWay);
        return RectangleOverlapsLinkPath(box, knots, startWay, HangOf(link));
    }

    // ----- picking up and leaving loose

    /// <summary>
    /// A press on a loose link's plug (or on the link, with the detach
    /// modifier held): the loose link is reported destroyed, as a detached
    /// link is, and a link is made from its pin through its bend points, as
    /// a press on the pin would begin one; a click (<see cref="ImPatchIO.HoldLinksOnClick"/>)
    /// holds it.
    /// </summary>
    private static void PickUpLooseEnd(EditorContext editor, int linkIdx)
    {
        LinkData link = editor.Links.Pool[linkIdx];
        ref ClickInteractionState state = ref editor.ClickInteraction;
        state.Type = ClickInteractionType.LinkCreation;
        state.LinkCreation.StartPinIdx = link.StartPinIdx;
        state.LinkCreation.EndPinIdx = -1;
        state.LinkCreation.Type = LinkCreationType.Standard; // as from a press on the pin
        G.DeletedLinkIdx = linkIdx;
        editor.LinkCreationPoints.Clear();
        editor.LinkCreationPoints.AddRange(CollectionsMarshal.AsSpan(link.Points));

        // Its swing goes on as it is dragged (plan step W9).
        TakeRopeIntoLinkBeingMade(editor, link);

        // A loose branch is picked up still hanging from its dot (plan step W6).
        CarryJunction(editor, link, link.StartPinIdx);
    }

    /// <summary>Whether the mouse is on free canvas, where a link let go of
    /// is left loose: in the canvas, on no pin and no node, and not on the
    /// minimap. (A link's curve, a bend point or a plug is free canvas.)
    /// Call with the canvas current, after this frame's hover.</summary>
    private static bool OverFreeCanvas()
    {
        ImPatchContext g = G;
        return MouseInCanvas() && !IsMiniMapHovered() && g.HoveredPinIdx == -1 && g.HoveredNodeIdx == -1;
    }

    /// <summary>Reports the link being made as left loose where the mouse is
    /// (snapped to the grid when snapping is on).</summary>
    private static void LeaveLinkLoose(EditorContext editor)
    {
        ImPatchContext g = G;
        g.UIState |= UIState.LinkLeftLoose;
        g.LooseEndPosition = SnapOriginToGrid(ScreenSpaceToGridSpace(editor, g.MousePos));
        AddTheBranchPoint(editor);
        HandOverLinkBeingMade(editor, editor.ClickInteraction.LinkCreation.StartPinIdx, -1);
    }

    /// <summary>Escape or a right press, which let go of a link being
    /// dragged (<see cref="ImPatchIO.LooseLinkEnds"/>) as of a held one.</summary>
    private static bool LetsGoOfALink() =>
        ImGui.IsMouseClicked(ImGuiMouseButton.Right) || ImGui.IsKeyPressed(ImGuiKey.Escape, false);

    // ----- carrying

    /// <summary>
    /// After a node drag has moved the selected nodes this frame: a loose
    /// link hanging from a moved node goes with it, its free end and bend
    /// points by as far as the node went, reported as edits.
    /// </summary>
    private static void CarryLooseLinkWithItsNode(EditorContext editor, LinkData link)
    {
        int startNode = editor.Pins.Pool[link.StartPinIdx].ParentNodeIdx;
        if (!MovedByTheDrag(editor, startNode))
        {
            return;
        }
        Vector2 by = editor.Nodes.Pool[startNode].TranslatedBy;
        if (by == Vector2.Zero)
        {
            return;
        }
        for (int k = 0; k < link.Points.Count; ++k)
        {
            RecordLinkPointEdit(LinkPointEditKind.Moved, link.Id, k, link.Points[k] + by);
        }
        RecordLinkPointEdit(LinkPointEditKind.EndMoved, link.Id, -1, link.LooseEnd + by);
    }
}
