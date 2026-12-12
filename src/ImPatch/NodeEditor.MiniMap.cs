// Ported from imnodes (commit b2ec254): the minimap, imnodes.cpp "[SECTION]
// minimap" and its API function MiniMap. imnodes is MIT-licensed, Copyright
// (c) 2019 Johann Muszynski: see LICENSE-imnodes.md beside this file.

using System.Numerics;
using Hexa.NET.ImGui;

namespace ImPatch;

public static unsafe partial class NodeEditor
{
    // [SECTION] the minimap

    /// <summary>
    /// Shows a minimap of the whole graph in a corner of the canvas this
    /// frame: the nodes and links, scaled down, with the canvas's view drawn
    /// over them. A press inside it pans the canvas there, and while the
    /// mouse is over it nothing on the canvas underneath is hovered. Call
    /// before <see cref="EndNodeEditor"/>, which draws it on top of
    /// everything.
    /// </summary>
    /// <param name="sizeFraction">The most of the canvas's width and height
    /// it may take, in (0, 1].</param>
    /// <param name="location">The corner it sits in.</param>
    /// <param name="nodeHoveringCallback">Called with each node whose
    /// minimap rectangle the mouse is over (to show a tooltip, say). Kept for
    /// this frame only.</param>
    /// <param name="nodeHoveringCallbackData">Passed to the callback.</param>
    public static void MiniMap(
        float sizeFraction = 0.2f,
        MiniMapLocation location = MiniMapLocation.TopLeft,
        MiniMapNodeHoveringCallback? nodeHoveringCallback = null,
        object? nodeHoveringCallbackData = null)
    {
        ImPatchContext g = G;
        // Check that editor size fraction is sane; must be in the range (0, 1]
        Check.Assert(sizeFraction > 0f && sizeFraction <= 1f, "the minimap's size fraction must be in (0, 1]");

        // Remember to call before EndNodeEditor
        Check.Assert(g.CurrentScope == Scope.Editor, "MiniMap outside BeginNodeEditor (or inside a node)");

        EditorContext editor = Editor;

        editor.MiniMapEnabled = true;
        editor.MiniMapSizeFraction = sizeFraction;
        editor.MiniMapLocation = location;

        // Set node hovering callback information
        editor.MiniMapNodeHoveringCallback = nodeHoveringCallback;
        editor.MiniMapNodeHoveringCallbackUserData = nodeHoveringCallbackData;

        // Actual drawing/updating of the MiniMap is done in EndNodeEditor so that
        // mini map is draw over everything and all pin/link positions are updated
        // correctly relative to their respective nodes. Hence, we must store some of
        // of the state for the mini map in GImNodes for the actual drawing/updating
    }

    private static bool IsMiniMapActive()
    {
        EditorContext editor = Editor;
        return editor.MiniMapEnabled && editor.MiniMapSizeFraction > 0.0f;
    }

    private static bool IsMiniMapHovered()
    {
        EditorContext editor = Editor;
        return IsMiniMapActive() &&
               ImGui.IsMouseHoveringRect(editor.MiniMapRectScreenSpace.Min, editor.MiniMapRectScreenSpace.Max);
    }

    /// <summary>Where the minimap goes this frame and how far it scales the
    /// grid: as large as the size fraction allows, in the content's aspect
    /// ratio, whole pixels.</summary>
    private static void CalcMiniMapLayout()
    {
        ImPatchContext g = G;
        EditorContext editor = Editor;
        Vector2 offset = g.Style.MiniMapOffset;
        Vector2 border = g.Style.MiniMapPadding;
        Rect editorRect = g.CanvasRectScreenSpace;

        // Compute the size of the mini-map area
        Vector2 miniMapSize;
        float miniMapScaling;
        {
            Vector2 maxSize = Floor(editorRect.GetSize() * editor.MiniMapSizeFraction - border * 2.0f);
            float maxSizeAspectRatio = maxSize.X / maxSize.Y;
            Vector2 gridContentSize = editor.GridContentBounds.IsInverted()
                ? maxSize
                : Floor(editor.GridContentBounds.GetSize());
            float gridContentAspectRatio = gridContentSize.X / gridContentSize.Y;
            miniMapSize = Floor(
                gridContentAspectRatio > maxSizeAspectRatio
                    ? new Vector2(maxSize.X, maxSize.X / gridContentAspectRatio)
                    : new Vector2(maxSize.Y * gridContentAspectRatio, maxSize.Y));
            miniMapScaling = miniMapSize.X / gridContentSize.X;
        }

        // Compute location of the mini-map
        Vector2 miniMapPos;
        {
            Vector2 align;

            switch (editor.MiniMapLocation)
            {
                case MiniMapLocation.BottomRight:
                    align.X = 1.0f;
                    align.Y = 1.0f;
                    break;
                case MiniMapLocation.BottomLeft:
                    align.X = 0.0f;
                    align.Y = 1.0f;
                    break;
                case MiniMapLocation.TopRight:
                    align.X = 1.0f;
                    align.Y = 0.0f;
                    break;
                case MiniMapLocation.TopLeft: // [[fallthrough]]
                default:
                    align.X = 0.0f;
                    align.Y = 0.0f;
                    break;
            }

            Vector2 topLeftPos = editorRect.Min + offset + border;
            Vector2 bottomRightPos = editorRect.Max - offset - border - miniMapSize;
            miniMapPos = Floor(Lerp(topLeftPos, bottomRightPos, align));
        }

        editor.MiniMapRectScreenSpace = new Rect(miniMapPos - border, miniMapPos + miniMapSize + border);
        editor.MiniMapContentScreenSpace = new Rect(miniMapPos, miniMapPos + miniMapSize);
        editor.MiniMapScaling = miniMapScaling;
    }

    private static void MiniMapDrawNode(EditorContext editor, int nodeIdx)
    {
        ImPatchContext g = G;
        NodeData node = editor.Nodes.Pool[nodeIdx];

        Rect nodeRect = ScreenSpaceToMiniMapSpace(editor, node.Rect);

        // Round to near whole pixel value for corner-rounding to prevent visual glitches
        float miniMapNodeRounding = MathF.Floor(node.LayoutStyle.CornerRounding * editor.MiniMapScaling);

        uint miniMapNodeBackground;

        if (editor.ClickInteraction.Type == ClickInteractionType.None &&
            ImGui.IsMouseHoveringRect(nodeRect.Min, nodeRect.Max))
        {
            miniMapNodeBackground = g.Style.Colors[(int)ImPatchCol.MiniMapNodeBackgroundHovered];

            // Run user callback when hovering a mini-map node
            editor.MiniMapNodeHoveringCallback?.Invoke(node.Id, editor.MiniMapNodeHoveringCallbackUserData);
        }
        else if (editor.SelectedNodeIndices.Contains(nodeIdx))
        {
            miniMapNodeBackground = g.Style.Colors[(int)ImPatchCol.MiniMapNodeBackgroundSelected];
        }
        else
        {
            miniMapNodeBackground = g.Style.Colors[(int)ImPatchCol.MiniMapNodeBackground];
        }

        uint miniMapNodeOutline = g.Style.Colors[(int)ImPatchCol.MiniMapNodeOutline];

        g.CanvasDrawList.AddRectFilled(nodeRect.Min, nodeRect.Max, miniMapNodeBackground, miniMapNodeRounding);

        g.CanvasDrawList.AddRect(nodeRect.Min, nodeRect.Max, miniMapNodeOutline, miniMapNodeRounding);
    }

    private static void MiniMapDrawLink(EditorContext editor, int linkIdx)
    {
        ImPatchContext g = G;
        LinkData link = editor.Links.Pool[linkIdx];

        // It's possible for a link to be deleted in begin_link_interaction. A user
        // may detach a link, resulting in the link wire snapping to the mouse
        // position.
        //
        // In other words, skip rendering the link if it was deleted.
        if (g.DeletedLinkIdx == linkIdx)
        {
            return;
        }

        uint linkColor = g.Style.Colors[
            editor.SelectedLinkIndices.Contains(linkIdx) ? (int)ImPatchCol.MiniMapLinkSelected : (int)ImPatchCol.MiniMapLink];

        // A loose link (plan step W5): its curve, without the plug.
        if (link.EndPinIdx == -1)
        {
            MiniMapDrawLooseLink(editor, link, linkColor);
            return;
        }

        PinData startPin = editor.Pins.Pool[link.StartPinIdx];
        PinData endPin = editor.Pins.Pool[link.EndPinIdx];

        // A link with bend points bends through them here too, scaled down;
        // the points themselves are not drawn (plan step W4). A branch leaves
        // its dot, which is not drawn either (W6).
        if (TakesAPath(link))
        {
            Span<Vector2> knots = LinkKnots(editor, startPin.Pos, endPin.Pos, startPin.Type, link.Points);
            Vector2 startWay = HangFromJunction(editor, link, knots);
            for (int i = 0; i < knots.Length; ++i)
            {
                knots[i] = ScreenSpaceToMiniMapSpace(editor, knots[i]);
            }
            StrokeLinkPath(
                knots,
                startWay,
                linkColor,
                link.LayoutStyle.Thickness * editor.MiniMapScaling,
                g.Style.LinkLineSegmentsPerLength / editor.MiniMapScaling,
                HangOf(link, editor.MiniMapScaling));
            return;
        }

        CubicBezier cubicBezier = GetCubicBezier(
            ScreenSpaceToMiniMapSpace(editor, startPin.Pos),
            ScreenSpaceToMiniMapSpace(editor, endPin.Pos),
            startPin.Type,
            g.Style.LinkLineSegmentsPerLength / editor.MiniMapScaling,
            HangOf(link, editor.MiniMapScaling));

        // The link's own thickness, scaled (imnodes scaled the style's, read
        // here, for every link). No outline: the minimap draws every link in
        // one colour, at a fraction of a pixel's outline. A sagging link
        // (plan step W8) hangs here too, its droop scaled with its length,
        // and a swinging one (W9) swings, scaled.
        if (Droops(cubicBezier))
        {
            StrokeCurve(cubicBezier, linkColor, link.LayoutStyle.Thickness * editor.MiniMapScaling);
            return;
        }
        g.CanvasDrawList.AddBezierCubic(
            cubicBezier.P0,
            cubicBezier.P1,
            cubicBezier.P2,
            cubicBezier.P3,
            linkColor,
            link.LayoutStyle.Thickness * editor.MiniMapScaling,
            cubicBezier.NumSegments);
    }

    /// <summary>Draws the minimap and handles a press on it.</summary>
    private static void MiniMapUpdate()
    {
        ImPatchContext g = G;
        EditorContext editor = Editor;

        uint miniMapBackground;

        if (IsMiniMapHovered())
        {
            miniMapBackground = g.Style.Colors[(int)ImPatchCol.MiniMapBackgroundHovered];
        }
        else
        {
            miniMapBackground = g.Style.Colors[(int)ImPatchCol.MiniMapBackground];
        }

        // Create a child window bellow mini-map, so it blocks all mouse interaction on canvas.
        ImGuiWindowFlags flags = ImGuiWindowFlags.NoBackground;
        ImGui.SetCursorScreenPos(editor.MiniMapRectScreenSpace.Min);
        // imnodes' BeginChild(id, size, false, flags): the bool is the border.
        fixed (byte* id = "minimap"u8)
        {
            ImGui.BeginChild(id, editor.MiniMapRectScreenSpace.GetSize(), ImGuiChildFlags.None, flags);
        }

        Rect miniMapRect = editor.MiniMapRectScreenSpace;

        // Draw minimap background and border
        g.CanvasDrawList.AddRectFilled(miniMapRect.Min, miniMapRect.Max, miniMapBackground);

        g.CanvasDrawList.AddRect(miniMapRect.Min, miniMapRect.Max, g.Style.Colors[(int)ImPatchCol.MiniMapOutline]);

        // Clip draw list items to mini-map rect (after drawing background/outline)
        g.CanvasDrawList.PushClipRect(miniMapRect.Min, miniMapRect.Max, true /* intersect with editor clip-rect */);

        // Draw links first so they appear under nodes, and we can use the same draw channel
        for (int linkIdx = 0; linkIdx < editor.Links.Pool.Count; ++linkIdx)
        {
            if (editor.Links.InUse[linkIdx])
            {
                MiniMapDrawLink(editor, linkIdx);
            }
        }

        for (int nodeIdx = 0; nodeIdx < editor.Nodes.Pool.Count; ++nodeIdx)
        {
            if (editor.Nodes.InUse[nodeIdx])
            {
                MiniMapDrawNode(editor, nodeIdx);
            }
        }

        // Draw editor canvas rect inside mini-map
        {
            uint canvasColor = g.Style.Colors[(int)ImPatchCol.MiniMapCanvas];
            uint outlineColor = g.Style.Colors[(int)ImPatchCol.MiniMapCanvasOutline];
            Rect rect = ScreenSpaceToMiniMapSpace(editor, g.CanvasRectScreenSpace);

            g.CanvasDrawList.AddRectFilled(rect.Min, rect.Max, canvasColor);
            g.CanvasDrawList.AddRect(rect.Min, rect.Max, outlineColor);
        }

        // Have to pop mini-map clip rect
        g.CanvasDrawList.PopClipRect();

        bool miniMapIsHovered = ImGui.IsWindowHovered();
        g.MiniMapWindowHovered = miniMapIsHovered;

        ImGui.EndChild();

        // With a link held too (plan step W3): the view moves and the link
        // stays held.
        bool centerOnClick = miniMapIsHovered && ImGui.IsMouseDown(ImGuiMouseButton.Left) &&
                             (editor.ClickInteraction.Type == ClickInteractionType.None || IsHoldingLink(editor)) &&
                             g.NodeIdxSubmissionOrder.Count != 0;
        if (centerOnClick)
        {
            Vector2 target = MiniMapSpaceToGridSpace(editor, ImGui.GetMousePos());
            Vector2 center = g.CanvasRectScreenSpace.GetSize() * 0.5f;
            editor.Panning = Floor(center - target);
        }

        // Reset callback info after use
        editor.MiniMapNodeHoveringCallback = null;
        editor.MiniMapNodeHoveringCallbackUserData = null;
    }
}
