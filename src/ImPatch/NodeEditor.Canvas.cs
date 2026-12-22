// Ported from imnodes (commit b2ec254): the canvas, node and attribute API,
// imnodes.cpp "[SECTION] API implementation" (BeginNodeEditor to
// EndStaticAttribute). imnodes is MIT-licensed, Copyright (c) 2019 Johann
// Muszynski: see LICENSE-imnodes.md beside this file.

using System.Numerics;
using Hexa.NET.ImGui;

namespace ImPatch;

public static unsafe partial class NodeEditor
{
    // [SECTION] the canvas

    /// <summary>
    /// Begins the canvas: an ImGui child window filling the space left in the
    /// current window, with the grid drawn and this frame's mouse state read.
    /// Submit nodes between this and <see cref="EndNodeEditor"/>.
    /// </summary>
    /// <remarks>As in imnodes, it pushes ImGui's frame padding to (1, 1) and
    /// window padding to (0, 0) until <see cref="EndNodeEditor"/>, so ImGui
    /// windows begun inside the canvas get no padding.</remarks>
    public static void BeginNodeEditor()
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.None, "BeginNodeEditor inside another BeginNodeEditor");
        g.CurrentScope = Scope.Editor;

        // Reset state from previous pass

        EditorContext editor = Editor;
        editor.AutoPanningDelta = new Vector2(0, 0);
        editor.GridContentBounds = new Rect(float.MaxValue, float.MaxValue, -float.MaxValue, -float.MaxValue);
        editor.MiniMapEnabled = false;
        ObjectPools.Reset(editor.Nodes);
        ObjectPools.Reset(editor.Pins);
        ObjectPools.Reset(editor.Links);

        g.HoveredNodeIdx = -1;
        g.HoveredLinkIdx = -1;
        g.HoveredPinIdx = -1;
        g.DeletedLinkIdx = -1;
        g.SnapLinkIdx = -1;
        g.MiniMapWindowHovered = false;
        g.HoveredLinkPointIdx = -1;
        g.HoveredLooseEnd = false;
        g.LinkPointEdits.Clear();
        g.NextLinkLabel = null;
        g.NextPinLabel = null;

        g.NodeIndicesOverlappingWithMouse.Clear();

        g.UIState = UIState.None;

        ImGuiIOPtr io = ImGui.GetIO();
        g.MousePos = io.MousePos;
        g.LeftMouseClicked = ImGui.IsMouseClicked(ImGuiMouseButton.Left);
        g.LeftMouseDoubleClicked = ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);
        g.LeftMouseReleased = ImGui.IsMouseReleased(ImGuiMouseButton.Left);
        g.LeftMouseDragging = ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0.0f);
        g.AltMouseClicked =
            (ImPatchIO.IsHeld(g.Io.EmulateThreeButtonMouse, io) && g.LeftMouseClicked) ||
            ImGui.IsMouseClicked(g.Io.AltMouseButton);
        g.AltMouseDragging =
            (g.LeftMouseDragging && ImPatchIO.IsHeld(g.Io.EmulateThreeButtonMouse, io)) ||
            ImGui.IsMouseDragging(g.Io.AltMouseButton, 0.0f);
        g.AltMouseScrollDelta = io.MouseWheel;
        g.MultipleSelectModifier =
            g.Io.MultipleSelectModifier != ModifierKey.None
                ? ImPatchIO.IsHeld(g.Io.MultipleSelectModifier, io)
                : io.KeyCtrl;

        g.ActiveAttribute = false;

        ImGui.BeginGroup();
        {
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(1f, 1f));
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(0f, 0f));
            ImGui.PushStyleColor(ImGuiCol.ChildBg, g.Style.Colors[(int)ImPatchCol.GridBackground]);
            // imnodes' BeginChild(id, size, true, flags): the bool is the
            // border. imnodes ignores what it returns; here false (ImGui lays
            // nothing out in the canvas this frame) keeps the links' ropes
            // still (not in imnodes).
            fixed (byte* id = "scrolling_region"u8)
            {
                g.CanvasSkipped = !ImGui.BeginChild(
                    id,
                    new Vector2(0f, 0f),
                    ImGuiChildFlags.Borders,
                    ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoMove |
                        ImGuiWindowFlags.NoScrollWithMouse);
            }
            g.CanvasOriginScreenSpace = ImGui.GetCursorScreenPos();

            // NOTE: we have to fetch the canvas draw list *after* we call
            // BeginChild(), otherwise the ImGui UI elements are going to be
            // rendered into the parent window draw list.
            DrawListSet(ImGui.GetWindowDrawList());

            {
                Vector2 canvasSize = ImGui.GetWindowSize();
                g.CanvasRectScreenSpace = new Rect(
                    EditorSpaceToScreenSpace(new Vector2(0f, 0f)), EditorSpaceToScreenSpace(canvasSize));

                if ((g.Style.Flags & ImPatchStyleFlags.GridLines) != 0)
                {
                    DrawGrid(editor, canvasSize);
                }
            }

            // With a link held, no node's control takes the mouse (plan
            // step W3, NodeEditor.HeldLink.cs).
            HoldTheMouseForTheHeldLink(editor);
        }
    }

    /// <summary>
    /// Ends the canvas: works out what the mouse is over, draws the nodes and
    /// pins, handles this frame's press, drag and pan, stacks the nodes in
    /// depth order and ends the child window. The queries
    /// (<see cref="IsNodeHovered"/> and the rest) read what this found.
    /// </summary>
    public static void EndNodeEditor()
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.Editor, "EndNodeEditor without BeginNodeEditor (or inside a node)");
        g.CurrentScope = Scope.None;

        EditorContext editor = Editor;

        bool noGridContent = editor.GridContentBounds.IsInverted();
        if (noGridContent)
        {
            editor.GridContentBounds = ScreenSpaceToGridSpace(editor, g.CanvasRectScreenSpace);
        }

        // Every link is submitted: which branches hang from which links (plan step W6).
        ResolveJunctions(editor);

        // Detect ImGui interaction first, because it blocks interaction with the rest of the UI
        // (but a press with a link held ends the link, whatever it lands on: plan step W3)

        if (g.LeftMouseClicked && ImGui.IsAnyItemActive() && !editor.ClickInteraction.LinkCreation.Held)
        {
            editor.ClickInteraction.Type = ClickInteractionType.ImGuiItem;
        }

        // Detect which UI element is being hovered over. Detection is done in a hierarchical fashion,
        // because a UI element being hovered excludes any other as being hovered over.

        // Don't do hovering detection for nodes/links/pins when interacting with the mini-map, since
        // its an *overlay* with its own interaction behavior and must have precedence during mouse
        // interaction.

        if ((editor.ClickInteraction.Type == ClickInteractionType.None ||
             editor.ClickInteraction.Type == ClickInteractionType.LinkCreation) &&
            MouseInCanvas() && !IsMiniMapHovered())
        {
            // Pins needs some special care. We need to check the depth stack to see which pins are
            // being occluded by other nodes.
            ResolveOccludedPins(editor, g.OccludedPinIndices);

            g.HoveredPinIdx = ResolveHoveredPin(editor.Pins, g.OccludedPinIndices);

            if (g.HoveredPinIdx == -1)
            {
                // Resolve which node is actually on top and being hovered using the depth stack.
                g.HoveredNodeIdx = ResolveHoveredNode(editor.NodeDepthOrder);
            }

            // We don't check for hovered pins here, because if we want to detach a link by clicking and
            // dragging, we need to have both a link and pin hovered.
            if (g.HoveredNodeIdx == -1)
            {
                // A bend point takes the mouse before any link's curve, but
                // not from a pin (plan step W4).
                if (g.HoveredPinIdx == -1)
                {
                    g.HoveredLinkIdx = ResolveHoveredLinkPoint(editor, out g.HoveredLinkPointIdx);
                }

                if (g.HoveredLinkIdx == -1)
                {
                    g.HoveredLinkIdx = ResolveHoveredLink(editor.Links, editor.Pins);
                }
            }
        }

        for (int nodeIdx = 0; nodeIdx < editor.Nodes.Pool.Count; ++nodeIdx)
        {
            if (editor.Nodes.InUse[nodeIdx])
            {
                DrawListActivateNodeBackground(nodeIdx);
                DrawNode(editor, nodeIdx);
            }
        }

        // The pins stand where they are drawn this frame: the links' ropes
        // take a step (plan step W9) before the links are drawn. Not on a
        // frame ImGui skips, whose pins all measure at their nodes' corners:
        // nothing has moved.
        if (!g.CanvasSkipped)
        {
            StepLinkSwing(editor);
        }

        // In order to render the links underneath the nodes, we want to first select the bottom draw
        // channel.
        g.CanvasDrawList.ChannelsSetCurrent(0);

        for (int linkIdx = 0; linkIdx < editor.Links.Pool.Count; ++linkIdx)
        {
            if (editor.Links.InUse[linkIdx])
            {
                DrawLink(editor, linkIdx);
            }
        }

        // The links' labels, over the links (plan step W7), and the dots
        // branches hang from over both (plan step W6).
        DrawLinkLabels(editor);
        DrawJunctionDots(editor);

        // Render the click interaction UI elements (partial links, box selector) on top of everything
        // else.

        DrawListAppendClickInteractionChannel();
        DrawListActivateClickInteractionChannel();

        if (IsMiniMapActive())
        {
            CalcMiniMapLayout();
            MiniMapUpdate();
        }

        // Handle node graph interaction

        if (!IsMiniMapHovered())
        {
            // With a link held, a press begins nothing but a pan (plan step
            // W3): the held link takes every other press.
            if (IsHoldingLink(editor))
            {
                if (g.AltMouseClicked && MouseInCanvas())
                {
                    editor.ClickInteraction.Type = ClickInteractionType.Panning;
                }
            }

            else if (g.LeftMouseClicked && g.HoveredLinkIdx != -1)
            {
                BeginLinkInteraction(editor, g.HoveredLinkIdx, g.HoveredPinIdx);
            }

            else if (g.LeftMouseClicked && g.HoveredPinIdx != -1)
            {
                BeginLinkCreation(editor, g.HoveredPinIdx);
            }

            else if (g.LeftMouseClicked && g.HoveredNodeIdx != -1)
            {
                BeginNodeSelection(editor, g.HoveredNodeIdx);
            }

            else if (
                g.LeftMouseClicked || g.LeftMouseReleased ||
                g.AltMouseClicked || g.AltMouseScrollDelta != 0f)
            {
                BeginCanvasInteraction(editor);
            }

            // Not for a held link (plan step W3): no button is down, so the
            // mouse may leave the canvas without meaning to pan it. A bend
            // point dragged pans, as a node does (plan step W4).
            bool shouldAutoPan =
                editor.ClickInteraction.Type == ClickInteractionType.BoxSelection ||
                (editor.ClickInteraction.Type == ClickInteractionType.LinkCreation && !IsHoldingLink(editor)) ||
                editor.ClickInteraction.Type == ClickInteractionType.Node ||
                editor.ClickInteraction.Type == ClickInteractionType.LinkPoint;
            if (shouldAutoPan && !MouseInCanvas())
            {
                Vector2 mouse = ImGui.GetMousePos();
                Vector2 center = g.CanvasRectScreenSpace.GetCenter();
                Vector2 direction = center - mouse;
                direction = direction * InvLength(direction, 0.0f);

                editor.AutoPanningDelta =
                    direction * ImGui.GetIO().DeltaTime * g.Io.AutoPanningSpeed;
                editor.Panning += editor.AutoPanningDelta;
            }
        }
        ClickInteractionUpdate(editor);

        // At this point, draw commands have been issued for all nodes (and pins). Update the node pool
        // to detect unused node slots and remove those indices from the depth stack before sorting the
        // node draw commands by depth.
        ObjectPools.UpdateNodes(editor);
        ObjectPools.Update(editor.Pins);

        DrawListSortChannelsByDepth(editor.NodeDepthOrder);

        // After the links have been rendered, the link pool can be updated as well.
        ObjectPools.Update(editor.Links);

        // Finally, merge the draw channels
        g.CanvasDrawList.ChannelsMerge();

        // The ropes took this frame's carry, settle or shake; a frame ImGui
        // skipped leaves them for the next.
        if (!g.CanvasSkipped)
        {
            editor.SwingCarried = false;
            editor.SwingSettled = false;
            editor.SwingShaken = false;
        }

        // pop style
        ImGui.EndChild();      // end scrolling region
        ImGui.PopStyleColor(); // pop child window background color
        ImGui.PopStyleVar();   // pop window padding
        ImGui.PopStyleVar();   // pop frame padding
        ImGui.EndGroup();
    }

    /// <summary>Whether the mouse is over the canvas (and the canvas is
    /// hovered, or a press begun on it is still held: not imnodes' rule, see
    /// <c>MouseInCanvas</c>). Call between <see cref="BeginNodeEditor"/> and
    /// <see cref="EndNodeEditor"/>, as imnodes' <c>IsEditorHovered</c> needs
    /// the canvas window current.</summary>
    public static bool IsEditorHovered() => MouseInCanvas();

    // [SECTION] nodes

    /// <summary>
    /// Begins a node: its ImGui content follows, from its title bar's origin,
    /// until <see cref="EndNode"/>. The node is made the first time its id is
    /// seen, on top of the others, and is forgotten after a frame that doesn't
    /// submit it.
    /// </summary>
    public static void BeginNode(int nodeId)
    {
        ImPatchContext g = G;
        // Remember to call BeginNodeEditor before calling BeginNode
        Check.Assert(g.CurrentScope == Scope.Editor, "BeginNode outside BeginNodeEditor (or inside another node)");
        g.CurrentScope = Scope.Node;

        EditorContext editor = Editor;

        int nodeIdx = ObjectPools.FindOrCreateNodeIndex(editor, nodeId);
        g.CurrentNodeIdx = nodeIdx;

        NodeData node = editor.Nodes.Pool[nodeIdx];
        uint[] colors = g.Style.Colors;
        node.ColorStyle.Background = colors[(int)ImPatchCol.NodeBackground];
        node.ColorStyle.BackgroundHovered = colors[(int)ImPatchCol.NodeBackgroundHovered];
        node.ColorStyle.BackgroundSelected = colors[(int)ImPatchCol.NodeBackgroundSelected];
        node.ColorStyle.Outline = colors[(int)ImPatchCol.NodeOutline];
        node.ColorStyle.Titlebar = colors[(int)ImPatchCol.TitleBar];
        node.ColorStyle.TitlebarHovered = colors[(int)ImPatchCol.TitleBarHovered];
        node.ColorStyle.TitlebarSelected = colors[(int)ImPatchCol.TitleBarSelected];
        node.LayoutStyle.CornerRounding = g.Style.NodeCornerRounding;
        node.LayoutStyle.Padding = g.Style.NodePadding;
        node.LayoutStyle.BorderThickness = g.Style.NodeBorderThickness;

        // ImGui::SetCursorPos sets the cursor position, local to the current widget
        // (in this case, the child object started in BeginNodeEditor). Use
        // ImGui::SetCursorScreenPos to set the screen space coordinates directly.
        ImGui.SetCursorPos(GridSpaceToEditorSpace(editor, GetNodeTitleBarOrigin(node)));

        DrawListAddNode(nodeIdx);
        DrawListActivateCurrentNodeForeground();

        ImGui.PushID(node.Id);
        ImGui.BeginGroup();
    }

    /// <summary>Ends the node: its rectangle is its content's, padded. Where
    /// it lies over a node below, it holds the mouse against that node's
    /// controls (<see cref="GetNodeSubmissionOrder"/>; not in imnodes).</summary>
    public static void EndNode()
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.Node, "EndNode without BeginNode (or inside an attribute)");
        g.CurrentScope = Scope.Editor;

        EditorContext editor = Editor;

        // The node's rectangle depends on the ImGui UI group size.
        ImGui.EndGroup();

        NodeData node = editor.Nodes.Pool[g.CurrentNodeIdx];
        node.Rect = GetItemRect();
        node.Rect.Expand(node.LayoutStyle.Padding);

        editor.GridContentBounds.Add(node.Origin);
        editor.GridContentBounds.Add(node.Origin + node.Rect.GetSize());

        if (node.Rect.Contains(g.MousePos))
        {
            g.NodeIndicesOverlappingWithMouse.Add(g.CurrentNodeIdx);
        }

        // imnodes pops the node's ID scope straight after its group; here
        // the hold comes first, its id in that scope.
        HoldTheMouseOverNodesBelow(editor, g.CurrentNodeIdx);
        ImGui.PopID();
    }

    /// <summary>Begins the node's title bar. Call first in a node.</summary>
    public static void BeginNodeTitleBar()
    {
        Check.Assert(G.CurrentScope == Scope.Node, "BeginNodeTitleBar outside a node");
        ImGui.BeginGroup();
    }

    /// <summary>Ends the title bar: the node's content continues below it.</summary>
    public static void EndNodeTitleBar()
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.Node, "EndNodeTitleBar outside a node");
        ImGui.EndGroup();

        EditorContext editor = Editor;
        NodeData node = editor.Nodes.Pool[g.CurrentNodeIdx];
        node.TitleBarContentRect = GetItemRect();

        Rect titleRect = GetNodeTitleRect(node);
        fixed (byte* titleBar = "title_bar"u8)
        {
            ImGuiP.ItemAdd(new ImRect(titleRect.Min, titleRect.Max), ImGui.GetID(titleBar));
        }

        ImGui.SetCursorPos(GridSpaceToEditorSpace(editor, GetNodeContentOrigin(node)));
    }

    // [SECTION] attributes

    /// <summary>Begins an input attribute: its pin sits on the node's left
    /// edge, level with the middle of its content.</summary>
    public static void BeginInputAttribute(int id, PinShape shape = PinShape.CircleFilled) =>
        BeginPinAttribute(id, AttributeType.Input, shape, G.CurrentNodeIdx);

    /// <summary>Ends the attribute <see cref="BeginInputAttribute"/> began.</summary>
    public static void EndInputAttribute() => EndPinAttribute();

    /// <summary>Begins an output attribute: its pin sits on the node's right
    /// edge, level with the middle of its content.</summary>
    public static void BeginOutputAttribute(int id, PinShape shape = PinShape.CircleFilled) =>
        BeginPinAttribute(id, AttributeType.Output, shape, G.CurrentNodeIdx);

    /// <summary>Ends the attribute <see cref="BeginOutputAttribute"/> began.</summary>
    public static void EndOutputAttribute() => EndPinAttribute();

    /// <summary>Begins an attribute with no pin.</summary>
    public static void BeginStaticAttribute(int id)
    {
        ImPatchContext g = G;
        // Make sure to call BeginNode() before calling BeginAttribute()
        Check.Assert(g.CurrentScope == Scope.Node, "an attribute outside a node (or inside another attribute)");
        g.CurrentScope = Scope.Attribute;

        g.CurrentAttributeId = id;

        ImGui.BeginGroup();
        ImGui.PushID(id);
    }

    /// <summary>Ends the attribute <see cref="BeginStaticAttribute"/> began.</summary>
    public static void EndStaticAttribute()
    {
        ImPatchContext g = G;
        // Make sure to call BeginNode() before calling BeginAttribute()
        Check.Assert(g.CurrentScope == Scope.Attribute, "EndStaticAttribute without BeginStaticAttribute");
        g.CurrentScope = Scope.Node;

        ImGui.PopID();
        ImGui.EndGroup();

        if (ImGui.IsItemActive())
        {
            g.ActiveAttribute = true;
            g.ActiveAttributeId = g.CurrentAttributeId;
        }
    }

    private static void BeginPinAttribute(int id, AttributeType type, PinShape shape, int nodeIdx)
    {
        ImPatchContext g = G;
        // Make sure to call BeginNode() before calling
        // BeginAttribute()
        Check.Assert(g.CurrentScope == Scope.Node, "an attribute outside a node (or inside another attribute)");
        g.CurrentScope = Scope.Attribute;

        ImGui.BeginGroup();
        ImGui.PushID(id);

        EditorContext editor = Editor;

        g.CurrentAttributeId = id;

        int pinIdx = ObjectPools.FindOrCreateIndex(editor.Pins, id);
        g.CurrentPinIdx = pinIdx;
        PinData pin = editor.Pins.Pool[pinIdx];
        pin.Id = id;
        pin.ParentNodeIdx = nodeIdx;
        pin.Type = type;
        pin.Shape = shape;
        pin.Flags = g.CurrentAttributeFlags;
        pin.ColorStyle.Background = g.Style.Colors[(int)ImPatchCol.Pin];
        pin.ColorStyle.Hovered = g.Style.Colors[(int)ImPatchCol.PinHovered];
        TakePinLabel(pin);
    }

    private static void EndPinAttribute()
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.Attribute, "the end of an attribute that wasn't begun");
        g.CurrentScope = Scope.Node;

        ImGui.PopID();
        ImGui.EndGroup();

        if (ImGui.IsItemActive())
        {
            g.ActiveAttribute = true;
            g.ActiveAttributeId = g.CurrentAttributeId;
        }

        EditorContext editor = Editor;
        PinData pin = editor.Pins.Pool[g.CurrentPinIdx];
        NodeData node = editor.Nodes.Pool[g.CurrentNodeIdx];
        pin.AttributeRect = GetItemRect();
        node.PinIndices.Add(g.CurrentPinIdx);
    }

    // [SECTION] links

    /// <summary>
    /// Submits a link from one attribute's pin to another's, drawn under the
    /// nodes in the current link colours, thickness and outline. Call between
    /// the nodes and <see cref="EndNodeEditor"/>, every frame the link should
    /// exist: the app keeps its links, and a link not submitted is forgotten.
    /// </summary>
    /// <remarks>The link takes <see cref="ImPatchStyle.LinkThickness"/>,
    /// <see cref="ImPatchStyle.LinkOutlineThickness"/> and its three outline
    /// colours (<see cref="ImPatchCol.LinkOutline"/>,
    /// <see cref="ImPatchCol.LinkOutlineHovered"/>,
    /// <see cref="ImPatchCol.LinkOutlineSelected"/>) as they are now, as it
    /// takes its colours, so a <see cref="PushStyleVar(ImPatchStyleVar, float)"/>
    /// around this call styles this link alone. An app that gives a link an
    /// outline of its own pushes all three outline colours (the same one
    /// three times for one outline in every state). imnodes read the
    /// thickness when the editor ended, for every link at once, and had no
    /// outline.</remarks>
    public static void Link(int id, int startAttributeId, int endAttributeId) =>
        Link(id, startAttributeId, endAttributeId, ReadOnlySpan<Vector2>.Empty);

    /// <summary>
    /// Submits a link that bends through <paramref name="points"/>, as
    /// <see cref="Link(int, int, int)"/> otherwise: its curve passes through
    /// each point, smoothly, leaving and reaching its pins level, and is
    /// hovered and box-selected piece by piece (plan step W4; not in imnodes).
    /// </summary>
    /// <param name="id">The link's id.</param>
    /// <param name="startAttributeId">One pin's attribute.</param>
    /// <param name="endAttributeId">The other pin's attribute.</param>
    /// <param name="points">The bend points, in grid space (the space of
    /// <see cref="SetNodeGridSpacePos"/>), listed from the link's
    /// <em>output</em> end to its input end, whichever attribute is passed
    /// first. Copied, so the caller's buffer may change after the call; a
    /// warm frame copies without allocating. With
    /// <see cref="ImPatchIO.EditableLinkPoints"/> on, the user's edits to them
    /// come back from <see cref="GetLinkPointEdits"/>, for the app to make
    /// and pass from the next frame.</param>
    /// <remarks>The points count towards the content the minimap shows, as
    /// the nodes do, so a link bent out beyond them still shows there. With
    /// no points this is <see cref="Link(int, int, int)"/>, which draws and
    /// hit-tests as imnodes.</remarks>
    public static void Link(int id, int startAttributeId, int endAttributeId, ReadOnlySpan<Vector2> points)
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.Editor, "Link outside BeginNodeEditor (or inside a node)");

        EditorContext editor = Editor;
        LinkData link = ObjectPools.FindOrCreateObject(editor.Links, id);
        link.Id = id;
        link.StartPinIdx = ObjectPools.FindOrCreateIndex(editor.Pins, startAttributeId);
        link.EndPinIdx = ObjectPools.FindOrCreateIndex(editor.Pins, endAttributeId);
        TakeLinkStyleAndPoints(editor, link, points);

        // Check if this link was created by the current link event
        ref LinkCreationState creation = ref editor.ClickInteraction.LinkCreation;
        if ((editor.ClickInteraction.Type == ClickInteractionType.LinkCreation &&
             (editor.Pins.Pool[link.EndPinIdx].Flags & AttributeFlags.EnableLinkCreationOnSnap) != 0 &&
             creation.StartPinIdx == link.StartPinIdx &&
             creation.EndPinIdx == link.EndPinIdx) ||
            (creation.StartPinIdx == link.EndPinIdx &&
             creation.EndPinIdx == link.StartPinIdx))
        {
            g.SnapLinkIdx = ObjectPools.FindOrCreateIndex(editor.Links, id);
        }
    }

    /// <summary>A link's look from the style as it stands now, and its bend
    /// points (plan step W4) copied for this frame, which count towards the
    /// content the minimap shows.</summary>
    private static void TakeLinkStyleAndPoints(EditorContext editor, LinkData link, ReadOnlySpan<Vector2> points)
    {
        ImPatchContext g = G;
        link.ColorStyle.Base = g.Style.Colors[(int)ImPatchCol.Link];
        link.ColorStyle.Hovered = g.Style.Colors[(int)ImPatchCol.LinkHovered];
        link.ColorStyle.Selected = g.Style.Colors[(int)ImPatchCol.LinkSelected];
        link.ColorStyle.Outline = g.Style.Colors[(int)ImPatchCol.LinkOutline];
        link.ColorStyle.OutlineHovered = g.Style.Colors[(int)ImPatchCol.LinkOutlineHovered];
        link.ColorStyle.OutlineSelected = g.Style.Colors[(int)ImPatchCol.LinkOutlineSelected];
        link.LayoutStyle.Thickness = g.Style.LinkThickness;
        link.LayoutStyle.OutlineThickness = g.Style.LinkOutlineThickness;
        link.LayoutStyle.Slack = g.Style.LinkSlack;
        link.HasJunction = false; // set again by the overloads that take a junction (plan step W6)
        TakeLinkLabel(link);

        link.Points.Clear();
        link.Points.AddRange(points);
        for (int i = 0; i < points.Length; ++i)
        {
            editor.GridContentBounds.Add(points[i]);
        }
    }
}
