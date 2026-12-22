// Ported from imnodes (commit b2ec254): the API implementation and the
// coordinate and selection helpers, imnodes.cpp. imnodes is MIT-licensed,
// Copyright (c) 2019 Johann Muszynski: see LICENSE-imnodes.md beside this
// file.

using System.Numerics;

namespace ImPatch;

/// <summary>
/// A node editor drawn with Dear ImGui: a port of imnodes to C#, with
/// imnodes' API, geometry and interaction rules (docs/cimnodes-replacement-plan.md).
/// Like imnodes and ImGui, it keeps one current context and runs on one
/// thread.
/// </summary>
/// <remarks>
/// <para>Ported so far: contexts, editor contexts, the style and IO, the
/// colour, style and attribute-flag stacks, node positions, the selection and
/// the per-frame queries (plan step N1.1, this file); the canvas, nodes, title
/// bars, attributes, pins, draw channels and depth order, node drag, hover and
/// box selection of nodes (step N1.2, <c>NodeEditor.Canvas.cs</c>,
/// <c>.DrawList.cs</c>, <c>.Interaction.cs</c> and <c>.Render.cs</c>); links
/// (drawing, hover, creation from either end, drop, detach, click and box
/// selection) and the minimap (step N1.3, those files and
/// <c>NodeEditor.Bezier.cs</c> and <c>.MiniMap.cs</c>). That is all of
/// imnodes but the INI save and load, which are not ported: the app keeps
/// node positions in the patch file.</para>
/// <para>Differences from imnodes' API, all in what C# offers rather than in
/// behaviour: ids come back through <c>out</c> parameters, and selections into
/// a span; modifiers are a <see cref="ModifierKey"/> rather than a pointer to a
/// <c>bool</c>; there is no <c>SetImGuiContext</c>, since Hexa.NET.ImGui and
/// this library share ImGui's one context; and misuse that imnodes asserts on
/// throws in a Debug build. One upstream slip is not kept: a second context's
/// attribute-flag stack starts from its own default flags, not the current
/// context's.</para>
/// <para>Two departures from imnodes' behaviour (plan step N2), each fixing
/// at the source what the app had worked around. Where nodes overlap, the
/// topmost node under the mouse takes it: <see cref="GetNodeSubmissionOrder"/>
/// gives the order to begin nodes in, top first, and each node holds the
/// mouse where it lies over a node below (<c>NodeEditor.Overlap.cs</c>).
/// And the mouse counts as the canvas's while the canvas is hovered, or
/// while a press begun on it is held, not whenever the canvas has the focus,
/// so a press on another window lying over the canvas stays that
/// window's.</para>
/// <para>Beyond imnodes, the wire looks (plan steps W1 on). Each link takes
/// its thickness when it is submitted, as it takes its colours, so a
/// <see cref="PushStyleVar(ImPatchStyleVar, float)"/> of
/// <see cref="ImPatchStyleVar.LinkThickness"/> around <see cref="Link(int, int, int)"/> styles
/// that link alone (imnodes read the thickness once, for every link, when
/// the editor ended). And a link can have an outline, drawn under it in a
/// colour of its own (<see cref="ImPatchStyleVar.LinkOutlineThickness"/>,
/// <see cref="ImPatchCol.LinkOutline"/>), so a link the colour of the canvas
/// still shows. The defaults draw no outline, and a style left alone
/// between the links and <see cref="EndNodeEditor"/> draws as imnodes
/// did.</para>
/// <para>And click-click links (plan step W3, <c>NodeEditor.HeldLink.cs</c>):
/// with <see cref="ImPatchIO.HoldLinksOnClick"/> on, a click on a pin holds a
/// link that follows the mouse with no button down, until a press makes it
/// (<see cref="IsLinkCreated(out int, out int)"/>) or lets it go
/// (<see cref="IsLinkDropped(bool)"/>); <see cref="IsLinkHeld"/> reports it.
/// Off, the default, a click drops the link as in imnodes.</para>
/// <para>And bend points (plan step W4, <c>NodeEditor.LinkPoints.cs</c>):
/// <see cref="Link(int, int, int, ReadOnlySpan{Vector2})"/> takes a link's
/// points, and the curve, its hover, box selection and minimap pass through
/// them. With <see cref="ImPatchIO.EditableLinkPoints"/> on, the user adds,
/// drags and removes points, and a node drag carries the points of links
/// whose two nodes it moves; the library reports each edit
/// (<see cref="GetLinkPointEdits"/>) for the app to make, as it reports a
/// node's new position. A link with no points draws and behaves as in
/// imnodes.</para>
/// <para>And loose links (plan step W5, <c>NodeEditor.LooseLinks.cs</c>):
/// <see cref="LooseLink(int, int, Vector2, ReadOnlySpan{Vector2})"/> submits
/// a link that hangs from one pin, its other end free on the canvas with a
/// plug drawn there. With <see cref="ImPatchIO.LooseLinkEnds"/> on, a link let
/// go of on free canvas is left loose (<see cref="IsLinkLeftLoose"/>) rather
/// than dropped, a press on a loose link's plug picks it up again, Escape or
/// a right press lets go of a dragged link, a click that detaches a link
/// holds its end, and a node drag carries its loose links' free ends. Off,
/// the default, imnodes' rules stand.</para>
/// <para>And junctions (plan step W6, <c>NodeEditor.Junctions.cs</c>): a
/// link submitted with a <see cref="LinkJunction"/> is a branch, drawn from
/// a dot on a bend point of another link from the same output (its trunk)
/// rather than from its output pin, on the way the trunk runs there. With
/// <see cref="ImPatchIO.LinkBranchModifier"/> set (and bend points editable),
/// a press on a link with the modifier held begins a branch from it, and
/// <see cref="IsLinkBranching"/> tells the app what to hang the new link
/// from. A link with no junction draws and behaves as before.</para>
/// </remarks>
public static partial class NodeEditor
{
    private static ImPatchContext? s_current;

    /// <summary>imnodes' <c>GImNodes</c>, which must be set.</summary>
    internal static ImPatchContext G
    {
        get
        {
            Check.Assert(s_current != null, "no current context: call CreateContext first");
            return s_current!;
        }
    }

    // [SECTION] contexts

    /// <summary>Makes a context, and makes it current if none is.</summary>
    public static ImPatchContext CreateContext()
    {
        var ctx = new ImPatchContext();
        if (s_current == null)
            SetCurrentContext(ctx);
        Initialize(ctx);
        return ctx;
    }

    /// <summary>Destroys a context (the current one if null), and clears the
    /// current context if it was this one.</summary>
    public static void DestroyContext(ImPatchContext? ctx = null)
    {
        ctx ??= s_current;
        if (ctx == null)
            return;
        Shutdown(ctx);
        if (s_current == ctx)
            SetCurrentContext(null);
    }

    /// <summary>The context the calls work on, or null if none is.</summary>
    public static ImPatchContext? GetCurrentContext() => s_current;

    /// <summary>Makes <paramref name="ctx"/> the context the calls work on
    /// (null for none), as with more than one ImGui context.</summary>
    public static void SetCurrentContext(ImPatchContext? ctx) => s_current = ctx;

    private static void Initialize(ImPatchContext context)
    {
        context.CanvasOriginScreenSpace = Vector2.Zero;
        context.CanvasRectScreenSpace = new Rect(Vector2.Zero, Vector2.Zero);
        context.CurrentScope = Scope.None;

        context.CurrentPinIdx = int.MaxValue;
        context.CurrentNodeIdx = int.MaxValue;

        context.DefaultEditorCtx = EditorContextCreate();
        context.EditorCtx = context.DefaultEditorCtx;

        context.CurrentAttributeFlags = AttributeFlags.None;
        // imnodes pushes the *current* context's flags here, which differ only
        // when a second context is made; this pushes the new context's own.
        context.AttributeFlagStack.Add(context.CurrentAttributeFlags);

        context.Style.SetColorsDark();
    }

    private static void Shutdown(ImPatchContext ctx) => EditorContextFree(ctx.DefaultEditorCtx);

    // [SECTION] editor contexts

    /// <summary>The current editor context, which must be set (imnodes'
    /// <c>EditorContextGet</c>).</summary>
    internal static EditorContext Editor
    {
        get
        {
            EditorContext? editor = G.EditorCtx;
            Check.Assert(editor != null, "no editor context set");
            return editor!;
        }
    }

    /// <summary>Makes an editor context: one canvas's nodes, links, selection,
    /// panning and minimap. An app with several canvases makes one each and
    /// sets it with <see cref="EditorContextSet"/> before each
    /// <see cref="BeginNodeEditor"/>; a context starts with a default one.</summary>
    public static EditorContext EditorContextCreate() => new();

    /// <summary>Frees an editor context. C# needs nothing done; this is kept
    /// so the calls match imnodes'.</summary>
    public static void EditorContextFree(EditorContext? editor)
    {
    }

    /// <summary>Makes <paramref name="editor"/> the canvas the calls that follow
    /// work on.</summary>
    public static void EditorContextSet(EditorContext? editor) => G.EditorCtx = editor;

    /// <summary>The current canvas's panning: where the grid's origin is from
    /// the canvas's top left, in pixels (editor space).</summary>
    public static Vector2 EditorContextGetPanning() => Editor.Panning;

    /// <summary>Sets the current canvas's panning: the grid's origin goes to
    /// <paramref name="pos"/> from the canvas's top left (editor space).</summary>
    public static void EditorContextResetPanning(Vector2 pos) => Editor.Panning = pos;

    /// <summary>Pans so the node's origin is at the canvas's top left. Makes
    /// the node if it doesn't exist, as imnodes does.</summary>
    public static void EditorContextMoveToNode(int nodeId)
    {
        EditorContext editor = Editor;
        NodeData node = ObjectPools.FindOrCreateNode(editor, nodeId);

        editor.Panning.X = -node.Origin.X;
        editor.Panning.Y = -node.Origin.Y;
    }

    // [SECTION] style and IO

    /// <summary>The current context's IO: how the editor reads the mouse and
    /// keyboard, and the switches for the interactions this library adds.
    /// Change its fields directly; they are read every frame.</summary>
    public static ImPatchIO GetIO() => G.Io;

    /// <summary>The current context's style. See <see cref="ImPatchStyle"/> for
    /// the defaults.</summary>
    public static ImPatchStyle GetStyle() => G.Style;

    /// <summary>imnodes' dark colours, the default (on the current context's
    /// style when <paramref name="dest"/> is null).</summary>
    public static void StyleColorsDark(ImPatchStyle? dest = null) => (dest ?? G.Style).SetColorsDark();

    /// <summary>imnodes' classic colours (on the current context's style when
    /// <paramref name="dest"/> is null).</summary>
    public static void StyleColorsClassic(ImPatchStyle? dest = null) => (dest ?? G.Style).SetColorsClassic();

    /// <summary>imnodes' light colours (on the current context's style when
    /// <paramref name="dest"/> is null).</summary>
    public static void StyleColorsLight(ImPatchStyle? dest = null) => (dest ?? G.Style).SetColorsLight();

    /// <summary>Sets a colour until the matching <see cref="PopColorStyle"/>.</summary>
    public static void PushColorStyle(ImPatchCol item, uint color)
    {
        ImPatchContext g = G;
        g.ColorModifierStack.Add(new ColElement(g.Style.Colors[(int)item], item));
        g.Style.Colors[(int)item] = color;
    }

    /// <summary>Puts back the colour the last <see cref="PushColorStyle"/>
    /// changed.</summary>
    public static void PopColorStyle()
    {
        ImPatchContext g = G;
        Check.Assert(g.ColorModifierStack.Count > 0, "PopColorStyle without a PushColorStyle");
        int last = g.ColorModifierStack.Count - 1;
        ColElement elem = g.ColorModifierStack[last];
        g.Style.Colors[(int)elem.Item] = elem.Color;
        g.ColorModifierStack.RemoveAt(last);
    }

    /// <summary>Sets a float style value until the matching
    /// <see cref="PopStyleVar"/>. A vector value is left alone (and asserts),
    /// as in imnodes.</summary>
    public static void PushStyleVar(ImPatchStyleVar item, float value)
    {
        ImPatchContext g = G;
        Check.Assert(item >= 0 && item < ImPatchStyleVar.Count, "style variable out of range");
        ref float styleVar = ref g.Style.FloatVar(item, out bool found);
        if (found)
        {
            g.StyleModifierStack.Add(new StyleVarElement(item, new Vector2(styleVar, 0f)));
            styleVar = value;
            return;
        }
        Check.Assert(false, "PushStyleVar's float variant called for a variable that is not a float");
    }

    /// <summary>Sets a vector style value until the matching
    /// <see cref="PopStyleVar"/>. A float value is left alone (and asserts),
    /// as in imnodes.</summary>
    public static void PushStyleVar(ImPatchStyleVar item, Vector2 value)
    {
        ImPatchContext g = G;
        Check.Assert(item >= 0 && item < ImPatchStyleVar.Count, "style variable out of range");
        ref Vector2 styleVar = ref g.Style.VectorVar(item, out bool found);
        if (found)
        {
            g.StyleModifierStack.Add(new StyleVarElement(item, styleVar));
            styleVar = value;
            return;
        }
        Check.Assert(false, "PushStyleVar's vector variant called for a variable that is not a vector");
    }

    /// <summary>Puts back the values the last <paramref name="count"/>
    /// <see cref="PushStyleVar(ImPatchStyleVar, float)"/> calls (of either
    /// kind) changed, the latest first.</summary>
    public static void PopStyleVar(int count = 1)
    {
        ImPatchContext g = G;
        while (count > 0)
        {
            Check.Assert(g.StyleModifierStack.Count > 0, "PopStyleVar without a PushStyleVar");
            int last = g.StyleModifierStack.Count - 1;
            StyleVarElement styleBackup = g.StyleModifierStack[last];
            g.StyleModifierStack.RemoveAt(last);
            ref float f = ref g.Style.FloatVar(styleBackup.Item, out bool isFloat);
            if (isFloat)
            {
                f = styleBackup.Value.X;
            }
            else
            {
                ref Vector2 v = ref g.Style.VectorVar(styleBackup.Item, out bool isVector);
                if (isVector)
                    v = styleBackup.Value;
            }
            count--;
        }
    }

    /// <summary>Adds a flag for the attributes that follow, until the matching
    /// <see cref="PopAttributeFlag"/>.</summary>
    public static void PushAttributeFlag(AttributeFlags flag)
    {
        ImPatchContext g = G;
        g.CurrentAttributeFlags |= flag;
        g.AttributeFlagStack.Add(g.CurrentAttributeFlags);
    }

    /// <summary>Puts the attribute flags back as they were before the last
    /// <see cref="PushAttributeFlag"/>.</summary>
    public static void PopAttributeFlag()
    {
        ImPatchContext g = G;
        // PopAttributeFlag called without a matching PushAttributeFlag!
        // The bottom value is always the default value, pushed in Initialize().
        Check.Assert(g.AttributeFlagStack.Count > 1, "PopAttributeFlag without a PushAttributeFlag");

        g.AttributeFlagStack.RemoveAt(g.AttributeFlagStack.Count - 1);
        g.CurrentAttributeFlags = g.AttributeFlagStack[^1];
    }

    // [SECTION] node positions
    //
    // A node's position can be read and set in three spaces. Screen space has
    // its origin at the window's top left. Editor space has it at the canvas's
    // top left. Grid space is editor space moved by the panning.

    /// <summary>Places a node's origin (its top left corner) at a point in
    /// screen space. A node the canvas hasn't seen yet is made, so a node can
    /// be placed before its first <see cref="BeginNode"/>.</summary>
    public static void SetNodeScreenSpacePos(int nodeId, Vector2 screenSpacePos)
    {
        EditorContext editor = Editor;
        ObjectPools.FindOrCreateNode(editor, nodeId).Origin = ScreenSpaceToGridSpace(editor, screenSpacePos);
    }

    /// <summary>Places a node's origin at a point in editor space, from the
    /// canvas's top left. A node the canvas hasn't seen yet is made.</summary>
    public static void SetNodeEditorSpacePos(int nodeId, Vector2 editorSpacePos)
    {
        EditorContext editor = Editor;
        ObjectPools.FindOrCreateNode(editor, nodeId).Origin = EditorSpaceToGridSpace(editor, editorSpacePos);
    }

    /// <summary>Places a node's origin at a point in grid space, which panning
    /// doesn't move: the space to keep an app's node positions in. A node the
    /// canvas hasn't seen yet is made.</summary>
    public static void SetNodeGridSpacePos(int nodeId, Vector2 gridPos) =>
        ObjectPools.FindOrCreateNode(Editor, nodeId).Origin = gridPos;

    /// <summary>Allows or stops dragging the node.</summary>
    public static void SetNodeDraggable(int nodeId, bool draggable) =>
        ObjectPools.FindOrCreateNode(Editor, nodeId).Draggable = draggable;

    /// <summary>Where a node's origin is, in screen space. The node must
    /// exist.</summary>
    public static Vector2 GetNodeScreenSpacePos(int nodeId)
    {
        EditorContext editor = Editor;
        return GridSpaceToScreenSpace(editor, FindNode(editor, nodeId).Origin);
    }

    /// <summary>Where a node's origin is, in editor space. The node must
    /// exist.</summary>
    public static Vector2 GetNodeEditorSpacePos(int nodeId)
    {
        EditorContext editor = Editor;
        return GridSpaceToEditorSpace(editor, FindNode(editor, nodeId).Origin);
    }

    /// <summary>Where a node's origin is, in grid space. The node must
    /// exist.</summary>
    public static Vector2 GetNodeGridSpacePos(int nodeId) => FindNode(Editor, nodeId).Origin;

    /// <summary>With <see cref="ImPatchStyleFlags.GridSnapping"/> on, snaps the
    /// node's origin to the grid.</summary>
    public static void SnapNodeToGrid(int nodeId)
    {
        NodeData node = ObjectPools.FindOrCreateNode(Editor, nodeId);
        node.Origin = SnapOriginToGrid(node.Origin);
    }

    /// <summary>The node's size as last drawn, padding included.</summary>
    public static Vector2 GetNodeDimensions(int nodeId) => FindNode(Editor, nodeId).Rect.GetSize();

    private static NodeData FindNode(EditorContext editor, int nodeId)
    {
        int nodeIdx = ObjectPools.Find(editor.Nodes, nodeId);
        Check.Assert(nodeIdx != -1, "no node with this id");
        return editor.Nodes.Pool[nodeIdx];
    }

    // [SECTION] selection
    //
    // Use after EndNodeEditor. Select* expects the object unselected, and
    // ClearNodeSelection(id) / ClearLinkSelection(id) expect it selected.

    /// <summary>How many nodes are selected. Call after
    /// <see cref="EndNodeEditor"/>.</summary>
    public static int NumSelectedNodes()
    {
        Check.Assert(G.CurrentScope == Scope.None, "call after EndNodeEditor");
        return Editor.SelectedNodeIndices.Count;
    }

    /// <summary>How many links are selected. Call after
    /// <see cref="EndNodeEditor"/>.</summary>
    public static int NumSelectedLinks()
    {
        Check.Assert(G.CurrentScope == Scope.None, "call after EndNodeEditor");
        return Editor.SelectedLinkIndices.Count;
    }

    /// <summary>Writes the selected nodes' ids, in selection order, into a
    /// span at least <see cref="NumSelectedNodes"/> long.</summary>
    public static void GetSelectedNodes(Span<int> nodeIds)
    {
        EditorContext editor = Editor;
        for (int i = 0; i < editor.SelectedNodeIndices.Count; ++i)
            nodeIds[i] = editor.Nodes.Pool[editor.SelectedNodeIndices[i]].Id;
    }

    /// <summary>Writes the selected links' ids, in selection order, into a
    /// span at least <see cref="NumSelectedLinks"/> long.</summary>
    public static void GetSelectedLinks(Span<int> linkIds)
    {
        EditorContext editor = Editor;
        for (int i = 0; i < editor.SelectedLinkIndices.Count; ++i)
            linkIds[i] = editor.Links.Pool[editor.SelectedLinkIndices[i]].Id;
    }

    /// <summary>Deselects every node.</summary>
    public static void ClearNodeSelection() => Editor.SelectedNodeIndices.Clear();

    /// <summary>Deselects one node, which must be selected.</summary>
    public static void ClearNodeSelection(int nodeId)
    {
        EditorContext editor = Editor;
        ClearObjectSelection(editor.Nodes, editor.SelectedNodeIndices, nodeId);
    }

    /// <summary>Deselects every link.</summary>
    public static void ClearLinkSelection() => Editor.SelectedLinkIndices.Clear();

    /// <summary>Deselects one link, which must be selected.</summary>
    public static void ClearLinkSelection(int linkId)
    {
        EditorContext editor = Editor;
        ClearObjectSelection(editor.Links, editor.SelectedLinkIndices, linkId);
    }

    /// <summary>Adds a node to the selection. It must exist and not be
    /// selected already.</summary>
    public static void SelectNode(int nodeId)
    {
        EditorContext editor = Editor;
        SelectObject(editor.Nodes, editor.SelectedNodeIndices, nodeId);
    }

    /// <summary>Adds a link to the selection. It must exist and not be
    /// selected already.</summary>
    public static void SelectLink(int linkId)
    {
        EditorContext editor = Editor;
        SelectObject(editor.Links, editor.SelectedLinkIndices, linkId);
    }

    /// <summary>Whether a node is selected.</summary>
    public static bool IsNodeSelected(int nodeId)
    {
        EditorContext editor = Editor;
        return IsObjectSelected(editor.Nodes, editor.SelectedNodeIndices, nodeId);
    }

    /// <summary>Whether a link is selected.</summary>
    public static bool IsLinkSelected(int linkId)
    {
        EditorContext editor = Editor;
        return IsObjectSelected(editor.Links, editor.SelectedLinkIndices, linkId);
    }

    private static void SelectObject<T>(ObjectPool<T> objects, List<int> selectedIndices, int id)
        where T : PoolObject, new()
    {
        int idx = ObjectPools.Find(objects, id);
        Check.Assert(idx >= 0, "no object with this id");
        Check.Assert(!selectedIndices.Contains(idx), "the object is already selected");
        selectedIndices.Add(idx);
    }

    /// <summary>Takes the object out of the selection the way ImGui's
    /// <c>find_erase_unsorted</c> does: the last selected moves into its
    /// place.</summary>
    private static void ClearObjectSelection<T>(ObjectPool<T> objects, List<int> selectedIndices, int id)
        where T : PoolObject, new()
    {
        int idx = ObjectPools.Find(objects, id);
        Check.Assert(idx >= 0, "no object with this id");
        int at = selectedIndices.IndexOf(idx);
        Check.Assert(at >= 0, "the object is not selected");
        if (at < 0)
            return;
        int last = selectedIndices.Count - 1;
        selectedIndices[at] = selectedIndices[last];
        selectedIndices.RemoveAt(last);
    }

    private static bool IsObjectSelected<T>(ObjectPool<T> objects, List<int> selectedIndices, int id)
        where T : PoolObject, new() =>
        selectedIndices.Contains(ObjectPools.Find(objects, id));

    // [SECTION] queries
    //
    // Call these after EndNodeEditor. When one returns false its out
    // parameters are zero.

    /// <summary>Whether the mouse is over a node, and which.</summary>
    public static bool IsNodeHovered(out int nodeId)
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.None, "call after EndNodeEditor");
        nodeId = 0;
        bool isHovered = g.HoveredNodeIdx != -1;
        if (isHovered)
            nodeId = Editor.Nodes.Pool[g.HoveredNodeIdx].Id;
        return isHovered;
    }

    /// <summary>Whether the mouse is over a link, and which.</summary>
    public static bool IsLinkHovered(out int linkId)
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.None, "call after EndNodeEditor");
        linkId = 0;
        bool isHovered = g.HoveredLinkIdx != -1;
        if (isHovered)
            linkId = Editor.Links.Pool[g.HoveredLinkIdx].Id;
        return isHovered;
    }

    /// <summary>Whether the mouse is over a pin, and which attribute's.</summary>
    public static bool IsPinHovered(out int attributeId)
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.None, "call after EndNodeEditor");
        attributeId = 0;
        bool isHovered = g.HoveredPinIdx != -1;
        if (isHovered)
            attributeId = Editor.Pins.Pool[g.HoveredPinIdx].Id;
        return isHovered;
    }

    /// <summary>Whether the last attribute was active: true while the left
    /// button is held over its ImGui content. Call inside a node.</summary>
    public static bool IsAttributeActive()
    {
        ImPatchContext g = G;
        Check.Assert((g.CurrentScope & Scope.Node) != 0, "call inside a node");

        if (!g.ActiveAttribute)
            return false;

        return g.ActiveAttributeId == g.CurrentAttributeId;
    }

    /// <summary>Whether any attribute was active this frame. Call outside a
    /// node.</summary>
    public static bool IsAnyAttributeActive() => IsAnyAttributeActive(out _);

    /// <summary>Whether any attribute was active this frame, and which.</summary>
    public static bool IsAnyAttributeActive(out int attributeId)
    {
        ImPatchContext g = G;
        Check.Assert((g.CurrentScope & (Scope.Node | Scope.Attribute)) == 0, "call outside a node");
        attributeId = 0;

        if (!g.ActiveAttribute)
            return false;

        attributeId = g.ActiveAttributeId;
        return true;
    }

    /// <summary>Whether a link started being dragged from a pin this frame,
    /// and from which attribute.</summary>
    public static bool IsLinkStarted(out int startedAtAttributeId)
    {
        ImPatchContext g = G;
        // Call this function after EndNodeEditor()!
        Check.Assert(g.CurrentScope == Scope.None, "call after EndNodeEditor");
        startedAtAttributeId = 0;

        bool isStarted = (g.UIState & UIState.LinkStarted) != 0;
        if (isStarted)
        {
            EditorContext editor = Editor;
            startedAtAttributeId = editor.Pins.Pool[editor.ClickInteraction.LinkCreation.StartPinIdx].Id;
        }

        return isStarted;
    }

    /// <summary>Whether a dragged link was dropped away from a pin this frame.
    /// With <paramref name="includingDetachedLinks"/> false, a link detached
    /// from a pin and dropped doesn't count. A link left loose
    /// (<see cref="IsLinkLeftLoose"/>, plan step W5) is not dropped.</summary>
    public static bool IsLinkDropped(bool includingDetachedLinks = true) =>
        IsLinkDropped(out _, includingDetachedLinks);

    /// <summary>As <see cref="IsLinkDropped(bool)"/>, with the attribute the
    /// link started at.</summary>
    public static bool IsLinkDropped(out int startedAtAttributeId, bool includingDetachedLinks = true)
    {
        ImPatchContext g = G;
        // Call this function after EndNodeEditor()!
        Check.Assert(g.CurrentScope == Scope.None, "call after EndNodeEditor");
        startedAtAttributeId = 0;

        EditorContext editor = Editor;

        bool linkDropped =
            (g.UIState & UIState.LinkDropped) != 0 &&
            (includingDetachedLinks ||
             editor.ClickInteraction.LinkCreation.Type != LinkCreationType.FromDetach);

        if (linkDropped)
            startedAtAttributeId = editor.Pins.Pool[editor.ClickInteraction.LinkCreation.StartPinIdx].Id;

        return linkDropped;
    }

    /// <summary>Whether a link was made this frame, from an output attribute
    /// to an input attribute, whichever end the drag started at.</summary>
    public static bool IsLinkCreated(out int startedAtAttributeId, out int endedAtAttributeId) =>
        IsLinkCreated(out startedAtAttributeId, out endedAtAttributeId, out _);

    /// <summary>As <see cref="IsLinkCreated(out int, out int)"/>, and whether
    /// it was made by snapping (<see cref="AttributeFlags.EnableLinkCreationOnSnap"/>)
    /// while the drag goes on.</summary>
    public static bool IsLinkCreated(out int startedAtAttributeId, out int endedAtAttributeId, out bool createdFromSnap)
    {
        bool isCreated = LinkCreatedPins(out PinData? startPin, out PinData? endPin, out createdFromSnap);
        startedAtAttributeId = isCreated ? startPin!.Id : 0;
        endedAtAttributeId = isCreated ? endPin!.Id : 0;
        return isCreated;
    }

    /// <summary>As <see cref="IsLinkCreated(out int, out int)"/>, with the
    /// nodes too.</summary>
    public static bool IsLinkCreated(
        out int startedAtNodeId, out int startedAtAttributeId, out int endedAtNodeId, out int endedAtAttributeId) =>
        IsLinkCreated(out startedAtNodeId, out startedAtAttributeId, out endedAtNodeId, out endedAtAttributeId, out _);

    /// <summary>As <see cref="IsLinkCreated(out int, out int, out bool)"/>,
    /// with the nodes too.</summary>
    public static bool IsLinkCreated(
        out int startedAtNodeId, out int startedAtAttributeId, out int endedAtNodeId, out int endedAtAttributeId,
        out bool createdFromSnap)
    {
        bool isCreated = LinkCreatedPins(out PinData? startPin, out PinData? endPin, out createdFromSnap);
        startedAtNodeId = startedAtAttributeId = endedAtNodeId = endedAtAttributeId = 0;
        if (isCreated)
        {
            EditorContext editor = Editor;
            startedAtAttributeId = startPin!.Id;
            startedAtNodeId = editor.Nodes.Pool[startPin.ParentNodeIdx].Id;
            endedAtAttributeId = endPin!.Id;
            endedAtNodeId = editor.Nodes.Pool[endPin.ParentNodeIdx].Id;
        }
        return isCreated;
    }

    /// <summary>The made link's pins, output first.</summary>
    private static bool LinkCreatedPins(out PinData? startPin, out PinData? endPin, out bool createdFromSnap)
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.None, "call after EndNodeEditor");
        startPin = endPin = null;
        createdFromSnap = false;

        bool isCreated = (g.UIState & UIState.LinkCreated) != 0;

        if (isCreated)
        {
            EditorContext editor = Editor;
            PinData first = editor.Pins.Pool[editor.ClickInteraction.LinkCreation.StartPinIdx];
            int endIdx = editor.ClickInteraction.LinkCreation.EndPinIdx;
            Check.Assert(endIdx != -1, "a made link has no end pin");
            PinData second = editor.Pins.Pool[endIdx];

            (startPin, endPin) = first.Type == AttributeType.Output ? (first, second) : (second, first);
            createdFromSnap = editor.ClickInteraction.Type == ClickInteractionType.LinkCreation;
        }

        return isCreated;
    }

    /// <summary>Whether a link was detached from a pin this frame, or a loose
    /// link picked up by its free end (<see cref="ImPatchIO.LooseLinkEnds"/>,
    /// plan step W5), and which. The caller deletes it.</summary>
    public static bool IsLinkDestroyed(out int linkId)
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.None, "call after EndNodeEditor");
        linkId = 0;

        bool linkDestroyed = g.DeletedLinkIdx != -1;
        if (linkDestroyed)
            linkId = Editor.Links.Pool[g.DeletedLinkIdx].Id;

        return linkDestroyed;
    }

    // [SECTION] coordinate space conversion helpers

    internal static Vector2 ScreenSpaceToGridSpace(EditorContext editor, Vector2 v) =>
        v - G.CanvasOriginScreenSpace - editor.Panning;

    internal static Rect ScreenSpaceToGridSpace(EditorContext editor, Rect r) =>
        new(ScreenSpaceToGridSpace(editor, r.Min), ScreenSpaceToGridSpace(editor, r.Max));

    internal static Vector2 GridSpaceToScreenSpace(EditorContext editor, Vector2 v) =>
        v + G.CanvasOriginScreenSpace + editor.Panning;

    internal static Vector2 GridSpaceToEditorSpace(EditorContext editor, Vector2 v) => v + editor.Panning;

    internal static Vector2 EditorSpaceToGridSpace(EditorContext editor, Vector2 v) => v - editor.Panning;

    internal static Vector2 EditorSpaceToScreenSpace(Vector2 v) => G.CanvasOriginScreenSpace + v;

    internal static Vector2 MiniMapSpaceToGridSpace(EditorContext editor, Vector2 v) =>
        (v - editor.MiniMapContentScreenSpace.Min) / editor.MiniMapScaling + editor.GridContentBounds.Min;

    internal static Vector2 ScreenSpaceToMiniMapSpace(EditorContext editor, Vector2 v) =>
        (ScreenSpaceToGridSpace(editor, v) - editor.GridContentBounds.Min) * editor.MiniMapScaling
        + editor.MiniMapContentScreenSpace.Min;

    internal static Rect ScreenSpaceToMiniMapSpace(EditorContext editor, Rect r) =>
        new(ScreenSpaceToMiniMapSpace(editor, r.Min), ScreenSpaceToMiniMapSpace(editor, r.Max));

    /// <summary>With <see cref="ImPatchStyleFlags.GridSnapping"/> on, the origin
    /// moved to the nearest grid point in each direction.</summary>
    internal static Vector2 SnapOriginToGrid(Vector2 origin)
    {
        ImPatchStyle style = G.Style;
        if ((style.Flags & ImPatchStyleFlags.GridSnapping) != 0)
        {
            float spacing = style.GridSpacing;
            float spacing2 = spacing * 0.5f;

            // Snap the origin to the nearest grid point in any direction
            float modx = FMod(MathF.Abs(origin.X) + spacing2, spacing) - spacing2;
            float mody = FMod(MathF.Abs(origin.Y) + spacing2, spacing) - spacing2;
            origin.X += origin.X < 0f ? modx : -modx;
            origin.Y += origin.Y < 0f ? mody : -mody;
        }

        return origin;
    }

    /// <summary>C's <c>fmodf</c>: the remainder with the dividend's sign. C#'s
    /// <c>%</c> on floats is the same operation.</summary>
    internal static float FMod(float x, float y) => x % y;
}
