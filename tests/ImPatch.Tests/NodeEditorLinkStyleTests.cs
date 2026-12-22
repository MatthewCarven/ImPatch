using System.Numerics;
using ImPatch;
using Hexa.NET.ImGui;

namespace ImPatch.Tests;

/// <summary>
/// The wire looks the library adds to imnodes
/// (docs/cable-features.md#link-thickness-and-outline), headless, read off
/// the draw lists ImGui renders. Each link takes its thickness at
/// <see cref="NodeEditor.Link"/>, as it takes its colours, so a value pushed
/// around one link draws that link alone thicker; and a link can have an
/// outline, its curve drawn wider under it in a colour of its own, so a link
/// the colour of the canvas still shows. Three nodes stand in a row, each
/// with its input and output pins on one line, so the links between them run
/// straight across: a link's vertices then span its thickness (plus ImGui's
/// fixed anti-aliasing fringe) from top to bottom, and the differences
/// between two such spans are exact. Every colour here is one nothing else
/// draws, so a colour picks out one link's curve or outline.
/// </summary>
[Collection(ImGuiContextCollection.Name)]
public sealed class NodeEditorLinkStyleTests
{
    /// <summary>ImGui sets a line's edges off by a normal it scales with the
    /// processor's approximate reciprocal square root (<c>ImRsqrt</c>), a
    /// little off unit length: a 27 px difference in thickness came out at
    /// 27.0022 px. Every mistake these tests look for is half a pixel or
    /// more.</summary>
    private const float Tolerance = 0.01f;

    /// <summary>Where the mouse waits between scenes: on the display, off
    /// the host window.</summary>
    private static readonly Vector2 Rest = new(795, 595);

    private static uint Col(byte r, byte g, byte b, byte a = 255) => ((uint)a << 24) | ((uint)b << 16) | ((uint)g << 8) | r;

    private static readonly uint LinkA = Col(250, 10, 1), LinkB = Col(10, 250, 2);
    private static readonly uint HoverA = Col(3, 10, 250), SelectA = Col(250, 250, 4);
    private static readonly uint OutlineA = Col(5, 250, 250), OutlineB = Col(250, 6, 250);
    private static readonly uint StyleOutline = Col(120, 7, 60), StyleLink = Col(60, 120, 8);
    private static readonly uint MiniMapLink = Col(9, 60, 120);
    private static readonly uint OutlineHoverA = Col(11, 130, 70), OutlineSelectA = Col(70, 12, 130);

    // ----- thickness per link -----

    /// <summary>
    /// A thickness pushed around one link draws that link alone at it: the
    /// link beside it, submitted after the pop, keeps the style's 3 px.
    /// </summary>
    [Fact]
    public void ALinkTakesTheThicknessPushedAroundIt()
    {
        using var bench = Bench.Row();
        bench.Looks[1] = new Look(LinkA, Thickness: 9f);
        bench.Looks[2] = new Look(LinkB);
        bench.Frame(Rest, false);

        Band a = bench.Band(LinkA), b = bench.Band(LinkB);
        Assert.True(a.Count > 0 && b.Count > 0, "a link drew nothing");
        Assert.Equal(6f, a.Height - b.Height, Tolerance);
        Assert.Equal(3f, NodeEditor.GetStyle().LinkThickness);
    }

    /// <summary>
    /// The thickness is the one current at <see cref="NodeEditor.Link"/>, not
    /// when the editor ends (where imnodes read it, for every link): a style
    /// changed between the links and the end draws neither link differently.
    /// </summary>
    [Fact]
    public void TheThicknessIsTheOneCurrentAtLinkNotAtTheEditorsEnd()
    {
        using var bench = Bench.Row();
        bench.Looks[1] = new Look(LinkA);
        bench.Looks[2] = new Look(LinkB, Thickness: 5f);
        bench.Frame(Rest, false);
        float a = bench.Band(LinkA).Height, b = bench.Band(LinkB).Height;

        bench.BeforeEnd = () => NodeEditor.GetStyle().LinkThickness = 11f;
        bench.AfterEnd = () => NodeEditor.GetStyle().LinkThickness = 3f;
        bench.Frame(Rest, false);
        Assert.Equal(a, bench.Band(LinkA).Height, Tolerance);
        Assert.Equal(b, bench.Band(LinkB).Height, Tolerance);
        Assert.Equal(2f, b - a, Tolerance);
    }

    /// <summary>
    /// The minimap draws each link at its own thickness, scaled: a link
    /// pushed thicker is thicker there too (imnodes scaled the style's).
    /// </summary>
    [Fact]
    public void TheMiniMapScalesEachLinksOwnThickness()
    {
        using var bench = Bench.Row();
        bench.MiniMap = true;
        bench.Looks[1] = new Look(LinkA);
        bench.Frame(Rest, false);
        bench.Frame(Rest, false);
        Band thin = bench.Band(MiniMapLink);
        float canvasThin = bench.Band(LinkA).Height;

        bench.Looks[1] = new Look(LinkA, Thickness: 30f);
        bench.Frame(Rest, false);
        Band thick = bench.Band(MiniMapLink);

        Assert.True(thin.Count > 0, "the minimap drew no link");
        Assert.True(thick.Height > thin.Height + 2f,
            $"the minimap's link spans {thin.Height} px at 3 px and {thick.Height} px at 30 px");
        // The canvas's own link, for scale: 27 px thicker.
        Assert.Equal(27f, bench.Band(LinkA).Height - canvasThin, Tolerance);
    }

    // ----- the outline -----

    /// <summary>
    /// With an outline, a link is drawn twice: first its curve in the outline
    /// colour, wider by the outline thickness on each side, then the curve
    /// itself over it. Both run the same length.
    /// </summary>
    [Fact]
    public void AnOutlineIsDrawnUnderItsLinkWiderOnEachSide()
    {
        using var bench = Bench.Row();
        bench.Looks[1] = new Look(LinkA, Thickness: 4f, Outline: OutlineA, OutlineThickness: 1f);
        bench.Looks[2] = new Look(LinkB, Outline: OutlineB, OutlineThickness: 3f);
        bench.Frame(Rest, false);

        Band a = bench.Band(LinkA), outlineA = bench.Band(OutlineA);
        Band b = bench.Band(LinkB), outlineB = bench.Band(OutlineB);
        Assert.True(outlineA.Count > 0 && outlineB.Count > 0, "an outline drew nothing");
        Assert.Equal(2f, outlineA.Height - a.Height, Tolerance);
        Assert.Equal(6f, outlineB.Height - b.Height, Tolerance);
        Assert.Equal(1f, a.Height - b.Height, Tolerance);
        Assert.Equal(a.MinX, outlineA.MinX, Tolerance);
        Assert.Equal(a.MaxX, outlineA.MaxX, Tolerance);
        Assert.Equal(a.MidY, outlineA.MidY, Tolerance);
        // Under the link: each outline drawn before its link, and each link
        // whole before the next.
        Assert.True(outlineA.Last < a.First, "link 1's outline was drawn over it");
        Assert.True(a.Last < outlineB.First && outlineB.Last < b.First, "the links were not drawn one after the other");
    }

    /// <summary>
    /// The defaults draw no outline, whatever its colour, and a link pushed
    /// an outline thickness of zero draws exactly as one left alone: the
    /// library's defaults draw as imnodes.
    /// </summary>
    [Fact]
    public void NoOutlineByDefault()
    {
        using var bench = Bench.Row();
        bench.Looks[1] = new Look(LinkA, Outline: OutlineA);
        bench.Looks[2] = new Look(LinkB);
        bench.Frame(Rest, false);
        bench.Frame(Rest, false);
        Assert.True(bench.Band(LinkA).Count > 0, "link 1 drew nothing");
        Assert.Equal(0, bench.Band(OutlineA).Count);
        string alone = bench.Vertices();

        bench.Looks[1] = new Look(LinkA, Outline: OutlineA, OutlineThickness: 0f);
        bench.Frame(Rest, false);
        Assert.Equal(alone, bench.Vertices());
    }

    /// <summary>
    /// A hovered link changes colour and a selected one too; neither loses
    /// its outline or its thickness.
    /// </summary>
    [Fact]
    public void HoveredAndSelectedLinksKeepTheirOutlineAndThickness()
    {
        using var bench = Bench.Row();
        bench.Looks[1] = new Look(LinkA, Thickness: 5f, Outline: OutlineA, OutlineThickness: 2f, Hovered: HoverA, Selected: SelectA);
        bench.Frame(Rest, false);
        bench.Frame(Rest, false);
        Band at = bench.Band(LinkA);
        Vector2 middle = bench.Middle(1);

        bench.Frame(middle, false);
        Assert.Equal(0, bench.Band(LinkA).Count);
        Band hovered = bench.Band(HoverA);
        Assert.True(hovered.Count > 0, "the link was not drawn hovered");
        Assert.Equal(at.Height, hovered.Height, Tolerance);
        Assert.Equal(4f, bench.Band(OutlineA).Height - hovered.Height, Tolerance);

        bench.Frame(middle, true);
        bench.Frame(middle, false);
        bench.Frame(Rest, false);
        Band selected = bench.Band(SelectA);
        Assert.True(selected.Count > 0, "the link was not drawn selected");
        Assert.Equal(at.Height, selected.Height, Tolerance);
        Assert.Equal(4f, bench.Band(OutlineA).Height - selected.Height, Tolerance);
    }

    /// <summary>
    /// Each state takes its own outline colour, as it takes its own colour:
    /// the outline pushed for hovering shows only while the link is hovered,
    /// the one for selection only while it is selected, each at the same
    /// width; the link's own outline otherwise. So an app can give a black
    /// link that turns grey on hover a light outline at rest and a dark one
    /// hovered.
    /// </summary>
    [Fact]
    public void EachStateTakesItsOwnOutline()
    {
        using var bench = Bench.Row();
        bench.Looks[1] = new Look(LinkA, Thickness: 5f, Outline: OutlineA, OutlineThickness: 2f, Hovered: HoverA, Selected: SelectA,
            OutlineHovered: OutlineHoverA, OutlineSelected: OutlineSelectA);
        bench.Frame(Rest, false);
        bench.Frame(Rest, false);
        Band rest = bench.Band(OutlineA);
        Assert.True(rest.Count > 0, "the link's outline drew nothing at rest");
        Assert.Equal(0, bench.Band(OutlineHoverA).Count);
        Assert.Equal(0, bench.Band(OutlineSelectA).Count);
        Vector2 middle = bench.Middle(1);

        bench.Frame(middle, false);
        Band hovered = bench.Band(OutlineHoverA);
        Assert.True(bench.Band(HoverA).Count > 0, "the link was not drawn hovered");
        Assert.True(hovered.Count > 0, "the hovered link's outline is not the hover outline");
        Assert.Equal(0, bench.Band(OutlineA).Count);
        Assert.Equal(0, bench.Band(OutlineSelectA).Count);
        Assert.Equal(rest.Height, hovered.Height, Tolerance);
        Assert.True(hovered.Last < bench.Band(HoverA).First, "the hover outline was drawn over the link");

        bench.Frame(middle, true);
        bench.Frame(middle, false);
        bench.Frame(Rest, false);
        Band selected = bench.Band(OutlineSelectA);
        Assert.True(bench.Band(SelectA).Count > 0, "the link was not drawn selected");
        Assert.True(selected.Count > 0, "the selected link's outline is not the selection outline");
        Assert.Equal(0, bench.Band(OutlineA).Count);
        Assert.Equal(0, bench.Band(OutlineHoverA).Count);
        Assert.Equal(rest.Height, selected.Height, Tolerance);

        // Selected and hovered: selection wins, as it does for the colour.
        bench.Frame(middle, false);
        Assert.True(bench.Band(OutlineSelectA).Count > 0 && bench.Band(OutlineHoverA).Count == 0,
            "a selected link under the mouse lost its selection outline");
    }

    /// <summary>
    /// The link being made is drawn when the editor ends, in the style as it
    /// is then: its colour, thickness and outline.
    /// </summary>
    [Fact]
    public void TheLinkBeingMadeTakesTheStyleAtTheEditorsEnd()
    {
        using var bench = Bench.Row();
        var style = NodeEditor.GetStyle();
        style.Colors[(int)ImPatchCol.Link] = StyleLink;
        style.Colors[(int)ImPatchCol.LinkOutline] = StyleOutline;
        style.LinkThickness = 5f;
        style.LinkOutlineThickness = 2f;
        bench.Frame(Rest, false);
        bench.Frame(Rest, false);
        Vector2 pin = bench.OutPin(1);
        Vector2 to = new(pin.X + 120, pin.Y);

        bench.Frame(pin, false);
        bench.Frame(pin, true);
        bench.Frame(to, true);
        Band drawn = bench.Band(StyleLink), outline = bench.Band(StyleOutline);
        Assert.True(drawn.Count > 0 && outline.Count > 0, "the link being made, or its outline, drew nothing");
        Assert.Equal(4f, outline.Height - drawn.Height, Tolerance);
        Assert.True(outline.Last < drawn.First, "the outline was drawn over the link being made");

        // Thinner, no outline: the style's at the end.
        style.LinkThickness = 2f;
        style.LinkOutlineThickness = 0f;
        bench.Frame(to, true);
        Assert.Equal(0, bench.Band(StyleOutline).Count);
        Assert.Equal(3f, drawn.Height - bench.Band(StyleLink).Height, Tolerance);
        bench.Frame(to, false);
    }

    // ----- allocation -----

    /// <summary>
    /// Warm frames allocate nothing (the library's rule:
    /// docs/frame-and-threads.md#allocation) with thicknesses and outlines
    /// pushed per link, hovered, selected and a link being made with an
    /// outline.
    /// </summary>
    [Fact]
    public void WarmFramesAllocateNothing()
    {
        using var bench = Bench.Row();
        NodeEditor.GetStyle().LinkOutlineThickness = 1f;
        bench.MiniMap = true;
        bench.Looks[1] = new Look(LinkA, Thickness: 4f, Outline: OutlineA, OutlineThickness: 1f, Hovered: HoverA, Selected: SelectA,
            OutlineHovered: OutlineHoverA, OutlineSelected: OutlineSelectA);
        bench.Looks[2] = new Look(LinkB, Thickness: 2f, Outline: OutlineB, OutlineThickness: 2f);
        bench.Frame(Rest, false);
        bench.Frame(Rest, false);
        Vector2 middle = bench.Middle(1), pin = bench.OutPin(2), away = pin + new Vector2(80, 40);
        Vector2[] mouse = [middle, middle, middle, Rest, pin, pin, away, away, Rest];
        bool[] left = [false, true, false, false, false, true, true, false, false];

        long warm = 0;
        for (int pass = 0; pass < 5; pass++)
        {
            for (int i = 0; i < mouse.Length; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                bench.Frame(mouse[i], left[i]);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (pass >= 3)
                {
                    warm += bytes;
                }
            }
        }
        Assert.Equal(0, warm);
    }

    /// <summary>How a link is submitted: its colours, and the thickness,
    /// outline colours and outline thickness pushed around it (none when
    /// null).</summary>
    private readonly record struct Look(
        uint Color, float? Thickness = null, uint? Outline = null, float? OutlineThickness = null,
        uint? Hovered = null, uint? Selected = null, uint? OutlineHovered = null, uint? OutlineSelected = null);

    /// <summary>The vertices of one colour (alpha aside, so the fringe counts
    /// too): how many, their extent, and where the first and last fall in
    /// the frame's vertex order.</summary>
    private readonly record struct Band(int Count, float MinX, float MaxX, float MinY, float MaxY, long First, long Last)
    {
        public float Height => MaxY - MinY;

        public float MidY => (MinY + MaxY) * 0.5f;
    }

    /// <summary>
    /// A host window with the node editor in it and three nodes in a row,
    /// each with an input and an output pin on one line, linked 1 to 2
    /// (link 1) and 2 to 3 (link 2) as <see cref="Looks"/> says; one frame at
    /// a time, the rendered vertices kept.
    /// </summary>
    private sealed class Bench : IDisposable
    {
        private static readonly Vector2 HostPos = new(20, 20), HostSize = new(760, 560);

        private readonly ImGuiContextPtr _gui;
        private readonly ImPatchContext _nodes;
        private readonly EditorContext _editor;
        private readonly Vector2[] _rowMin = new Vector2[4], _rowMax = new Vector2[4];
        private readonly Vector2[] _pos = new Vector2[4], _size = new Vector2[4];
        private readonly List<(long Order, Vector2 Pos, uint Col)> _vertices = [];

        /// <summary>Links 1 and 2, or null for a link not submitted.</summary>
        public readonly Look?[] Looks = new Look?[3];

        public bool MiniMap;

        /// <summary>Run after the links, before the editor ends; and after
        /// it ends.</summary>
        public Action? BeforeEnd, AfterEnd;

        private Bench()
        {
            _gui = HeadlessImGui.Create(new Vector2(800, 600));
            _nodes = NodeEditor.CreateContext();
            NodeEditor.SetCurrentContext(_nodes);
            _editor = NodeEditor.EditorContextCreate();
            NodeEditor.EditorContextSet(_editor);
            NodeEditor.GetStyle().Colors[(int)ImPatchCol.MiniMapLink] = MiniMapLink;
        }

        /// <summary>The three nodes at one height, 260 apart, drawn for two
        /// frames with no links, so they and their pins are laid out.</summary>
        public static Bench Row()
        {
            var bench = new Bench();
            for (int id = 1; id <= 3; id++)
            {
                NodeEditor.SetNodeGridSpacePos(id, new Vector2(40 + 260 * (id - 1), 200));
            }
            bench.Frame(Rest, false);
            bench.Frame(Rest, false);
            return bench;
        }

        public void MakeCurrent()
        {
            ImGui.SetCurrentContext(_gui);
            NodeEditor.SetCurrentContext(_nodes);
            NodeEditor.EditorContextSet(_editor);
        }

        /// <summary>The output pin's centre, as imnodes places it: on the
        /// node's right edge, level with its line.</summary>
        public Vector2 OutPin(int id) => new(_pos[id].X + _size[id].X, (_rowMin[id].Y + _rowMax[id].Y) * 0.5f);

        public Vector2 InPin(int id) => new(_pos[id].X, (_rowMin[id].Y + _rowMax[id].Y) * 0.5f);

        /// <summary>Halfway along link <paramref name="link"/>, which runs
        /// straight from node <paramref name="link"/> to the next.</summary>
        public Vector2 Middle(int link) => (OutPin(link) + InPin(link + 1)) * 0.5f;

        public Band Band(uint color)
        {
            int count = 0;
            float minX = float.MaxValue, maxX = -float.MaxValue, minY = float.MaxValue, maxY = -float.MaxValue;
            long first = long.MaxValue, last = -1;
            foreach (var (order, pos, col) in _vertices)
            {
                if ((col & 0x00FFFFFFu) != (color & 0x00FFFFFFu)) continue;
                count++;
                minX = MathF.Min(minX, pos.X);
                maxX = MathF.Max(maxX, pos.X);
                minY = MathF.Min(minY, pos.Y);
                maxY = MathF.Max(maxY, pos.Y);
                first = Math.Min(first, order);
                last = Math.Max(last, order);
            }
            return new Band(count, minX, maxX, minY, maxY, first, last);
        }

        /// <summary>Every vertex of the last frame, as text.</summary>
        public string Vertices() =>
            string.Join('\n', _vertices.Select(v => $"{v.Order} {v.Pos.X:R} {v.Pos.Y:R} {v.Col:X8}"));

        public void Frame(Vector2 mouse, bool left)
        {
            MakeCurrent();
            var io = ImGui.GetIO();
            io.AddMousePosEvent(mouse.X, mouse.Y);
            io.AddMouseButtonEvent(0, left);
            ImGui.NewFrame();
            ImGui.SetNextWindowPos(HostPos);
            ImGui.SetNextWindowSize(HostSize);
            ImGui.Begin("host",
                ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings |
                ImGuiWindowFlags.NoBringToFrontOnFocus);
            NodeEditor.BeginNodeEditor();
            for (int id = 1; id <= 3; id++)
            {
                NodeEditor.BeginNode(id);
                NodeEditor.BeginInputAttribute(id * 10);
                ImGui.TextUnformatted("< in");
                NodeEditor.EndInputAttribute();
                _rowMin[id] = ImGui.GetItemRectMin();
                _rowMax[id] = ImGui.GetItemRectMax();
                ImGui.SameLine();
                NodeEditor.BeginOutputAttribute(id * 10 + 1);
                ImGui.TextUnformatted("out >");
                NodeEditor.EndOutputAttribute();
                NodeEditor.EndNode();
            }
            for (int link = 1; link <= 2; link++)
            {
                if (Looks[link] is not Look look) continue;
                NodeEditor.PushColorStyle(ImPatchCol.Link, look.Color);
                NodeEditor.PushColorStyle(ImPatchCol.LinkHovered, look.Hovered ?? look.Color);
                NodeEditor.PushColorStyle(ImPatchCol.LinkSelected, look.Selected ?? look.Color);
                int pushedVars = 0, pushedColours = 3;
                if (look.Outline is uint outline)
                {
                    NodeEditor.PushColorStyle(ImPatchCol.LinkOutline, outline);
                    // One outline in every state, unless a state has its own.
                    NodeEditor.PushColorStyle(ImPatchCol.LinkOutlineHovered, look.OutlineHovered ?? outline);
                    NodeEditor.PushColorStyle(ImPatchCol.LinkOutlineSelected, look.OutlineSelected ?? outline);
                    pushedColours += 3;
                }
                if (look.Thickness is float thickness)
                {
                    NodeEditor.PushStyleVar(ImPatchStyleVar.LinkThickness, thickness);
                    pushedVars++;
                }
                if (look.OutlineThickness is float outlineThickness)
                {
                    NodeEditor.PushStyleVar(ImPatchStyleVar.LinkOutlineThickness, outlineThickness);
                    pushedVars++;
                }
                NodeEditor.Link(link, link * 10 + 1, (link + 1) * 10);
                NodeEditor.PopStyleVar(pushedVars);
                for (int i = 0; i < pushedColours; i++) NodeEditor.PopColorStyle();
            }
            if (MiniMap)
            {
                NodeEditor.MiniMap(0.2f, MiniMapLocation.BottomRight);
            }
            BeforeEnd?.Invoke();
            NodeEditor.EndNodeEditor();
            AfterEnd?.Invoke();
            ImGui.End();
            ImGui.Render();
            for (int id = 1; id <= 3; id++)
            {
                _pos[id] = NodeEditor.GetNodeScreenSpacePos(id);
                _size[id] = NodeEditor.GetNodeDimensions(id);
            }
            _vertices.Clear();
            var data = ImGui.GetDrawData();
            for (int l = 0; l < data.CmdListsCount; l++)
            {
                ImDrawListPtr list = data.CmdLists[l];
                for (int v = 0; v < list.VtxBuffer.Size; v++)
                {
                    var vert = list.VtxBuffer[v];
                    _vertices.Add((((long)l << 32) | (uint)v, vert.Pos, vert.Col));
                }
            }
        }

        public void Dispose()
        {
            MakeCurrent();
            NodeEditor.DestroyContext(_nodes);
            NodeEditor.SetCurrentContext(null);
            ImGui.DestroyContext(_gui);
        }
    }
}
