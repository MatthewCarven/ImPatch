// Ported from imnodes (commit b2ec254): drawing the grid, the nodes and their
// pins, imnodes.cpp "[SECTION] render helpers". imnodes is MIT-licensed,
// Copyright (c) 2019 Johann Muszynski: see LICENSE-imnodes.md beside this
// file.

using System.Numerics;
using Hexa.NET.ImGui;

namespace ImPatch;

public static partial class NodeEditor
{
    private static Rect GetItemRect() => new(ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

    private static Vector2 GetNodeTitleBarOrigin(NodeData node) => node.Origin + node.LayoutStyle.Padding;

    private static Vector2 GetNodeContentOrigin(NodeData node)
    {
        Vector2 titleBarHeight =
            new(0f, node.TitleBarContentRect.GetHeight() + 2.0f * node.LayoutStyle.Padding.Y);
        return node.Origin + titleBarHeight + node.LayoutStyle.Padding;
    }

    /// <summary>The title bar's rectangle: its content padded, as wide as the
    /// node was when it last ended.</summary>
    private static Rect GetNodeTitleRect(NodeData node)
    {
        Rect expandedTitleRect = node.TitleBarContentRect;
        expandedTitleRect.Expand(node.LayoutStyle.Padding);

        return new Rect(
            expandedTitleRect.Min,
            expandedTitleRect.Min + new Vector2(node.Rect.GetWidth(), 0f) +
                new Vector2(0f, expandedTitleRect.GetHeight()));
    }

    private static void DrawGrid(EditorContext editor, Vector2 canvasSize)
    {
        ImPatchContext g = G;
        Vector2 offset = editor.Panning;
        uint lineColor = g.Style.Colors[(int)ImPatchCol.GridLine];
        uint lineColorPrim = g.Style.Colors[(int)ImPatchCol.GridLinePrimary];
        bool drawPrimary = (g.Style.Flags & ImPatchStyleFlags.GridLinesPrimary) != 0;

        for (float x = FMod(offset.X, g.Style.GridSpacing); x < canvasSize.X; x += g.Style.GridSpacing)
        {
            g.CanvasDrawList.AddLine(
                EditorSpaceToScreenSpace(new Vector2(x, 0.0f)),
                EditorSpaceToScreenSpace(new Vector2(x, canvasSize.Y)),
                offset.X - x == 0f && drawPrimary ? lineColorPrim : lineColor);
        }

        for (float y = FMod(offset.Y, g.Style.GridSpacing); y < canvasSize.Y; y += g.Style.GridSpacing)
        {
            g.CanvasDrawList.AddLine(
                EditorSpaceToScreenSpace(new Vector2(0.0f, y)),
                EditorSpaceToScreenSpace(new Vector2(canvasSize.X, y)),
                offset.Y - y == 0f && drawPrimary ? lineColorPrim : lineColor);
        }
    }

    private struct QuadOffsets
    {
        public Vector2 TopLeft, BottomLeft, BottomRight, TopRight;
    }

    private static QuadOffsets CalculateQuadOffsets(float sideLength)
    {
        float halfSide = 0.5f * sideLength;

        QuadOffsets offset;

        offset.TopLeft = new Vector2(-halfSide, halfSide);
        offset.BottomLeft = new Vector2(-halfSide, -halfSide);
        offset.BottomRight = new Vector2(halfSide, -halfSide);
        offset.TopRight = new Vector2(halfSide, halfSide);

        return offset;
    }

    private struct TriangleOffsets
    {
        public Vector2 TopLeft, BottomLeft, Right;
    }

    private static TriangleOffsets CalculateTriangleOffsets(float sideLength)
    {
        // Calculates the Vec2 offsets from an equilateral triangle's midpoint to
        // its vertices. Here is how the left_offset and right_offset are
        // calculated.
        //
        // For an equilateral triangle of side length s, the
        // triangle's height, h, is h = s * sqrt(3) / 2.
        //
        // The length from the base to the midpoint is (1 / 3) * h. The length from
        // the midpoint to the triangle vertex is (2 / 3) * h.
        float sqrt3 = MathF.Sqrt(3.0f);
        float leftOffset = -0.1666666666667f * sqrt3 * sideLength;
        float rightOffset = 0.333333333333f * sqrt3 * sideLength;
        float verticalOffset = 0.5f * sideLength;

        TriangleOffsets offset;
        offset.TopLeft = new Vector2(leftOffset, verticalOffset);
        offset.BottomLeft = new Vector2(leftOffset, -verticalOffset);
        offset.Right = new Vector2(rightOffset, 0f);

        return offset;
    }

    private static void DrawPinShape(Vector2 pinPos, PinData pin, uint pinColor)
    {
        const int CircleNumSegments = 8;

        ImPatchContext g = G;
        ImDrawListPtr drawList = g.CanvasDrawList;
        ImPatchStyle style = g.Style;
        switch (pin.Shape)
        {
            case PinShape.Circle:
            {
                drawList.AddCircle(
                    pinPos,
                    style.PinCircleRadius,
                    pinColor,
                    CircleNumSegments,
                    style.PinLineThickness);
            }
            break;
            case PinShape.CircleFilled:
            {
                drawList.AddCircleFilled(pinPos, style.PinCircleRadius, pinColor, CircleNumSegments);
            }
            break;
            case PinShape.Quad:
            {
                QuadOffsets offset = CalculateQuadOffsets(style.PinQuadSideLength);
                drawList.AddQuad(
                    pinPos + offset.TopLeft,
                    pinPos + offset.BottomLeft,
                    pinPos + offset.BottomRight,
                    pinPos + offset.TopRight,
                    pinColor,
                    style.PinLineThickness);
            }
            break;
            case PinShape.QuadFilled:
            {
                QuadOffsets offset = CalculateQuadOffsets(style.PinQuadSideLength);
                drawList.AddQuadFilled(
                    pinPos + offset.TopLeft,
                    pinPos + offset.BottomLeft,
                    pinPos + offset.BottomRight,
                    pinPos + offset.TopRight,
                    pinColor);
            }
            break;
            case PinShape.Triangle:
            {
                TriangleOffsets offset = CalculateTriangleOffsets(style.PinTriangleSideLength);
                drawList.AddTriangle(
                    pinPos + offset.TopLeft,
                    pinPos + offset.BottomLeft,
                    pinPos + offset.Right,
                    pinColor,
                    // NOTE: for some weird reason, the line drawn by AddTriangle is
                    // much thinner than the lines drawn by AddCircle or AddQuad.
                    // Multiplying the line thickness by two seemed to solve the
                    // problem at a few different thickness values.
                    2f * style.PinLineThickness);
            }
            break;
            case PinShape.TriangleFilled:
            {
                TriangleOffsets offset = CalculateTriangleOffsets(style.PinTriangleSideLength);
                drawList.AddTriangleFilled(
                    pinPos + offset.TopLeft,
                    pinPos + offset.BottomLeft,
                    pinPos + offset.Right,
                    pinColor);
            }
            break;
            default:
                Check.Assert(false, "Invalid PinShape value!");
                break;
        }
    }

    private static void DrawPin(EditorContext editor, int pinIdx)
    {
        PinData pin = editor.Pins.Pool[pinIdx];
        Rect parentNodeRect = editor.Nodes.Pool[pin.ParentNodeIdx].Rect;

        pin.Pos = GetScreenSpacePinCoordinates(parentNodeRect, pin.AttributeRect, pin.Type);

        uint pinColor = pin.ColorStyle.Background;

        if (G.HoveredPinIdx == pinIdx)
        {
            pinColor = pin.ColorStyle.Hovered;
        }

        DrawPinShape(pin.Pos, pin, pinColor);
        DrawPinLabel(pin, pinColor); // plan step W7; not in imnodes
    }

    private static void DrawNode(EditorContext editor, int nodeIdx)
    {
        ImPatchContext g = G;
        NodeData node = editor.Nodes.Pool[nodeIdx];
        ImGui.SetCursorPos(node.Origin + editor.Panning);

        bool nodeHovered =
            g.HoveredNodeIdx == nodeIdx &&
            editor.ClickInteraction.Type != ClickInteractionType.BoxSelection;

        uint nodeBackground = node.ColorStyle.Background;
        uint titlebarBackground = node.ColorStyle.Titlebar;

        if (editor.SelectedNodeIndices.Contains(nodeIdx))
        {
            nodeBackground = node.ColorStyle.BackgroundSelected;
            titlebarBackground = node.ColorStyle.TitlebarSelected;
        }
        else if (nodeHovered)
        {
            nodeBackground = node.ColorStyle.BackgroundHovered;
            titlebarBackground = node.ColorStyle.TitlebarHovered;
        }

        ImDrawListPtr drawList = g.CanvasDrawList;
        {
            // node base
            drawList.AddRectFilled(node.Rect.Min, node.Rect.Max, nodeBackground, node.LayoutStyle.CornerRounding);

            // title bar:
            if (node.TitleBarContentRect.GetHeight() > 0f)
            {
                Rect titleBarRect = GetNodeTitleRect(node);

                drawList.AddRectFilled(
                    titleBarRect.Min,
                    titleBarRect.Max,
                    titlebarBackground,
                    node.LayoutStyle.CornerRounding,
                    ImDrawFlags.RoundCornersTop);
            }

            if ((g.Style.Flags & ImPatchStyleFlags.NodeOutline) != 0)
            {
                drawList.AddRect(
                    node.Rect.Min,
                    node.Rect.Max,
                    node.ColorStyle.Outline,
                    node.LayoutStyle.CornerRounding,
                    ImDrawFlags.RoundCornersAll,
                    node.LayoutStyle.BorderThickness);
            }
        }

        for (int i = 0; i < node.PinIndices.Count; ++i)
        {
            DrawPin(editor, node.PinIndices[i]);
        }

        if (nodeHovered)
        {
            g.HoveredNodeIdx = nodeIdx;
        }
    }

    private static void DrawLink(EditorContext editor, int linkIdx)
    {
        ImPatchContext g = G;
        LinkData link = editor.Links.Pool[linkIdx];

        bool linkHovered =
            g.HoveredLinkIdx == linkIdx &&
            editor.ClickInteraction.Type != ClickInteractionType.BoxSelection;

        if (linkHovered)
        {
            g.HoveredLinkIdx = linkIdx;
        }

        // It's possible for a link to be deleted in begin_link_interaction. A user
        // may detach a link, resulting in the link wire snapping to the mouse
        // position.
        //
        // In other words, skip rendering the link if it was deleted.
        if (g.DeletedLinkIdx == linkIdx)
        {
            return;
        }

        // The outline follows the state as the colour does (not in imnodes,
        // which had no outline), so it can suit each state's colour.
        uint linkColor = link.ColorStyle.Base;
        uint outlineColor = link.ColorStyle.Outline;
        bool linkSelected = editor.SelectedLinkIndices.Contains(linkIdx);
        if (linkSelected)
        {
            linkColor = link.ColorStyle.Selected;
            outlineColor = link.ColorStyle.OutlineSelected;
        }
        else if (linkHovered)
        {
            linkColor = link.ColorStyle.Hovered;
            outlineColor = link.ColorStyle.OutlineHovered;
        }

        // A loose link (plan step W5) runs to its free end, with a plug.
        if (link.EndPinIdx == -1)
        {
            DrawLooseLink(editor, linkIdx, linkHovered, linkSelected, linkColor, outlineColor);
            return;
        }

        PinData startPin = editor.Pins.Pool[link.StartPinIdx];
        PinData endPin = editor.Pins.Pool[link.EndPinIdx];

        // A link with bend points (plan step W4) bends through them, and a
        // branch (W6) leaves its dot.
        if (TakesAPath(link))
        {
            DrawLinkWithPoints(editor, linkIdx, startPin, endPin, linkHovered, linkSelected, linkColor, outlineColor);
            return;
        }

        CubicBezier cubicBezier = GetCubicBezier(
            startPin.Pos, endPin.Pos, startPin.Type, g.Style.LinkLineSegmentsPerLength, HangOf(link));
        DrawLinkCurve(
            cubicBezier,
            linkColor,
            link.LayoutStyle.Thickness,
            outlineColor,
            link.LayoutStyle.OutlineThickness);
    }

    /// <summary>
    /// Draws a link's curve at its thickness, over its outline when it has
    /// one: the same curve, in the outline colour, wider by the outline's
    /// thickness on each side (not in imnodes, which drew the curve alone,
    /// at the style's thickness). Each link is drawn whole, outline then
    /// curve, so a link crossing an earlier one crosses that one's curve
    /// with its outline too. A sagging curve (plan step W8), or a swinging
    /// one (W9), is stroked through its points as the cubic's are, with their
    /// droop and swing.
    /// </summary>
    private static void DrawLinkCurve(
        in CubicBezier cubicBezier, uint color, float thickness, uint outlineColor, float outlineThickness)
    {
        ImDrawListPtr drawList = G.CanvasDrawList;
        if (Droops(cubicBezier))
        {
            if (outlineThickness > 0f)
            {
                StrokeCurve(cubicBezier, outlineColor, thickness + 2f * outlineThickness);
            }
            StrokeCurve(cubicBezier, color, thickness);
            return;
        }

        if (outlineThickness > 0f)
        {
            drawList.AddBezierCubic(
                cubicBezier.P0,
                cubicBezier.P1,
                cubicBezier.P2,
                cubicBezier.P3,
                outlineColor,
                thickness + 2f * outlineThickness,
                cubicBezier.NumSegments);
        }

        drawList.AddBezierCubic(
            cubicBezier.P0,
            cubicBezier.P1,
            cubicBezier.P2,
            cubicBezier.P3,
            color,
            thickness,
            cubicBezier.NumSegments);
    }

    /// <summary>One curve as one stroke, as ImGui's <c>AddBezierCubic</c>
    /// strokes it: from its start through its points.</summary>
    private static void StrokeCurve(in CubicBezier cubicBezier, uint color, float thickness)
    {
        ImDrawListPtr drawList = G.CanvasDrawList;
        drawList.PathLineTo(cubicBezier.P0);
        PathCurveTo(drawList, cubicBezier);
        drawList.PathStroke(color, ImDrawFlags.None, thickness);
    }

    /// <summary>
    /// Adds a curve's points after its start to the draw list's path: ImGui's
    /// own <c>PathBezierCubicCurveTo</c> for imnodes' curve, which with no
    /// sag draws exactly as before; for a sagging one (plan step W8), or a
    /// swinging one (W9), the same points (t = i / segments, as ImGui steps)
    /// each dropped by its droop and moved by its swing (<see cref="EvalCurve"/>),
    /// so the stroke is the curve that hover and the box selector test.
    /// </summary>
    private static void PathCurveTo(ImDrawListPtr drawList, in CubicBezier cubicBezier)
    {
        if (!Droops(cubicBezier))
        {
            drawList.PathBezierCubicCurveTo(cubicBezier.P1, cubicBezier.P2, cubicBezier.P3, cubicBezier.NumSegments);
            return;
        }
        float tStep = 1.0f / cubicBezier.NumSegments;
        for (int i = 1; i <= cubicBezier.NumSegments; ++i)
        {
            drawList.PathLineTo(EvalCurve(cubicBezier, tStep * i));
        }
    }
}
