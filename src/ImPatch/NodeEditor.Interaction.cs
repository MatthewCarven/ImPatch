// Ported from imnodes (commit b2ec254): what a press on the canvas does and
// what the mouse is over, imnodes.cpp "[SECTION] ui state logic". imnodes is
// MIT-licensed, Copyright (c) 2019 Johann Muszynski: see LICENSE-imnodes.md
// beside this file.

using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

namespace ImPatch;

public static partial class NodeEditor
{
    private static Vector2 GetScreenSpacePinCoordinates(Rect nodeRect, Rect attributeRect, AttributeType type)
    {
        Check.Assert(type == AttributeType.Input || type == AttributeType.Output, "a pin is an input or an output");
        ImPatchStyle style = G.Style;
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
    /// child window is hovered or a press begun on the canvas is still being
    /// held. Call with the canvas current.</summary>
    /// <remarks>Not imnodes' rule (plan step N2): imnodes counts the mouse as
    /// the canvas's while its window is hovered or <em>focused</em>. With the
    /// canvas focused, a press on another window lying over it (a tool
    /// window) then reached the canvas beneath as well: it selected, dragged
    /// or detached what lay there, began a box selection, or panned. A press
    /// under way (a node or a link dragged, a box, a pan, an ImGui item held)
    /// counts as before, wherever the canvas's rectangle holds the mouse: a
    /// drag crosses another window without auto-panning, and a link still
    /// drops on a pin beside or beneath one. A held link (plan step W3) is no
    /// press under way: no button is down, so it has the mouse only where
    /// the canvas is hovered, and a press on another window over the canvas
    /// never reaches a pin beneath it.</remarks>
    private static bool MouseInCanvas()
    {
        EditorContext editor = Editor;
        bool canvasHasTheMouse =
            ImGui.IsWindowHovered() ||
            (editor.ClickInteraction.Type != ClickInteractionType.None && !IsHoldingLink(editor));

        return canvasHasTheMouse && G.CanvasRectScreenSpace.Contains(ImGui.GetMousePos());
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

        ImPatchContext g = G;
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

    private static void BeginLinkSelection(EditorContext editor, int linkIdx)
    {
        editor.ClickInteraction.Type = ClickInteractionType.Link;
        // When a link is selected, clear all other selections, and insert the link
        // as the sole selection.
        editor.SelectedNodeIndices.Clear();
        editor.SelectedLinkIndices.Clear();
        editor.SelectedLinkIndices.Add(linkIdx);
    }

    /// <summary>Takes the link off <paramref name="detachPinIdx"/>: a new
    /// link is dragged from its other end, and the link itself is reported
    /// destroyed (<see cref="IsLinkDestroyed"/>).</summary>
    private static void BeginLinkDetach(EditorContext editor, int linkIdx, int detachPinIdx)
    {
        LinkData link = editor.Links.Pool[linkIdx];
        ref ClickInteractionState state = ref editor.ClickInteraction;
        state.Type = ClickInteractionType.LinkCreation;
        state.LinkCreation.EndPinIdx = -1;
        state.LinkCreation.StartPinIdx =
            detachPinIdx == link.StartPinIdx ? link.EndPinIdx : link.StartPinIdx;
        G.DeletedLinkIdx = linkIdx;

        // The dragged link keeps the detached link's bend points (plan step W4),
        // and a branch's junction when its output end stays (W6).
        editor.LinkCreationPoints.Clear();
        editor.LinkCreationPoints.AddRange(CollectionsMarshal.AsSpan(link.Points));
        CarryJunction(editor, link, state.LinkCreation.StartPinIdx);

        // Its swing goes on as it is dragged (plan step W9).
        TakeRopeIntoLinkBeingMade(editor, link);
    }

    private static void BeginLinkCreation(EditorContext editor, int hoveredPinIdx)
    {
        editor.LinkCreationPoints.Clear();
        editor.ClickInteraction.LinkCreation.FromJunction = false;
        editor.ClickInteraction.Type = ClickInteractionType.LinkCreation;
        editor.ClickInteraction.LinkCreation.StartPinIdx = hoveredPinIdx;
        editor.ClickInteraction.LinkCreation.EndPinIdx = -1;
        editor.ClickInteraction.LinkCreation.Type = LinkCreationType.Standard;
        G.UIState |= UIState.LinkStarted;
    }

    /// <summary>A left press on a link: with the detach modifier held it
    /// detaches the link at its nearer end; on a pin it detaches (if the pin
    /// allows a drag to) or starts a new link; elsewhere it selects the
    /// link. <paramref name="pinIdx"/> is the hovered pin, or -1. A loose
    /// link (plan step W5) has only its free end to take off: with loose ends
    /// on, a press on its plug, or on it with the detach modifier held, picks
    /// it up. With the branch modifier held (plan step W6), a press on a link
    /// between two pins, off its pins, begins a branch from it; a branch's
    /// output end, for the detach modifier, is its dot.</summary>
    private static void BeginLinkInteraction(EditorContext editor, int linkIdx, int pinIdx = -1)
    {
        ImPatchContext g = G;
        // Check if we are clicking the link with the modifier pressed.
        // This will in a link detach via clicking.

        bool modifierPressed = ImPatchIO.IsHeld(g.Io.LinkDetachWithModifierClick, ImGui.GetIO());

        if (editor.Links.Pool[linkIdx].EndPinIdx == -1)
        {
            if (g.Io.LooseLinkEnds && (modifierPressed || g.HoveredLooseEnd))
            {
                PickUpLooseEnd(editor, linkIdx);
                return;
            }
            modifierPressed = false;
        }

        if (modifierPressed)
        {
            LinkData link = editor.Links.Pool[linkIdx];
            PinData startPin = editor.Pins.Pool[link.StartPinIdx];
            PinData endPin = editor.Pins.Pool[link.EndPinIdx];
            Vector2 startPos = startPin.Pos, endPos = endPin.Pos;
            if (link.TrunkIdx != -1)
            {
                Vector2 dot = JunctionDot(editor, link, out _);
                if (OutputPinOf(editor, link) == link.StartPinIdx)
                {
                    startPos = dot;
                }
                else
                {
                    endPos = dot;
                }
            }
            Vector2 mousePos = g.MousePos;
            float distToStart = LengthSqr(startPos - mousePos);
            float distToEnd = LengthSqr(endPos - mousePos);
            int closestPinIdx = distToStart < distToEnd ? link.StartPinIdx : link.EndPinIdx;

            editor.ClickInteraction.Type = ClickInteractionType.LinkCreation;
            BeginLinkDetach(editor, linkIdx, closestPinIdx);
            editor.ClickInteraction.LinkCreation.Type = LinkCreationType.FromDetach;
        }
        else
        {
            if (pinIdx != -1)
            {
                AttributeFlags hoveredPinFlags = editor.Pins.Pool[pinIdx].Flags;

                // Check the 'click and drag to detach' case.
                if ((hoveredPinFlags & AttributeFlags.EnableLinkDetachWithDragClick) != 0)
                {
                    BeginLinkDetach(editor, linkIdx, pinIdx);
                    editor.ClickInteraction.LinkCreation.Type = LinkCreationType.FromDetach;
                }
                else
                {
                    BeginLinkCreation(editor, pinIdx);
                }
            }
            // A branch (plan step W6), from the point under the mouse or a
            // new one; a loose link is no trunk.
            else if (g.Io.EditableLinkPoints &&
                     ImPatchIO.IsHeld(g.Io.LinkBranchModifier, ImGui.GetIO()) &&
                     editor.Links.Pool[linkIdx].EndPinIdx != -1 &&
                     OutputPinOf(editor, editor.Links.Pool[linkIdx]) != -1)
            {
                BeginLinkBranch(editor, linkIdx, g.HoveredLinkPointIdx);
            }
            // Bend points (plan step W4): a press on one drags it, and the
            // second press of a double-click on the link adds one.
            else if (g.HoveredLinkPointIdx != -1)
            {
                BeginLinkPointInteraction(editor, linkIdx, g.HoveredLinkPointIdx);
            }
            else if (g.Io.EditableLinkPoints && g.LeftMouseDoubleClicked)
            {
                AddLinkPointAtMouse(editor, linkIdx);
            }
            else
            {
                BeginLinkSelection(editor, linkIdx);
            }
        }
    }

    private static void BeginCanvasInteraction(EditorContext editor)
    {
        ImPatchContext g = G;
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

        // Test for overlap against links

        for (int linkIdx = 0; linkIdx < editor.Links.Pool.Count; ++linkIdx)
        {
            if (editor.Links.InUse[linkIdx])
            {
                LinkData link = editor.Links.Pool[linkIdx];

                // A loose link (plan step W5): its curve or its plug.
                if (link.EndPinIdx == -1)
                {
                    if (RectangleOverlapsLooseLink(editor, link, boxRect))
                    {
                        editor.SelectedLinkIndices.Add(linkIdx);
                    }
                    continue;
                }

                PinData pinStart = editor.Pins.Pool[link.StartPinIdx];
                PinData pinEnd = editor.Pins.Pool[link.EndPinIdx];
                Rect nodeStartRect = editor.Nodes.Pool[pinStart.ParentNodeIdx].Rect;
                Rect nodeEndRect = editor.Nodes.Pool[pinEnd.ParentNodeIdx].Rect;

                Vector2 start = GetScreenSpacePinCoordinates(nodeStartRect, pinStart.AttributeRect, pinStart.Type);
                Vector2 end = GetScreenSpacePinCoordinates(nodeEndRect, pinEnd.AttributeRect, pinEnd.Type);

                // Test (a link with bend points piece by piece, plan step W4,
                // and a branch from its dot, W6)
                bool overlaps;
                if (TakesAPath(link))
                {
                    Span<Vector2> knots = LinkKnots(editor, start, end, pinStart.Type, link.Points);
                    Vector2 startWay = HangFromJunction(editor, link, knots);
                    overlaps = RectangleOverlapsLinkPath(boxRect, knots, startWay, HangOf(link));
                }
                else
                {
                    overlaps = RectangleOverlapsLink(boxRect, start, end, pinStart.Type, HangOf(link));
                }
                if (overlaps)
                {
                    editor.SelectedLinkIndices.Add(linkIdx);
                }
            }
        }
    }

    private static void TranslateSelectedNodes(EditorContext editor)
    {
        ImPatchContext g = G;
        if (g.LeftMouseDragging)
        {
            // If we have grid snap enabled, don't start moving nodes until we've moved the mouse
            // slightly
            bool shouldTranslate = (g.Style.Flags & ImPatchStyleFlags.GridSnapping) != 0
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
                    Vector2 newOrigin = origin + nodeRel + editor.AutoPanningDelta;
                    node.TranslatedBy = newOrigin - node.Origin;
                    node.Origin = newOrigin;
                }
            }

            // The bend points of links between moved nodes go with them
            // (plan step W4), and the loose links of a moved node (W5).
            if (shouldTranslate && (g.Io.EditableLinkPoints || g.Io.LooseLinkEnds))
            {
                TranslateLinkPointsWithNodes(editor);
            }
        }
    }

    /// <summary>imnodes' <c>LinkPredicate</c>: whether two links join the
    /// same two pins, in either direction.</summary>
    private static bool LinkPredicate(int lhsStart, int lhsEnd, int rhsStart, int rhsEnd)
    {
        // Do a unique compare by sorting the pins' addresses.
        // This catches duplicate links, whether they are in the
        // same direction or not.
        // Sorting by pin index should have the uniqueness guarantees as sorting
        // by id -- each unique id will get one slot in the link pool array.

        if (lhsStart > lhsEnd)
        {
            (lhsStart, lhsEnd) = (lhsEnd, lhsStart);
        }

        if (rhsStart > rhsEnd)
        {
            (rhsStart, rhsEnd) = (rhsEnd, rhsStart);
        }

        return lhsStart == rhsStart && lhsEnd == rhsEnd;
    }

    /// <summary>The link in use that already joins the two pins, or -1.</summary>
    private static int FindDuplicateLink(EditorContext editor, int startPinIdx, int endPinIdx)
    {
        for (int linkIdx = 0; linkIdx < editor.Links.Pool.Count; ++linkIdx)
        {
            LinkData link = editor.Links.Pool[linkIdx];
            if (LinkPredicate(startPinIdx, endPinIdx, link.StartPinIdx, link.EndPinIdx) && editor.Links.InUse[linkIdx])
            {
                return linkIdx;
            }
        }

        return -1;
    }

    /// <summary>Whether the dragged link snaps to the hovered pin: one on
    /// another node, of the other kind, and not already joined to the start
    /// (unless by the link this drag made on snapping).</summary>
    private static bool ShouldLinkSnapToPin(EditorContext editor, PinData startPin, int hoveredPinIdx, int duplicateLink)
    {
        PinData endPin = editor.Pins.Pool[hoveredPinIdx];

        // The end pin must be in a different node
        if (startPin.ParentNodeIdx == endPin.ParentNodeIdx)
        {
            return false;
        }

        // The end pin must be of a different type
        if (startPin.Type == endPin.Type)
        {
            return false;
        }

        // The link to be created must not be a duplicate, unless it is the link which was created on
        // snap. In that case we want to snap, since we want it to appear visually as if the created
        // link remains snapped to the pin.
        if (duplicateLink != -1 && !(duplicateLink == G.SnapLinkIdx))
        {
            return false;
        }

        return true;
    }

    private static void ClickInteractionUpdate(EditorContext editor)
    {
        ImPatchContext g = G;
        // A held link whose pin was not submitted this frame (its node was
        // deleted, say) is let go before its slot is freed (plan step W3).
        if (editor.ClickInteraction.LinkCreation.Held &&
            !editor.Pins.InUse[editor.ClickInteraction.LinkCreation.StartPinIdx])
        {
            LetGoOfHeldLink(editor, waitForRelease: false);
        }

        switch (editor.ClickInteraction.Type)
        {
            case ClickInteractionType.BoxSelection:
            {
                editor.ClickInteraction.BoxSelectorRect.Max = ScreenSpaceToGridSpace(editor, g.MousePos);

                Rect boxRect = editor.ClickInteraction.BoxSelectorRect;
                boxRect.Min = GridSpaceToScreenSpace(editor, boxRect.Min);
                boxRect.Max = GridSpaceToScreenSpace(editor, boxRect.Max);

                BoxSelectorUpdateSelection(editor, boxRect);

                uint boxSelectorColor = g.Style.Colors[(int)ImPatchCol.BoxSelector];
                uint boxSelectorOutline = g.Style.Colors[(int)ImPatchCol.BoxSelectorOutline];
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
            case ClickInteractionType.LinkPoint:
                UpdateLinkPointDrag(editor);
                break;
            case ClickInteractionType.LinkCreation:
            {
                PinData startPin = editor.Pins.Pool[editor.ClickInteraction.LinkCreation.StartPinIdx];

                int maybeDuplicateLinkIdx =
                    g.HoveredPinIdx != -1
                        ? FindDuplicateLink(editor, editor.ClickInteraction.LinkCreation.StartPinIdx, g.HoveredPinIdx)
                        : -1;

                bool shouldSnap =
                    g.HoveredPinIdx != -1 &&
                    ShouldLinkSnapToPin(editor, startPin, g.HoveredPinIdx, maybeDuplicateLinkIdx);

                // If we created on snap and the hovered pin is empty or changed, then we need signal that
                // the link's state has changed.
                bool snappingPinChanged =
                    editor.ClickInteraction.LinkCreation.EndPinIdx != -1 &&
                    !(g.HoveredPinIdx == editor.ClickInteraction.LinkCreation.EndPinIdx);

                // Detach the link that was created by this link event if it's no longer in snap range
                if (snappingPinChanged && g.SnapLinkIdx != -1)
                {
                    BeginLinkDetach(editor, g.SnapLinkIdx, editor.ClickInteraction.LinkCreation.EndPinIdx);
                }

                // If we are within the hover radius of a receiving pin, snap the link
                // endpoint to it
                Vector2 endPos = shouldSnap
                    ? GetScreenSpacePinCoordinates(editor, editor.Pins.Pool[g.HoveredPinIdx])
                    : g.MousePos;
                DrawLinkBeingMade(editor, startPin, endPos);

                bool linkCreationOnSnap =
                    g.HoveredPinIdx != -1 &&
                    (editor.Pins.Pool[g.HoveredPinIdx].Flags & AttributeFlags.EnableLinkCreationOnSnap) != 0;

                if (!shouldSnap)
                {
                    editor.ClickInteraction.LinkCreation.EndPinIdx = -1;
                }

                // A held link is made by a press, not a release (plan step W3).
                if (editor.ClickInteraction.LinkCreation.Held)
                {
                    UpdateHeldLink(editor, shouldSnap && maybeDuplicateLinkIdx == -1);
                    break;
                }

                // With loose ends on (plan step W5): Escape or a right press
                // lets go of a dragged link as of a held one, and a click that
                // detached a link holds its end rather than plugging it
                // straight back.
                if (g.Io.LooseLinkEnds)
                {
                    if (LetsGoOfALink())
                    {
                        g.UIState |= UIState.LinkDropped;
                        editor.ClickInteraction.Type = ClickInteractionType.WaitForRelease;
                        break;
                    }

                    if (g.LeftMouseReleased &&
                        editor.ClickInteraction.LinkCreation.Type == LinkCreationType.FromDetach &&
                        IsClickToHold())
                    {
                        editor.ClickInteraction.LinkCreation.Held = true;
                        break;
                    }
                }

                bool createLink = shouldSnap && (g.LeftMouseReleased || linkCreationOnSnap);

                if (createLink && maybeDuplicateLinkIdx == -1)
                {
                    // Avoid send OnLinkCreated() events every frame if the snap link is not saved
                    // (only applies for EnableLinkCreationOnSnap)
                    if (!g.LeftMouseReleased &&
                        editor.ClickInteraction.LinkCreation.EndPinIdx == g.HoveredPinIdx)
                    {
                        break;
                    }

                    g.UIState |= UIState.LinkCreated;
                    editor.ClickInteraction.LinkCreation.EndPinIdx = g.HoveredPinIdx;
                    AddTheBranchPoint(editor);
                    HandOverLinkBeingMade(editor, editor.ClickInteraction.LinkCreation.StartPinIdx, g.HoveredPinIdx);
                }

                if (g.LeftMouseReleased)
                {
                    // A click on the pin, not a drag: the link is held
                    // (plan step W3).
                    if (!createLink && ShouldHoldLink(editor))
                    {
                        editor.ClickInteraction.LinkCreation.Held = true;
                        break;
                    }

                    editor.ClickInteraction.Type = ClickInteractionType.None;
                    if (!createLink)
                    {
                        // On free canvas, left loose (plan step W5).
                        if (g.Io.LooseLinkEnds && OverFreeCanvas())
                        {
                            LeaveLinkLoose(editor);
                        }
                        else
                        {
                            g.UIState |= UIState.LinkDropped;
                        }
                    }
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
                    // Back to the held link, if the pan began while one was
                    // held (plan step W3).
                    editor.ClickInteraction.Type = editor.ClickInteraction.LinkCreation.Held
                        ? ClickInteractionType.LinkCreation
                        : ClickInteractionType.None;
                }

                if (editor.ClickInteraction.LinkCreation.Held)
                {
                    DrawLinkBeingMade(editor, editor.Pins.Pool[editor.ClickInteraction.LinkCreation.StartPinIdx], g.MousePos);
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
            case ClickInteractionType.WaitForRelease:
            {
                if (!ImGui.IsMouseDown(ImGuiMouseButton.Left) && !ImGui.IsMouseDown(ImGuiMouseButton.Right))
                {
                    editor.ClickInteraction.Type = ClickInteractionType.None;
                }
            }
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
        ImPatchContext g = G;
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

    /// <summary>The hovered link, or -1: with a pin hovered, the first link
    /// on that pin; otherwise the nearest link within the hover
    /// distance.</summary>
    private static int ResolveHoveredLink(ObjectPool<LinkData> links, ObjectPool<PinData> pins)
    {
        ImPatchContext g = G;
        float smallestDistance = float.MaxValue;
        int linkIdxWithSmallestDistance = -1;

        // There are two ways a link can be detected as "hovered".
        // 1. The link is within hover distance to the mouse. The closest such link is selected as being
        // hovered over.
        // 2. If the link is connected to the currently hovered pin.
        //
        // The latter is a requirement for link detaching with drag click to work, as both a link and
        // pin are required to be hovered over for the feature to work.

        for (int idx = 0; idx < links.Pool.Count; ++idx)
        {
            if (!links.InUse[idx])
            {
                continue;
            }

            LinkData link = links.Pool[idx];

            // A loose link (plan step W5) is hovered along its curve, never
            // by its pin: it has no end to take off there.
            if (link.EndPinIdx == -1)
            {
                if (g.HoveredPinIdx != -1)
                {
                    continue;
                }
                Span<Vector2> looseKnots = KnotsOf(Editor, link, out Vector2 looseWay);
                float looseDistance = GetDistanceToLinkPath(looseKnots, looseWay, HangOf(link), g.MousePos);
                if (looseDistance < g.Style.LinkHoverDistance && looseDistance < smallestDistance)
                {
                    smallestDistance = looseDistance;
                    linkIdxWithSmallestDistance = idx;
                }
                continue;
            }

            PinData startPin = pins.Pool[link.StartPinIdx];
            PinData endPin = pins.Pool[link.EndPinIdx];

            // If there is a hovered pin links can only be considered hovered if they use that pin
            // (but a branch, plan step W6, is not hovered by the output pin it doesn't reach)
            if (g.HoveredPinIdx != -1)
            {
                if ((g.HoveredPinIdx == link.StartPinIdx || g.HoveredPinIdx == link.EndPinIdx) &&
                    (link.TrunkIdx == -1 || g.HoveredPinIdx != OutputPinOf(Editor, link)))
                {
                    return idx;
                }
                continue;
            }

            // A link with bend points is tested piece by piece (plan step W4),
            // and a branch from its dot (W6).
            if (TakesAPath(link))
            {
                Span<Vector2> knots = LinkKnots(Editor, startPin.Pos, endPin.Pos, startPin.Type, link.Points);
                Vector2 startWay = HangFromJunction(Editor, link, knots);
                float pathDistance = GetDistanceToLinkPath(knots, startWay, HangOf(link), g.MousePos);
                if (pathDistance < g.Style.LinkHoverDistance && pathDistance < smallestDistance)
                {
                    smallestDistance = pathDistance;
                    linkIdxWithSmallestDistance = idx;
                }
                continue;
            }

            // TODO: the calculated CubicBeziers could be cached since we generate them again when
            // rendering the links

            CubicBezier cubicBezier = GetCubicBezier(
                startPin.Pos, endPin.Pos, startPin.Type, g.Style.LinkLineSegmentsPerLength, HangOf(link));

            // The distance test
            {
                Rect linkRect = GetContainingRectForCubicBezier(cubicBezier);

                // First, do a simple bounding box test against the box containing the link
                // to see whether calculating the distance to the link is worth doing.
                if (linkRect.Contains(g.MousePos))
                {
                    float distance = GetDistanceToCubicBezier(g.MousePos, cubicBezier, cubicBezier.NumSegments);

                    // TODO: GImNodes->Style.LinkHoverDistance could be also copied into ImLinkData,
                    // since we're not calling this function in the same scope as ImNodes::Link(). The
                    // rendered/detected link might have a different hover distance than what the user
                    // had specified when calling Link()
                    if (distance < g.Style.LinkHoverDistance && distance < smallestDistance)
                    {
                        smallestDistance = distance;
                        linkIdxWithSmallestDistance = idx;
                    }
                }
            }
        }

        return linkIdxWithSmallestDistance;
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
