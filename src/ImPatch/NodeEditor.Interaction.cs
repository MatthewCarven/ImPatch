// Ported from imnodes (commit b2ec254): what a press on the canvas does and
// what the mouse is over, imnodes.cpp "[SECTION] ui state logic". imnodes is
// MIT-licensed, Copyright (c) 2019 Johann Muszynski: see LICENSE-imnodes.md
// beside this file.

using System.Numerics;
using Hexa.NET.ImGui;

namespace CSharpSynthRack.Nodes;

public static partial class NodeEditor
{
    private static Vector2 GetScreenSpacePinCoordinates(Rect nodeRect, Rect attributeRect, AttributeType type)
    {
        Check.Assert(type == AttributeType.Input || type == AttributeType.Output, "a pin is an input or an output");
        NodesStyle style = G.Style;
        float x = type == AttributeType.Input
            ? (nodeRect.Min.X - style.PinOffset)
            : (nodeRect.Max.X + style.PinOffset);
        return new Vector2(x, 0.5f * (attributeRect.Min.Y + attributeRect.Max.Y));
    }

    private static Vector2 GetScreenSpacePinCoordinates(EditorContext editor, PinData pin)
    {
        Rect parentNodeRect = editor.Nodes.Pool[pin.ParentNodeIdx].Rect;
        return GetScreenSpacePinCoordinates(parentNodeRect, pin.AttributeRect, pin.Type);
    }

    /// <summary>Whether the mouse is over the canvas, while the canvas's
    /// child window is hovered or focused. Call with the canvas current.</summary>
    private static bool MouseInCanvas()
    {
        // This flag should be true either when hovering or clicking something in the canvas.
        bool isWindowHoveredOrFocused = ImGui.IsWindowHovered() || ImGui.IsWindowFocused();

        return isWindowHoveredOrFocused && G.CanvasRectScreenSpace.Contains(ImGui.GetMousePos());
    }

    private static void BeginNodeSelection(EditorContext editor, int nodeIdx)
    {
        // Don't start selecting a node if we are e.g. already creating and dragging
        // a new link! New link creation can happen when the mouse is clicked over
        // a node, but within the hover radius of a pin.
        if (editor.ClickInteraction.Type != ClickInteractionType.None)
        {
            return;
        }

        NodesContext g = G;
        editor.ClickInteraction.Type = ClickInteractionType.Node;
        // If the node is not already contained in the selection, then we want only
        // the interaction node to be selected, effective immediately.
        //
        // If the multiple selection modifier is active, we want to add this node
        // to the current list of selected nodes.
        //
        // Otherwise, we want to allow for the possibility of multiple nodes to be
        // moved at once.
        if (!editor.SelectedNodeIndices.Contains(nodeIdx))
        {
            editor.SelectedLinkIndices.Clear();
            if (!g.MultipleSelectModifier)
            {
                editor.SelectedNodeIndices.Clear();
            }
            editor.SelectedNodeIndices.Add(nodeIdx);

            // Ensure that individually selected nodes get rendered on top
            List<int> depthStack = editor.NodeDepthOrder;
            int elem = depthStack.IndexOf(nodeIdx);
            Check.Assert(elem >= 0, "a node in use is missing from the depth order");
            depthStack.RemoveAt(elem);
            depthStack.Add(nodeIdx);
        }
        // Deselect a previously-selected node
        else if (g.MultipleSelectModifier)
        {
            int nodePtr = editor.SelectedNodeIndices.IndexOf(nodeIdx);
            editor.SelectedNodeIndices.RemoveAt(nodePtr);

            // Don't allow dragging after deselecting
            editor.ClickInteraction.Type = ClickInteractionType.None;
        }

        // To support snapping of multiple nodes, we need to store the offset of
        // each node in the selection to the origin of the dragged node.
        Vector2 refOrigin = editor.Nodes.Pool[nodeIdx].Origin;
        editor.PrimaryNodeOffset = refOrigin + g.CanvasOriginScreenSpace + editor.Panning - g.MousePos;

        editor.SelectedNodeOffsets.Clear();
        for (int idx = 0; idx < editor.SelectedNodeIndices.Count; idx++)
        {
            int node = editor.SelectedNodeIndices[idx];
            Vector2 nodeOrigin = editor.Nodes.Pool[node].Origin - refOrigin;
            editor.SelectedNodeOffsets.Add(nodeOrigin);
        }
    }

    // N1.3: BeginLinkSelection, BeginLinkDetach and BeginLinkInteraction.

    private static void BeginLinkCreation(EditorContext editor, int hoveredPinIdx)
    {
        editor.ClickInteraction.Type = ClickInteractionType.LinkCreation;
        editor.ClickInteraction.LinkCreation.StartPinIdx = hoveredPinIdx;
        editor.ClickInteraction.LinkCreation.EndPinIdx = -1;
        editor.ClickInteraction.LinkCreation.Type = LinkCreationType.Standard;
        G.UIState |= UIState.LinkStarted;
    }

    private static void BeginCanvasInteraction(EditorContext editor)
    {
        NodesContext g = G;
        bool anyUiElementHovered =
            g.HoveredNodeIdx != -1 || g.HoveredLinkIdx != -1 ||
            g.HoveredPinIdx != -1 || ImGui.IsAnyItemHovered();

        bool mouseNotInCanvas = !MouseInCanvas();

        if (editor.ClickInteraction.Type != ClickInteractionType.None ||
            anyUiElementHovered || mouseNotInCanvas)
        {
            return;
        }

        bool startedPanning = g.AltMouseClicked;

        if (startedPanning)
        {
            editor.ClickInteraction.Type = ClickInteractionType.Panning;
        }
        else if (g.LeftMouseClicked)
        {
            editor.ClickInteraction.Type = ClickInteractionType.BoxSelection;
            editor.ClickInteraction.BoxSelectorRect.Min = ScreenSpaceToGridSpace(editor, g.MousePos);
        }
    }

    private static void BoxSelectorUpdateSelection(EditorContext editor, Rect boxRect)
    {
        // Invert box selector coordinates as needed

        if (boxRect.Min.X > boxRect.Max.X)
        {
            (boxRect.Min.X, boxRect.Max.X) = (boxRect.Max.X, boxRect.Min.X);
        }

        if (boxRect.Min.Y > boxRect.Max.Y)
        {
            (boxRect.Min.Y, boxRect.Max.Y) = (boxRect.Max.Y, boxRect.Min.Y);
        }

        // Update node selection

        editor.SelectedNodeIndices.Clear();

        // Test for overlap against node rectangles

        for (int nodeIdx = 0; nodeIdx < editor.Nodes.Pool.Count; ++nodeIdx)
        {
            if (editor.Nodes.InUse[nodeIdx])
            {
                NodeData node = editor.Nodes.Pool[nodeIdx];
                if (boxRect.Overlaps(node.Rect))
                {
                    editor.SelectedNodeIndices.Add(nodeIdx);
                }
            }
        }

        // Update link selection

        editor.SelectedLinkIndices.Clear();

        // N1.3: the test for overlap against links (RectangleOverlapsLink).
        // No link can be in use until Link is ported.
        AssertNoLinks(editor.Links);
    }

    private static void TranslateSelectedNodes(EditorContext editor)
    {
        NodesContext g = G;
        if (g.LeftMouseDragging)
        {
            // If we have grid snap enabled, don't start moving nodes until we've moved the mouse
            // slightly
            bool shouldTranslate = (g.Style.Flags & NodesStyleFlags.GridSnapping) != 0
                ? ImGui.GetIO().MouseDragMaxDistanceSqr[0] > 5.0
                : true;

            Vector2 origin = SnapOriginToGrid(
                g.MousePos - g.CanvasOriginScreenSpace - editor.Panning +
                editor.PrimaryNodeOffset);
            for (int i = 0; i < editor.SelectedNodeIndices.Count; ++i)
            {
                Vector2 nodeRel = editor.SelectedNodeOffsets[i];
                int nodeIdx = editor.SelectedNodeIndices[i];
                NodeData node = editor.Nodes.Pool[nodeIdx];
                if (node.Draggable && shouldTranslate)
                {
                    node.Origin = origin + nodeRel + editor.AutoPanningDelta;
                }
            }
        }
    }

    // N1.3: LinkPredicate, FindDuplicateLink and ShouldLinkSnapToPin.

    private static void ClickInteractionUpdate(EditorContext editor)
    {
        NodesContext g = G;
        switch (editor.ClickInteraction.Type)
        {
            case ClickInteractionType.BoxSelection:
            {
                editor.ClickInteraction.BoxSelectorRect.Max = ScreenSpaceToGridSpace(editor, g.MousePos);

                Rect boxRect = editor.ClickInteraction.BoxSelectorRect;
                boxRect.Min = GridSpaceToScreenSpace(editor, boxRect.Min);
                boxRect.Max = GridSpaceToScreenSpace(editor, boxRect.Max);

                BoxSelectorUpdateSelection(editor, boxRect);

                uint boxSelectorColor = g.Style.Colors[(int)NodesCol.BoxSelector];
                uint boxSelectorOutline = g.Style.Colors[(int)NodesCol.BoxSelectorOutline];
                g.CanvasDrawList.AddRectFilled(boxRect.Min, boxRect.Max, boxSelectorColor);
                g.CanvasDrawList.AddRect(boxRect.Min, boxRect.Max, boxSelectorOutline);

                if (g.LeftMouseReleased)
                {
                    List<int> depthStack = editor.NodeDepthOrder;
                    List<int> selectedIdxs = editor.SelectedNodeIndices;

                    // Bump the selected node indices, in order, to the top of the depth stack.
                    // NOTE: this algorithm has worst case time complexity of O(N^2), if the node selection
                    // is ~ N (due to selected_idxs.contains()).

                    if ((selectedIdxs.Count > 0) && (selectedIdxs.Count < depthStack.Count))
                    {
                        int numMoved = 0; // The number of indices moved. Stop after selected_idxs.Size
                        for (int i = 0; i < depthStack.Count - selectedIdxs.Count; ++i)
                        {
                            for (int nodeIdx = depthStack[i]; selectedIdxs.Contains(nodeIdx); nodeIdx = depthStack[i])
                            {
                                depthStack.RemoveAt(i);
                                depthStack.Add(nodeIdx);
                                ++numMoved;
                            }

                            if (numMoved == selectedIdxs.Count)
                            {
                                break;
                            }
                        }
                    }

                    editor.ClickInteraction.Type = ClickInteractionType.None;
                }
            }
            break;
            case ClickInteractionType.Node:
            {
                TranslateSelectedNodes(editor);

                if (g.LeftMouseReleased)
                {
                    editor.ClickInteraction.Type = ClickInteractionType.None;
                }
            }
            break;
            case ClickInteractionType.Link:
            {
                if (g.LeftMouseReleased)
                {
                    editor.ClickInteraction.Type = ClickInteractionType.None;
                }
            }
            break;
            case ClickInteractionType.LinkCreation:
            {
                // N1.3: the link being dragged (snapping to a pin, its curve,
                // the created and dropped events). Until then a drag from a
                // pin draws nothing and ends, at the release, as a drop away
                // from any pin does.
                if (g.LeftMouseReleased)
                {
                    editor.ClickInteraction.Type = ClickInteractionType.None;
                    g.UIState |= UIState.LinkDropped;
                }
            }
            break;
            case ClickInteractionType.Panning:
            {
                bool dragging = g.AltMouseDragging;

                if (dragging)
                {
                    editor.Panning += ImGui.GetIO().MouseDelta;
                }
                else
                {
                    editor.ClickInteraction.Type = ClickInteractionType.None;
                }
            }
            break;
            case ClickInteractionType.ImGuiItem:
            {
                if (g.LeftMouseReleased)
                {
                    editor.ClickInteraction.Type = ClickInteractionType.None;
                }
            }
            // imnodes falls through from here to the empty None case.
            break;
            case ClickInteractionType.None:
                break;
            default:
                Check.Assert(false, "Unreachable code!");
                break;
        }
    }

    /// <summary>The pins a node above another covers: they can't be
    /// hovered.</summary>
    private static void ResolveOccludedPins(EditorContext editor, List<int> occludedPinIndices)
    {
        List<int> depthStack = editor.NodeDepthOrder;

        occludedPinIndices.Clear();

        if (depthStack.Count < 2)
        {
            return;
        }

        // For each node in the depth stack
        for (int depthIdx = 0; depthIdx < (depthStack.Count - 1); ++depthIdx)
        {
            NodeData nodeBelow = editor.Nodes.Pool[depthStack[depthIdx]];

            // Iterate over the rest of the depth stack to find nodes overlapping the pins
            for (int nextDepthIdx = depthIdx + 1; nextDepthIdx < depthStack.Count; ++nextDepthIdx)
            {
                Rect rectAbove = editor.Nodes.Pool[depthStack[nextDepthIdx]].Rect;

                // Iterate over each pin
                for (int idx = 0; idx < nodeBelow.PinIndices.Count; ++idx)
                {
                    int pinIdx = nodeBelow.PinIndices[idx];
                    Vector2 pinPos = editor.Pins.Pool[pinIdx].Pos;

                    if (rectAbove.Contains(pinPos))
                    {
                        occludedPinIndices.Add(pinIdx);
                    }
                }
            }
        }
    }

    /// <summary>The nearest pin within the hover radius that no node covers,
    /// or -1.</summary>
    private static int ResolveHoveredPin(ObjectPool<PinData> pins, List<int> occludedPinIndices)
    {
        NodesContext g = G;
        float smallestDistance = float.MaxValue;
        int pinIdxWithSmallestDistance = -1;

        float hoverRadiusSqr = g.Style.PinHoverRadius * g.Style.PinHoverRadius;

        for (int idx = 0; idx < pins.Pool.Count; ++idx)
        {
            if (!pins.InUse[idx])
            {
                continue;
            }

            if (occludedPinIndices.Contains(idx))
            {
                continue;
            }

            Vector2 pinPos = pins.Pool[idx].Pos;
            float distanceSqr = LengthSqr(pinPos - g.MousePos);

            // TODO: GImNodes->Style.PinHoverRadius needs to be copied into pin data and the pin-local
            // value used here. This is no longer called in BeginAttribute/EndAttribute scope and the
            // detected pin might have a different hover radius than what the user had when calling
            // BeginAttribute/EndAttribute.
            if (distanceSqr < hoverRadiusSqr && distanceSqr < smallestDistance)
            {
                smallestDistance = distanceSqr;
                pinIdxWithSmallestDistance = idx;
            }
        }

        return pinIdxWithSmallestDistance;
    }

    /// <summary>The top node under the mouse by the depth order, or -1.</summary>
    private static int ResolveHoveredNode(List<int> depthStack)
    {
        List<int> overlapping = G.NodeIndicesOverlappingWithMouse;
        if (overlapping.Count == 0)
        {
            return -1;
        }

        if (overlapping.Count == 1)
        {
            return overlapping[0];
        }

        int largestDepthIdx = -1;
        int nodeIdxOnTop = -1;

        for (int i = 0; i < overlapping.Count; ++i)
        {
            int nodeIdx = overlapping[i];
            for (int depthIdx = 0; depthIdx < depthStack.Count; ++depthIdx)
            {
                if (depthStack[depthIdx] == nodeIdx && (depthIdx > largestDepthIdx))
                {
                    largestDepthIdx = depthIdx;
                    nodeIdxOnTop = nodeIdx;
                }
            }
        }

        Check.Assert(nodeIdxOnTop != -1, "a node under the mouse is missing from the depth order");
        return nodeIdxOnTop;
    }

    /// <summary>N1.3: the link the mouse is nearest, or the link on the
    /// hovered pin. No link can be in use until <c>Link</c> is ported, so
    /// none is hovered.</summary>
    private static int ResolveHoveredLink(ObjectPool<LinkData> links, ObjectPool<PinData> pins)
    {
        AssertNoLinks(links);
        return -1;
    }

    /// <summary>The stubs marked N1.3 hold only while no link is in use.</summary>
    private static void AssertNoLinks(ObjectPool<LinkData> links)
    {
        for (int i = 0; i < links.InUse.Count; ++i)
            Check.Assert(!links.InUse[i], "links are not ported yet (plan step N1.3)");
    }

    /// <summary>ImGui's <c>ImLengthSqr</c>, written out: x² + y², each
    /// product rounded, as the C++ computes it.</summary>
    internal static float LengthSqr(Vector2 v) => (v.X * v.X) + (v.Y * v.Y);

    /// <summary>ImGui's <c>ImInvLength</c>: one over the length, or
    /// <paramref name="failValue"/> for a zero vector.</summary>
    internal static float InvLength(Vector2 v, float failValue)
    {
        float d = (v.X * v.X) + (v.Y * v.Y);
        if (d > 0.0f)
            return Rsqrt(d);
        return failValue;
    }

    /// <summary>
    /// ImGui's <c>ImRsqrt</c> for a float as it is built for x64: with
    /// <c>IMGUI_ENABLE_SSE</c> (on wherever <c>_M_X64</c> or <c>__SSE__</c> is
    /// defined) it is <c>_mm_rsqrt_ss</c>, the processor's approximate
    /// reciprocal square root, not <c>1 / sqrtf</c>. The same instruction here
    /// gives the same bits as the native build on the same processor
    /// (<c>NodeEditorOracleTests</c> checks it against imnodes' auto-pan).
    /// </summary>
    internal static float Rsqrt(float x) =>
        System.Runtime.Intrinsics.X86.Sse.IsSupported
            ? System.Runtime.Intrinsics.Vector128.ToScalar(
                System.Runtime.Intrinsics.X86.Sse.ReciprocalSqrtScalar(System.Runtime.Intrinsics.Vector128.CreateScalar(x)))
            : 1.0f / MathF.Sqrt(x);
}
