using System.Numerics;
using CSharpSynthRack.Nodes;
using CSharpSynthRack.Tests.App;
using Hexa.NET.ImGui;

namespace CSharpSynthRack.Tests.Nodes;

/// <summary>
/// The node library's state, ported from imnodes (plan step N1.1): contexts
/// and editor contexts, the style's and IO's defaults, the colour, style and
/// attribute-flag stacks, node positions, the selection and the per-frame
/// queries. These run alone, beside the ImGui tests, because the library
/// keeps one current context, as imnodes does.
/// </summary>
[Collection(ImGuiContextCollection.Name)]
public class NodeEditorStateTests
{
    /// <summary>Runs <paramref name="body"/> with a fresh current context, and
    /// leaves no context current after.</summary>
    private static void WithContext(Action<NodesContext> body)
    {
        Assert.Null(NodeEditor.GetCurrentContext());
        var ctx = NodeEditor.CreateContext();
        try
        {
            body(ctx);
        }
        finally
        {
            NodeEditor.DestroyContext(ctx);
            NodeEditor.SetCurrentContext(null);
        }
    }

    [Fact]
    public void TheFirstContextBecomesCurrentAndDestroyingItClearsIt()
    {
        Assert.Null(NodeEditor.GetCurrentContext());
        var first = NodeEditor.CreateContext();
        var second = NodeEditor.CreateContext();
        try
        {
            Assert.Same(first, NodeEditor.GetCurrentContext());
            NodeEditor.DestroyContext(second);
            Assert.Same(first, NodeEditor.GetCurrentContext());
            NodeEditor.DestroyContext();
            Assert.Null(NodeEditor.GetCurrentContext());
        }
        finally
        {
            NodeEditor.SetCurrentContext(null);
        }
    }

    /// <summary>imnodes' <c>ImNodesStyle()</c> and <c>ImNodesIO()</c>
    /// defaults.</summary>
    [Fact]
    public void TheStyleAndIoStartWithImnodesDefaults() => WithContext(_ =>
    {
        NodesStyle s = NodeEditor.GetStyle();
        Assert.Equal(
            (24f, 4f, new Vector2(8, 8), 1f, 3f, 0.1f, 10f),
            (s.GridSpacing, s.NodeCornerRounding, s.NodePadding, s.NodeBorderThickness,
                s.LinkThickness, s.LinkLineSegmentsPerLength, s.LinkHoverDistance));
        Assert.Equal(
            (4f, 7f, 9.5f, 1f, 10f, 0f, new Vector2(8, 8), new Vector2(4, 4)),
            (s.PinCircleRadius, s.PinQuadSideLength, s.PinTriangleSideLength, s.PinLineThickness,
                s.PinHoverRadius, s.PinOffset, s.MiniMapPadding, s.MiniMapOffset));
        // The library's own: no link outline, as imnodes.
        Assert.Equal(0f, s.LinkOutlineThickness);
        Assert.Equal(NodesStyleFlags.NodeOutline | NodesStyleFlags.GridLines, s.Flags);

        NodesIO io = NodeEditor.GetIO();
        Assert.Equal(
            (ModifierKey.None, ModifierKey.None, ModifierKey.None, ImGuiMouseButton.Middle, 1000f),
            (io.EmulateThreeButtonMouse, io.LinkDetachWithModifierClick, io.MultipleSelectModifier,
                io.AltMouseButton, io.AutoPanningSpeed));
    });

    /// <summary>A context starts with imnodes' dark colours, packed as
    /// <c>IM_COL32</c> packs them (alpha, blue, green, red from the top).</summary>
    [Fact]
    public void AContextStartsWithTheDarkColours() => WithContext(_ =>
    {
        uint[] c = NodeEditor.GetStyle().Colors;
        // imnodes' 29, then the library's own link outlines: one, and one
        // per state (plan step W2), the same colour in every state; then the
        // label texts (plan step W7), white on this preset's blue tags, and
        // the pin tags' near-black outline.
        Assert.Equal(35, c.Length);
        Assert.Equal(NodesCol.MiniMapCanvasOutline + 1, NodesCol.LinkOutline);
        Assert.Equal(NodesCol.LinkOutline + 1, NodesCol.LinkOutlineHovered);
        Assert.Equal(NodesCol.LinkOutline + 2, NodesCol.LinkOutlineSelected);
        Assert.Equal(NodesCol.LinkOutlineSelected + 1, NodesCol.LinkLabelText);
        Assert.Equal(NodesCol.LinkLabelText + 1, NodesCol.PinLabelText);
        Assert.Equal(NodesCol.PinLabelText + 1, NodesCol.PinLabelOutline);
        Assert.Equal(0xC8C8C8C8u, c[(int)NodesCol.LinkOutline]);
        Assert.Equal(0xC8C8C8C8u, c[(int)NodesCol.LinkOutlineHovered]);
        Assert.Equal(0xC8C8C8C8u, c[(int)NodesCol.LinkOutlineSelected]);
        Assert.Equal(0xFFFFFFFFu, c[(int)NodesCol.LinkLabelText]);
        Assert.Equal(0xFFFFFFFFu, c[(int)NodesCol.PinLabelText]);
        Assert.Equal(0xFF141414u, c[(int)NodesCol.PinLabelOutline]);
        Assert.Equal(0xFF323232u, c[(int)NodesCol.NodeBackground]);
        Assert.Equal(0xFF7A4A29u, c[(int)NodesCol.TitleBar]);
        Assert.Equal(0xC8E0853Du, c[(int)NodesCol.Link]);
        Assert.Equal(0xB4FA9635u, c[(int)NodesCol.Pin]);
        Assert.Equal(0xC8322828u, c[(int)NodesCol.GridBackground]);
        Assert.Equal(0xC8C8C8C8u, c[(int)NodesCol.MiniMapCanvasOutline]);
        Assert.Equal(c[(int)NodesCol.Link], c[(int)NodesCol.MiniMapLink]);
        Assert.Equal(c[(int)NodesCol.MiniMapNodeBackgroundHovered], c[(int)NodesCol.MiniMapNodeBackgroundSelected]);
        Assert.DoesNotContain(0u, c);

        // A style of one's own starts with no colours.
        Assert.All(new NodesStyle().Colors, x => Assert.Equal(0u, x));
    });

    /// <summary>imnodes' classic and light presets read the minimap's hovered
    /// node colour but never set it, so it keeps what it was.</summary>
    [Fact]
    public void TheClassicAndLightPresetsLeaveTheMinimapHoverColour() => WithContext(_ =>
    {
        var style = new NodesStyle();
        style.Colors[(int)NodesCol.MiniMapNodeBackgroundHovered] = 0x12345678;
        NodeEditor.StyleColorsClassic(style);
        Assert.Equal(0x12345678u, style.Colors[(int)NodesCol.MiniMapNodeBackgroundHovered]);
        Assert.Equal(0xFFF0C8C8u, style.Colors[(int)NodesCol.MiniMapNodeBackgroundSelected]);
        Assert.Equal(0x64FFFFFFu, style.Colors[(int)NodesCol.MiniMapLink]);
        // The link outline, the library's own: light on the classic preset's
        // dark canvas, dark on the light preset's light one.
        Assert.Equal(0xC8C8C8C8u, style.Colors[(int)NodesCol.LinkOutline]);
        Assert.Equal(0xC8C8C8C8u, style.Colors[(int)NodesCol.LinkOutlineHovered]);
        Assert.Equal(0xC8C8C8C8u, style.Colors[(int)NodesCol.LinkOutlineSelected]);
        // The label texts (plan step W7): white on the classic preset, dark
        // grey on the light one's pale tags; the pin tags' outline
        // near-black, white on the light one.
        Assert.Equal(0xFFFFFFFFu, style.Colors[(int)NodesCol.LinkLabelText]);
        Assert.Equal(0xFFFFFFFFu, style.Colors[(int)NodesCol.PinLabelText]);
        Assert.Equal(0xFF141414u, style.Colors[(int)NodesCol.PinLabelOutline]);
        NodeEditor.StyleColorsLight(style);
        Assert.Equal(0x12345678u, style.Colors[(int)NodesCol.MiniMapNodeBackgroundHovered]);
        Assert.Equal(0xFFE1E1E1u, style.Colors[(int)NodesCol.GridBackground]);
        Assert.Equal(0xC83C3C3Cu, style.Colors[(int)NodesCol.LinkOutline]);
        Assert.Equal(0xC83C3C3Cu, style.Colors[(int)NodesCol.LinkOutlineHovered]);
        Assert.Equal(0xC83C3C3Cu, style.Colors[(int)NodesCol.LinkOutlineSelected]);
        Assert.Equal(0xFF1E1E1Eu, style.Colors[(int)NodesCol.LinkLabelText]);
        Assert.Equal(0xFF1E1E1Eu, style.Colors[(int)NodesCol.PinLabelText]);
        Assert.Equal(0xFFFFFFFFu, style.Colors[(int)NodesCol.PinLabelOutline]);

        // The current style is the default destination.
        NodeEditor.StyleColorsLight();
        Assert.Equal(0xFFE1E1E1u, NodeEditor.GetStyle().Colors[(int)NodesCol.GridBackground]);
    });

    /// <summary>The labels' style values (plan step W7): the font size 0
    /// (ImGui's own), 3 by 1 px of padding, the pin's tag 8 px from its
    /// centre with a 1 px outline.</summary>
    [Fact]
    public void TheLabelStyleValuesHaveTheirDefaults() => WithContext(_ =>
    {
        var style = new NodesStyle();
        Assert.Equal(0f, style.LabelFontSize);
        Assert.Equal(new Vector2(3f, 1f), style.LabelPadding);
        Assert.Equal(8f, style.PinLabelOffset);
        Assert.Equal(1f, style.PinLabelOutlineThickness);
    });

    [Fact]
    public void PushedColoursComeBackInReverseOrder() => WithContext(_ =>
    {
        uint[] c = NodeEditor.GetStyle().Colors;
        uint link = c[(int)NodesCol.Link];
        NodeEditor.PushColorStyle(NodesCol.Link, 1);
        NodeEditor.PushColorStyle(NodesCol.Pin, 2);
        NodeEditor.PushColorStyle(NodesCol.Link, 3);
        Assert.Equal((3u, 2u), (c[(int)NodesCol.Link], c[(int)NodesCol.Pin]));
        NodeEditor.PopColorStyle();
        Assert.Equal(1u, c[(int)NodesCol.Link]);
        NodeEditor.PopColorStyle();
        NodeEditor.PopColorStyle();
        Assert.Equal(link, c[(int)NodesCol.Link]);
        Assert.Equal(0xB4FA9635u, c[(int)NodesCol.Pin]);
    });

    [Fact]
    public void PushedStyleValuesComeBack() => WithContext(_ =>
    {
        NodesStyle s = NodeEditor.GetStyle();
        NodeEditor.PushStyleVar(NodesStyleVar.LinkThickness, 7f);
        NodeEditor.PushStyleVar(NodesStyleVar.NodePadding, new Vector2(1, 2));
        NodeEditor.PushStyleVar(NodesStyleVar.PinOffset, -3f);
        Assert.Equal((7f, new Vector2(1, 2), -3f), (s.LinkThickness, s.NodePadding, s.PinOffset));
        NodeEditor.PopStyleVar();
        Assert.Equal(0f, s.PinOffset);
        NodeEditor.PopStyleVar(2);
        Assert.Equal((3f, new Vector2(8, 8)), (s.LinkThickness, s.NodePadding));
        NodeEditor.PushStyleVar(NodesStyleVar.LinkOutlineThickness, 1.5f);
        Assert.Equal(1.5f, s.LinkOutlineThickness);
        NodeEditor.PopStyleVar();
        Assert.Equal(0f, s.LinkOutlineThickness);

        // Every variable has a home of the right kind.
        for (var v = NodesStyleVar.GridSpacing; v < NodesStyleVar.Count; v++)
        {
            bool vector = v is NodesStyleVar.NodePadding or NodesStyleVar.MiniMapPadding or NodesStyleVar.MiniMapOffset;
            s.FloatVar(v, out bool isFloat);
            s.VectorVar(v, out bool isVector);
            Assert.Equal((!vector, vector), (isFloat, isVector));
        }
    });

#if DEBUG
    /// <summary>Pushing a float for a vector (or the reverse) is misuse that
    /// imnodes asserts on; it pushes nothing.</summary>
    [Fact]
    public void PushingTheWrongKindOfValueThrowsInDebug() => WithContext(_ =>
    {
        NodesStyle s = NodeEditor.GetStyle();
        Assert.Throws<InvalidOperationException>(() => NodeEditor.PushStyleVar(NodesStyleVar.NodePadding, 1f));
        Assert.Throws<InvalidOperationException>(() => NodeEditor.PushStyleVar(NodesStyleVar.GridSpacing, Vector2.One));
        Assert.Equal((new Vector2(8, 8), 24f), (s.NodePadding, s.GridSpacing));
        Assert.Throws<InvalidOperationException>(() => NodeEditor.PopStyleVar());
        Assert.Throws<InvalidOperationException>(NodeEditor.PopColorStyle);
        Assert.Throws<InvalidOperationException>(NodeEditor.PopAttributeFlag);
    });
#endif

    [Fact]
    public void AttributeFlagsAccumulateAndPopBack() => WithContext(g =>
    {
        NodeEditor.PushAttributeFlag(AttributeFlags.EnableLinkDetachWithDragClick);
        NodeEditor.PushAttributeFlag(AttributeFlags.EnableLinkCreationOnSnap);
        Assert.Equal(
            AttributeFlags.EnableLinkDetachWithDragClick | AttributeFlags.EnableLinkCreationOnSnap,
            g.CurrentAttributeFlags);
        NodeEditor.PopAttributeFlag();
        Assert.Equal(AttributeFlags.EnableLinkDetachWithDragClick, g.CurrentAttributeFlags);
        NodeEditor.PopAttributeFlag();
        Assert.Equal(AttributeFlags.None, g.CurrentAttributeFlags);
        Assert.Single(g.AttributeFlagStack);
    });

    [Fact]
    public void NodePositionsConvertBetweenSpaces() => WithContext(g =>
    {
        NodeEditor.SetNodeGridSpacePos(5, new Vector2(100, 50));
        NodeEditor.EditorContextResetPanning(new Vector2(-30, 20));
        g.CanvasOriginScreenSpace = new Vector2(10, 40);

        Assert.Equal(new Vector2(100, 50), NodeEditor.GetNodeGridSpacePos(5));
        Assert.Equal(new Vector2(70, 70), NodeEditor.GetNodeEditorSpacePos(5));
        Assert.Equal(new Vector2(80, 110), NodeEditor.GetNodeScreenSpacePos(5));
        Assert.Equal(new Vector2(-30, 20), NodeEditor.EditorContextGetPanning());

        NodeEditor.SetNodeScreenSpacePos(5, new Vector2(80, 110));
        Assert.Equal(new Vector2(100, 50), NodeEditor.GetNodeGridSpacePos(5));
        NodeEditor.SetNodeEditorSpacePos(5, new Vector2(0, 0));
        Assert.Equal(new Vector2(30, -20), NodeEditor.GetNodeGridSpacePos(5));

        // A node not drawn yet has no size.
        Assert.Equal(Vector2.Zero, NodeEditor.GetNodeDimensions(5));

        NodeEditor.EditorContextMoveToNode(5);
        Assert.Equal(new Vector2(-30, 20), NodeEditor.EditorContextGetPanning());
    });

    /// <summary>imnodes' <c>SnapOriginToGrid</c>: to the nearest grid point
    /// in each direction, measured from zero, only with snapping on.</summary>
    [Theory]
    [InlineData(13f, -13f, 24f, -24f)]
    [InlineData(11f, -11f, 0f, 0f)]
    [InlineData(36f, 59.5f, 48f, 48f)]
    [InlineData(-36f, 60f, -48f, 72f)]
    public void SnappingMovesToTheNearestGridPoint(float x, float y, float sx, float sy) => WithContext(_ =>
    {
        NodeEditor.SetNodeGridSpacePos(1, new Vector2(x, y));
        NodeEditor.SnapNodeToGrid(1);
        Assert.Equal(new Vector2(x, y), NodeEditor.GetNodeGridSpacePos(1));

        NodeEditor.GetStyle().Flags |= NodesStyleFlags.GridSnapping;
        NodeEditor.SnapNodeToGrid(1);
        Assert.Equal(new Vector2(sx, sy), NodeEditor.GetNodeGridSpacePos(1));
    });

    [Fact]
    public void EachEditorContextKeepsItsOwnNodesAndPanning() => WithContext(g =>
    {
        EditorContext first = g.EditorCtx!;
        EditorContext second = NodeEditor.EditorContextCreate();
        NodeEditor.SetNodeGridSpacePos(1, new Vector2(1, 1));
        NodeEditor.EditorContextResetPanning(new Vector2(9, 9));

        NodeEditor.EditorContextSet(second);
        Assert.Equal(Vector2.Zero, NodeEditor.EditorContextGetPanning());
        NodeEditor.SetNodeGridSpacePos(1, new Vector2(2, 2));

        NodeEditor.EditorContextSet(first);
        Assert.Equal(new Vector2(1, 1), NodeEditor.GetNodeGridSpacePos(1));
        Assert.Equal(new Vector2(9, 9), NodeEditor.EditorContextGetPanning());
        NodeEditor.EditorContextFree(second);
    });

    /// <summary>The selection keeps its order, and taking one out moves the
    /// last selected into its place, as ImGui's <c>find_erase_unsorted</c>
    /// does.</summary>
    [Fact]
    public void TheSelectionKeepsImnodesOrder() => WithContext(g =>
    {
        foreach (int id in new[] { 10, 20, 30, 40 })
            NodeEditor.SetNodeGridSpacePos(id, Vector2.Zero);
        NodeEditor.SelectNode(10);
        NodeEditor.SelectNode(20);
        NodeEditor.SelectNode(30);
        NodeEditor.SelectNode(40);
        Assert.Equal(4, NodeEditor.NumSelectedNodes());

        NodeEditor.ClearNodeSelection(20);
        Span<int> ids = stackalloc int[3];
        NodeEditor.GetSelectedNodes(ids);
        Assert.Equal([10, 40, 30], ids.ToArray());
        Assert.False(NodeEditor.IsNodeSelected(20));
        Assert.True(NodeEditor.IsNodeSelected(40));
        Assert.False(NodeEditor.IsNodeSelected(99));

        NodeEditor.ClearNodeSelection();
        Assert.Equal(0, NodeEditor.NumSelectedNodes());

        // Links, made the way Link() makes them.
        EditorContext editor = g.EditorCtx!;
        ObjectPools.FindOrCreateIndex(editor.Links, 7);
        ObjectPools.FindOrCreateIndex(editor.Links, 8);
        NodeEditor.SelectLink(8);
        NodeEditor.SelectLink(7);
        Span<int> links = stackalloc int[2];
        NodeEditor.GetSelectedLinks(links);
        Assert.Equal([8, 7], links.ToArray());
        NodeEditor.ClearLinkSelection(8);
        Assert.Equal((1, true, false), (NodeEditor.NumSelectedLinks(), NodeEditor.IsLinkSelected(7), NodeEditor.IsLinkSelected(8)));
        NodeEditor.ClearLinkSelection();
        Assert.Equal(0, NodeEditor.NumSelectedLinks());
    });

    [Fact]
    public void AQuietFrameReportsNothing() => WithContext(_ =>
    {
        Assert.False(NodeEditor.IsNodeHovered(out int node));
        Assert.False(NodeEditor.IsLinkHovered(out int link));
        Assert.False(NodeEditor.IsPinHovered(out int pin));
        Assert.False(NodeEditor.IsLinkStarted(out int started));
        Assert.False(NodeEditor.IsLinkDropped());
        Assert.False(NodeEditor.IsLinkCreated(out int from, out int to));
        Assert.False(NodeEditor.IsLinkDestroyed(out int destroyed));
        Assert.False(NodeEditor.IsAnyAttributeActive(out int active));
        Assert.Equal([0, 0, 0, 0, 0, 0, 0, 0], new[] { node, link, pin, started, from, to, destroyed, active });
    });

    /// <summary>A made link reports its output end first, whichever end the
    /// drag started from; with the nodes too.</summary>
    [Fact]
    public void AMadeLinkReportsItsOutputFirst() => WithContext(g =>
    {
        EditorContext editor = g.EditorCtx!;
        int nodeA = ObjectPools.FindOrCreateNodeIndex(editor, 100);
        int nodeB = ObjectPools.FindOrCreateNodeIndex(editor, 200);
        int input = ObjectPools.FindOrCreateIndex(editor.Pins, 11);
        int output = ObjectPools.FindOrCreateIndex(editor.Pins, 22);
        editor.Pins.Pool[input].Type = AttributeType.Input;
        editor.Pins.Pool[input].ParentNodeIdx = nodeA;
        editor.Pins.Pool[output].Type = AttributeType.Output;
        editor.Pins.Pool[output].ParentNodeIdx = nodeB;

        // Dragged from the input to the output, released.
        editor.ClickInteraction.LinkCreation.StartPinIdx = input;
        editor.ClickInteraction.LinkCreation.EndPinIdx = output;
        editor.ClickInteraction.Type = ClickInteractionType.None;
        g.UIState = UIState.LinkStarted | UIState.LinkCreated;

        Assert.True(NodeEditor.IsLinkCreated(out int from, out int to, out bool snap));
        Assert.Equal((22, 11, false), (from, to, snap));
        Assert.True(NodeEditor.IsLinkCreated(out int fromNode, out from, out int toNode, out to));
        Assert.Equal((200, 22, 100, 11), (fromNode, from, toNode, to));
        Assert.True(NodeEditor.IsLinkStarted(out int started));
        Assert.Equal(11, started);

        // Still dragging: made on snap.
        editor.ClickInteraction.Type = ClickInteractionType.LinkCreation;
        Assert.True(NodeEditor.IsLinkCreated(out _, out _, out snap));
        Assert.True(snap);

        // A detached link dropped counts unless asked not to.
        g.UIState = UIState.LinkDropped;
        editor.ClickInteraction.LinkCreation.Type = LinkCreationType.FromDetach;
        Assert.True(NodeEditor.IsLinkDropped(out int dropped));
        Assert.Equal(11, dropped);
        Assert.False(NodeEditor.IsLinkDropped(includingDetachedLinks: false));
    });
}
