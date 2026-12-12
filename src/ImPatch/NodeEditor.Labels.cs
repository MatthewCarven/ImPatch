// Not from imnodes: labels on links and beside pins (plan step W7,
// docs/cimnodes-replacement-plan.md §7, the counts on the wire; a departure
// from imnodes, editor-design §8). The app gives the next link or pin it
// submits a short text, each frame it wants it shown, and the library draws
// it on a small tag; the library keeps no label between frames, and an app
// that sets none draws exactly as before.
//
// A link's tag sits on the middle, by length, of the longest piece of its
// drawn curve (the curve between two of its knots: its pins or free end, its
// bend points, a branch's dot), centred on the curve there and level
// whatever way the curve runs. So it never sits on a bend point or a dot,
// and on a cable bent round a sharp corner it sits half way along a piece,
// not on the corner. It is in the link's colour for its state, over the
// link's outline, with its text in ImPatchCol.LinkLabelText, and keeps its
// size in screen pixels at any zoom (ImPatchStyle.LabelFontSize). A pin's tag
// sits beside the pin, on the side away from its node, in the pin's colour
// for its state, over an outline (ImPatchCol.PinLabelOutline) that keeps it
// apart from the links leaving the pin. Labels take no mouse: a press on one reaches what is under
// it.

using System.Numerics;
using Hexa.NET.ImGui;

namespace ImPatch;

public static partial class NodeEditor
{
    /// <summary>
    /// Gives the next link submitted (<see cref="Link(int, int, int)"/> or
    /// <see cref="LooseLink(int, int, Vector2)"/>, any overload) a label for
    /// this frame: <paramref name="text"/> drawn on a tag on the middle of
    /// its curve's longest piece. Null or empty gives none. Call between
    /// <see cref="BeginNodeEditor"/> and the link; a label no link takes is
    /// dropped at the next <see cref="BeginNodeEditor"/>. The text is kept by
    /// reference for the frame and drawn without allocating, so an app that
    /// keeps its strings draws allocation-free. Not in imnodes.
    /// </summary>
    public static void SetNextLinkLabel(string? text)
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.Editor, "SetNextLinkLabel outside BeginNodeEditor (or inside a node)");
        g.NextLinkLabel = string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>
    /// Gives the next pin attribute begun in this node
    /// (<see cref="BeginInputAttribute"/> or <see cref="BeginOutputAttribute"/>)
    /// a label for this frame: <paramref name="text"/> drawn on a tag beside
    /// its pin, on the side away from the node. Null or empty gives none.
    /// Call inside a node, before the attribute. Not in imnodes.
    /// </summary>
    public static void SetNextPinLabel(string? text)
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.Node, "SetNextPinLabel outside a node (or inside an attribute)");
        g.NextPinLabel = string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>Where a link's label tag was drawn this frame, in screen
    /// space; false when the link was not submitted this frame or had no
    /// label. Call after <see cref="EndNodeEditor"/>. Not in
    /// imnodes.</summary>
    public static bool TryGetLinkLabelRect(int linkId, out Vector2 min, out Vector2 max)
    {
        Check.Assert(G.CurrentScope == Scope.None, "call after EndNodeEditor");
        ObjectPool<LinkData> links = Editor.Links;
        int idx = links.IdToIndex(linkId);
        bool drawn = idx >= 0 && links.Pool[idx].LabelDrawn;
        min = drawn ? links.Pool[idx].LabelRect.Min : default;
        max = drawn ? links.Pool[idx].LabelRect.Max : default;
        return drawn;
    }

    /// <summary>Where a pin's label tag was drawn this frame, in screen
    /// space, by the pin's attribute id; false when it has none this frame.
    /// Call after <see cref="EndNodeEditor"/>. Not in imnodes.</summary>
    public static bool TryGetPinLabelRect(int attributeId, out Vector2 min, out Vector2 max)
    {
        Check.Assert(G.CurrentScope == Scope.None, "call after EndNodeEditor");
        ObjectPool<PinData> pins = Editor.Pins;
        int idx = pins.IdToIndex(attributeId);
        bool drawn = idx >= 0 && pins.Pool[idx].LabelDrawn;
        min = drawn ? pins.Pool[idx].LabelRect.Min : default;
        max = drawn ? pins.Pool[idx].LabelRect.Max : default;
        return drawn;
    }

    // ----- taking them

    private static void TakeLinkLabel(LinkData link)
    {
        ImPatchContext g = G;
        link.Label = g.NextLinkLabel;
        g.NextLinkLabel = null;
        link.LabelTextColor = g.Style.Colors[(int)ImPatchCol.LinkLabelText];
        link.LabelDrawn = false;
    }

    private static void TakePinLabel(PinData pin)
    {
        ImPatchContext g = G;
        pin.Label = g.NextPinLabel;
        g.NextPinLabel = null;
        pin.LabelTextColor = g.Style.Colors[(int)ImPatchCol.PinLabelText];
        pin.LabelOutlineColor = g.Style.Colors[(int)ImPatchCol.PinLabelOutline];
        pin.LabelDrawn = false;
    }

    // ----- placing them

    /// <summary>The point half way along a piece of curve, by the length of
    /// the polyline it is drawn as (drooping, when it sags: plan step W8;
    /// swinging, when it swings: W9), and that length.</summary>
    private static Vector2 MiddleOf(in CubicBezier piece, out float length)
    {
        int segments = piece.NumSegments;
        length = 0f;
        Vector2 last = piece.P0;
        for (int i = 1; i <= segments; ++i)
        {
            Vector2 next = EvalCurve(piece, i / (float)segments);
            length += Vector2.Distance(last, next);
            last = next;
        }

        float half = 0.5f * length, walked = 0f;
        last = piece.P0;
        for (int i = 1; i <= segments; ++i)
        {
            Vector2 next = EvalCurve(piece, i / (float)segments);
            float step = Vector2.Distance(last, next);
            if (walked + step >= half && step > 0f)
            {
                return Vector2.Lerp(last, next, (half - walked) / step);
            }
            walked += step;
            last = next;
        }
        return last;
    }

    /// <summary>
    /// Where a link's label sits: the middle, by length, of the longest piece
    /// of its curve through <paramref name="knots"/> (the first of equal
    /// pieces), so off every knot; on a sagging link (plan step W8), the
    /// piece as it hangs. On a swinging link (W9) the longest piece is the
    /// longest at rest, so the label never hops from piece to piece as the
    /// link swings, and it sits at the middle of that piece as it swings.
    /// </summary>
    private static Vector2 LinkLabelAnchor(ReadOnlySpan<Vector2> knots, Vector2 startWay, LinkHang hang)
    {
        float lineSegmentsPerLength = G.Style.LinkLineSegmentsPerLength;
        LinkHang still = new(hang.Slack);
        Vector2 anchor = knots[0];
        float longest = -1f;
        int longestPiece = 0;
        for (int i = 0; i + 1 < knots.Length; ++i)
        {
            CubicBezier piece = GetLinkPiece(knots, i, lineSegmentsPerLength, startWay, still);
            Vector2 middle = MiddleOf(piece, out float length);
            if (length > longest)
            {
                longest = length;
                anchor = middle;
                longestPiece = i;
            }
        }
        if (hang.Rope is null)
        {
            return anchor;
        }
        CubicBezier swinging = GetLinkPiece(knots, longestPiece, lineSegmentsPerLength, startWay, hang);
        return MiddleOf(swinging, out _);
    }

    // ----- drawing them

    /// <summary>The labels' font size: the style's, or ImGui's current one
    /// when the style's is 0.</summary>
    private static float LabelFontSize()
    {
        float size = G.Style.LabelFontSize;
        return size > 0f ? size : ImGui.GetFontSize();
    }

    /// <summary>A label's tag for this text: as wide and tall as the text at
    /// the labels' font size plus <see cref="ImPatchStyle.LabelPadding"/> each
    /// side.</summary>
    private static Vector2 LabelTagSize(string text) =>
        ImGui.CalcTextSizeA(ImGui.GetFont(), LabelFontSize(), float.MaxValue, 0f, text) + 2f * G.Style.LabelPadding;

    /// <summary>A tag with its text: round-ended, filled with
    /// <paramref name="fill"/>, over an outline <paramref name="outlineThickness"/>
    /// wide (none at 0), the text in <paramref name="textColor"/>.</summary>
    private static void DrawLabelTag(Rect tag, string text, uint fill, uint outlineColor, float outlineThickness, uint textColor)
    {
        ImDrawListPtr drawList = G.CanvasDrawList;
        float rounding = 0.5f * tag.GetHeight();
        if (outlineThickness > 0f)
        {
            Vector2 grow = new(outlineThickness, outlineThickness);
            drawList.AddRectFilled(tag.Min - grow, tag.Max + grow, outlineColor, rounding + outlineThickness);
        }
        drawList.AddRectFilled(tag.Min, tag.Max, fill, rounding);
        unsafe
        {
            drawList.AddText(ImGui.GetFont().Handle, LabelFontSize(), tag.Min + G.Style.LabelPadding, textColor, text);
        }
    }

    /// <summary>
    /// After the links: each labelled link's tag, centred on the middle of
    /// its curve's longest piece, in the link's colour for its state over
    /// its outline. (A link pulled off its pin is pulled off after this, so
    /// it keeps its tag that frame; from the next, the app no longer
    /// submits it.)
    /// </summary>
    private static void DrawLinkLabels(EditorContext editor)
    {
        ObjectPool<LinkData> links = editor.Links;
        for (int idx = 0; idx < links.Pool.Count; ++idx)
        {
            LinkData link = links.Pool[idx];
            if (!links.InUse[idx] || link.Label is null)
            {
                continue;
            }

            Span<Vector2> knots = KnotsOf(editor, link, out Vector2 startWay);
            Vector2 anchor = LinkLabelAnchor(knots, startWay, HangOf(link));
            Vector2 size = LabelTagSize(link.Label);
            Vector2 min = Floor(anchor - 0.5f * size);
            Rect tag = new(min, min + size);
            LinkStateColors(editor, idx, out uint color, out uint outlineColor);
            DrawLabelTag(tag, link.Label, color, outlineColor, link.LayoutStyle.OutlineThickness, link.LabelTextColor);
            link.LabelRect = tag;
            link.LabelDrawn = true;
        }
    }

    /// <summary>A pin's label tag, if it has one: beside the pin,
    /// <see cref="ImPatchStyle.PinLabelOffset"/> from its centre on the side
    /// away from its node (right of an output, left of an input), centred on
    /// its line, in <paramref name="pinColor"/>, the pin's colour for its
    /// state, over its outline (<see cref="ImPatchStyle.PinLabelOutlineThickness"/>
    /// each side), which keeps it apart from the links leaving the
    /// pin.</summary>
    private static void DrawPinLabel(PinData pin, uint pinColor)
    {
        if (pin.Label is null)
        {
            return;
        }
        Vector2 size = LabelTagSize(pin.Label);
        float offset = G.Style.PinLabelOffset;
        float left = pin.Type == AttributeType.Input ? pin.Pos.X - offset - size.X : pin.Pos.X + offset;
        Vector2 min = Floor(new Vector2(left, pin.Pos.Y - 0.5f * size.Y));
        Rect tag = new(min, min + size);
        DrawLabelTag(tag, pin.Label, pinColor, pin.LabelOutlineColor, G.Style.PinLabelOutlineThickness, pin.LabelTextColor);
        pin.LabelRect = tag;
        pin.LabelDrawn = true;
    }
}
