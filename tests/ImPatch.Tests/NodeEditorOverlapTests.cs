using System.Numerics;
using CSharpSynthRack.Nodes;
using CSharpSynthRack.Tests.App;
using Hexa.NET.ImGui;

namespace CSharpSynthRack.Tests.Nodes;

/// <summary>
/// The library's two departures from imnodes (plan step N2, editor-design
/// §8), headless, frame by frame. Where nodes overlap, the topmost node under
/// the mouse takes it: <see cref="NodeEditor.GetNodeSubmissionOrder"/> gives
/// the order to begin nodes in, top first, and each node, once ended, holds
/// the mouse wherever it lies over a node below, so no control of a node
/// below takes a press meant for the node above. And the canvas counts the
/// mouse as its own only while its window is hovered (or while a press begun
/// on it is held), not while it merely has the focus, so a press on another
/// window over it is that window's alone. Each node here has an input pin, a
/// button, an empty area and an output pin; the tests place the nodes from
/// what the first frame laid out, so they don't depend on the font's metrics.
/// </summary>
[Collection(ImGuiContextCollection.Name)]
public sealed class NodeEditorOverlapTests
{
    /// <summary>Where the mouse waits between scenes: on the display, off
    /// the host window.</summary>
    private static readonly Vector2 Rest = new(795, 595);

    private static Vector2 Centre(Vector2 min, Vector2 max) => (min + max) * 0.5f;

    private static bool Inside(Vector2 min, Vector2 max, Vector2 p) =>
        p.X >= min.X && p.X < max.X && p.Y >= min.Y && p.Y < max.Y;

    // ----- the submission order -----

    [Fact]
    public void NewNodesComeFirstThenTheRestFromTheTopDown()
    {
        using var bench = new Bench();
        bench.Show(1, new Vector2(40, 40));
        bench.Show(2, new Vector2(300, 40));
        bench.Show(3, new Vector2(40, 260));
        bench.Frame(Rest, false);

        // Placed in id order, so 3 is on top; 4 and 9 are new.
        Assert.Equal([0, 3, 2, 1], bench.Order(4, 1, 2, 3));
        Assert.Equal([2, 1, 0], bench.Order(1, 2, 3));
        Assert.Equal([1, 0, 2], bench.Order(3, 9, 1));
        Assert.Equal([0, 1, 2], bench.Order(3, 2, 1));
        Assert.Equal([1, 0], bench.Order(1, 3));
    }

    [Fact]
    public void AClickedNodeComesFirstAndANodeGoneAFrameComesBackFirst()
    {
        using var bench = new Bench();
        bench.Show(1, new Vector2(40, 40));
        bench.Show(2, new Vector2(300, 40));
        bench.Show(3, new Vector2(40, 260));
        bench.Frame(Rest, false);
        bench.Frame(Rest, false);

        bench.Click(bench.SpacerCentre(1));
        Assert.Equal([0, 2, 1], bench.Order(1, 2, 3));

        bench.Hide(3);
        bench.Frame(Rest, false);
        Assert.Equal([2, 0, 1], bench.Order(1, 2, 3));
    }

    // ----- the top node holds the mouse over the nodes below -----

    /// <summary>
    /// The top node's empty area lies over the button of the node below.
    /// Begun top first, the press there is the top node's: the button behind
    /// never takes it, and the top node is selected and dragged.
    /// </summary>
    [Fact]
    public void BegunTopFirstTheTopNodesEmptyAreaKeepsAPressFromTheButtonBehind()
    {
        using var bench = new Bench();
        Vector2 p = bench.EmptyAreaOfTwoOverButtonOfOne();
        Vector2 one = bench.Pos(1), two = bench.Pos(2);

        bench.Frame(p, false);
        bench.Frame(p, true);
        Assert.False(bench.ButtonActive[1], "the button behind took the press");
        bench.Frame(p + new Vector2(30, 20), true);
        Assert.False(bench.ButtonActive[1], "the button behind took the drag");
        bench.Frame(p + new Vector2(30, 20), false);

        Assert.True(bench.Selected(2), "the top node was not selected");
        Assert.False(bench.Selected(1), "the node behind was selected");
        Assert.Equal(two + new Vector2(30, 20), bench.Pos(2));
        Assert.Equal(one, bench.Pos(1));
    }

    /// <summary>
    /// Begun bottom first (the order imnodes leaves to the app), the same
    /// press is the button's, as in imnodes: a node submitted first takes the
    /// mouse first, and the hold changes nothing.
    /// </summary>
    [Fact]
    public void BegunBottomFirstTheButtonBehindTakesThePressAsInImnodes()
    {
        using var bench = new Bench { TopFirst = false };
        Vector2 p = bench.EmptyAreaOfTwoOverButtonOfOne();

        bench.Frame(p, false);
        bench.Frame(p, true);
        Assert.True(bench.ButtonActive[1], "the button behind did not take the press");
        bench.Frame(p, false);
    }

    /// <summary>
    /// The top node's button lies over the middle node's empty area, which
    /// lies over the bottom node's. In either order the top node's button
    /// takes the press: begun bottom first, the middle node, ended before the
    /// top node is begun, must not hold the mouse over the bottom node there.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheTopNodesButtonTakesThePressInEitherOrder(bool topFirst)
    {
        using var bench = new Bench { TopFirst = topFirst };
        bench.Show(1, new Vector2(40, 40));
        bench.Show(2, new Vector2(400, 40));
        bench.Show(3, new Vector2(400, 300));
        bench.Frame(Rest, false);
        Vector2 p = bench.SpacerCentre(1);
        bench.Place(2, bench.Pos(2) + p - bench.SpacerCentre(2));
        bench.Place(3, bench.Pos(3) + p - bench.ButtonCentre(3));
        bench.Settle();
        Assert.True(Inside(bench.SpacerMin[2], bench.SpacerMax[2], p), "the scene is not as meant");
        Assert.True(Inside(bench.ButtonMin[3], bench.ButtonMax[3], p), "the scene is not as meant");

        bench.Frame(p, false);
        bench.Frame(p, true);
        Assert.True(bench.ButtonActive[3], "the top node's button did not take the press");
        bench.Frame(p, false);
    }

    /// <summary>
    /// Off the top node's rectangle but within the hover radius of its output
    /// pin, over the button of the node below: the press begins a link from
    /// the pin, and the button behind never takes it.
    /// </summary>
    [Fact]
    public void APinsHoverCircleOverAButtonBehindBeginsALink()
    {
        using var bench = new Bench();
        bench.Show(1, new Vector2(40, 40));
        bench.Show(2, new Vector2(400, 300));
        bench.Frame(Rest, false);
        Vector2 p = bench.ButtonCentre(1);
        bench.Place(2, bench.Pos(2) + (p - new Vector2(6, 0)) - bench.OutPin(2));
        bench.Settle();
        Assert.False(Inside(bench.Pos(2), bench.Pos(2) + bench.Size(2), p), "the scene is not as meant");

        bench.Frame(p, false);
        bench.Frame(p, true);
        Assert.False(bench.ButtonActive[1], "the button behind took the press");
        Assert.True(bench.LinkStarted, "no link began");
        Assert.Equal(22, bench.LinkStartedAt);
        bench.Frame(p + new Vector2(40, 0), true);
        Assert.False(bench.ButtonActive[1], "the button behind took the drag");
        bench.Frame(p + new Vector2(40, 0), false);
    }

    /// <summary>
    /// Within the hover radius of the middle node's output pin, off its
    /// rectangle, over the bottom node's button, where the pin's centre lies
    /// under the top node (imnodes counts such a pin as covered): the pin
    /// holds nothing, and the button takes the press, as in imnodes.
    /// </summary>
    [Fact]
    public void APinCoveredByANodeAboveHoldsNothing()
    {
        using var bench = new Bench();
        bench.Show(1, new Vector2(40, 40));
        bench.Show(2, new Vector2(400, 40));
        bench.Show(3, new Vector2(400, 300));
        bench.Frame(Rest, false);
        Vector2 p = bench.ButtonCentre(1);
        bench.Place(2, bench.Pos(2) + (p - new Vector2(6, 0)) - bench.OutPin(2));
        bench.Settle();
        Vector2 pin = bench.OutPin(2);
        // The top node's right edge between the pin and the mouse, the pin
        // level with its empty area.
        bench.Place(3, new Vector2(pin.X + 3 - bench.Size(3).X, bench.Pos(3).Y + pin.Y - bench.SpacerCentre(3).Y));
        bench.Settle();
        Vector2 three = bench.Pos(3);
        Assert.True(Inside(three, three + bench.Size(3), pin), "the scene is not as meant");
        Assert.False(Inside(three, three + bench.Size(3), p), "the scene is not as meant");
        Assert.True(Vector2.Distance(bench.OutPin(3), p) > 15, "the scene is not as meant");
        Assert.True(Vector2.Distance(bench.InPin(3), p) > 15, "the scene is not as meant");

        bench.Frame(p, false);
        bench.Frame(p, true);
        Assert.True(bench.ButtonActive[1], "the button did not take the press");
        Assert.False(bench.LinkStarted, "a link began from a covered pin");
        bench.Frame(p, false);
    }

    /// <summary>
    /// A node over no other takes no ImGui hover of its own (as in imnodes):
    /// the hold goes only where a node below could take the mouse. Where one
    /// could, the hold does.
    /// </summary>
    [Fact]
    public void ANodeOverNoOtherTakesNoHover()
    {
        using var bench = new Bench();
        bench.Show(1, new Vector2(40, 40));
        bench.Show(2, new Vector2(400, 300));
        bench.Frame(Rest, false);
        bench.Frame(bench.SpacerCentre(2), false);
        Assert.Equal(0u, bench.HoveredId);
        Assert.Equal(2, bench.HoveredNode);

        Vector2 p = bench.ButtonCentre(1);
        bench.Place(2, bench.Pos(2) + p - bench.SpacerCentre(2));
        bench.Settle();
        bench.Frame(p, false);
        Assert.NotEqual(0u, bench.HoveredId);
        Assert.Equal(2, bench.HoveredNode);
    }

    /// <summary>After <see cref="NodeEditor.EndNode"/> ImGui's last item is
    /// the node's content, as in imnodes, whether or not it holds the
    /// mouse.</summary>
    [Fact]
    public void TheNodeStaysImGuisLastItem()
    {
        using var bench = new Bench();
        Vector2 p = bench.EmptyAreaOfTwoOverButtonOfOne();
        Vector2 min = bench.ItemMin[2], max = bench.ItemMax[2];
        Vector2 padding = NodeEditorStyleNodePadding(bench);
        Assert.Equal(bench.Pos(2) + padding, min);

        bench.Frame(p, false);
        Assert.NotEqual(0u, bench.HoveredId);
        Assert.Equal(min, bench.ItemMin[2]);
        Assert.Equal(max, bench.ItemMax[2]);
    }

    private static Vector2 NodeEditorStyleNodePadding(Bench bench)
    {
        bench.MakeCurrent();
        return NodeEditor.GetStyle().NodePadding;
    }

    // ----- the canvas has the mouse only while hovered -----

    /// <summary>
    /// The canvas has the focus (a click on it), and another window lies over
    /// it and over a node: a press and drag there are that window's. The node
    /// is neither selected nor moved, and the view doesn't pan. (imnodes
    /// counted the mouse as in the canvas while it had the focus, and the
    /// press reached the node through the window.)
    /// </summary>
    [Fact]
    public void APressOnAWindowOverTheFocusedCanvasIsNotTheCanvass()
    {
        using var bench = new Bench();
        bench.Show(1, new Vector2(40, 40));
        bench.Frame(Rest, false);
        Vector2 q = bench.SpacerCentre(1);
        bench.Tool(q - new Vector2(30, 20), new Vector2(160, 120));
        bench.Settle();
        bench.Click(new Vector2(600, 500));
        Vector2 one = bench.Pos(1), pan = bench.Panning();

        bench.Frame(q, false);
        Assert.False(bench.CanvasHovered, "the canvas counted the mouse over the window as its own");
        bench.Frame(q, true);
        bench.Frame(q + new Vector2(25, 15), true);
        bench.Frame(q + new Vector2(25, 15), false);

        Assert.Equal(0, bench.SelectedCount());
        Assert.Equal(one, bench.Pos(1));
        Assert.Equal(pan, bench.Panning());
    }

    /// <summary>
    /// A link dragged from a pin on the canvas across another window to a pin
    /// beneath it is made, and the view doesn't auto-pan meanwhile: while a
    /// press begun on the canvas is held, the canvas keeps the mouse wherever
    /// its rectangle holds it.
    /// </summary>
    [Fact]
    public void ALinkDraggedAcrossAWindowDropsOnAPinBeneathIt()
    {
        using var bench = new Bench();
        bench.Show(1, new Vector2(40, 40));
        bench.Show(2, new Vector2(400, 300));
        bench.Frame(Rest, false);
        Vector2 from = bench.OutPin(1), to = bench.InPin(2);
        bench.Tool(to - new Vector2(60, 40), new Vector2(160, 120));
        bench.Settle();
        Vector2 pan = bench.Panning();

        bench.Frame(from, false);
        bench.Frame(from, true);
        Assert.True(bench.LinkStarted, "no link began");
        Vector2 between = (from + to) * 0.5f;
        bench.Frame(between, true);
        bench.Frame(to + new Vector2(1, 0), true);
        Assert.Equal(pan, bench.Panning());
        bench.Frame(to, true);
        Assert.Equal(pan, bench.Panning());
        bench.Frame(to, false);
        Assert.True(bench.LinkCreated, "the link was not made on the pin beneath the window");
        Assert.Equal(12, bench.CreatedStart);
        Assert.Equal(20, bench.CreatedEnd);
    }

    /// <summary>
    /// Where the focus goes after another window over the canvas (measured,
    /// for editor-design §7). With the canvas focused, a middle press and
    /// drag on the window focuses nothing and pans nothing: the focus stays
    /// on the canvas. So does a left press on its close box. A left press on
    /// its body gives it the focus, and when it closes the focus goes back to
    /// the canvas.
    /// </summary>
    [Fact]
    public void AMiddlePressOrACloseLeavesTheFocusOnTheCanvas()
    {
        using var bench = new Bench();
        bench.Show(1, new Vector2(40, 40));
        bench.Frame(Rest, false);
        Vector2 toolPos = new(400, 300), body = toolPos + new Vector2(100, 70);
        bench.Tool(toolPos, new Vector2(200, 120));
        bench.Settle();
        bench.Click(new Vector2(150, 450));
        bench.Frame(Rest, false);
        Assert.True(bench.CanvasFocused, "a click on the canvas did not focus it");
        Vector2 pan = bench.Panning();

        bench.Frame(body, false);
        bench.Frame(body, false, middle: true);
        bench.Frame(body + new Vector2(30, 20), false, middle: true);
        bench.Frame(body + new Vector2(30, 20), false);
        bench.Frame(Rest, false);
        Assert.Equal(pan, bench.Panning());
        Assert.True(bench.CanvasFocused,
            $"after a middle press: canvas {bench.CanvasFocused}, host {bench.HostFocused}, tool {bench.ToolFocused}");

        bench.Click(bench.CloseBox());
        bench.Frame(Rest, false);
        Assert.False(bench.ToolOpen, "the close box did not close the window");
        Assert.True(bench.CanvasFocused,
            $"after a close: canvas {bench.CanvasFocused}, host {bench.HostFocused}");

        bench.Tool(toolPos, new Vector2(200, 120));
        bench.Settle();
        bench.Click(body);
        bench.Frame(Rest, false);
        Assert.True(bench.ToolFocused, "a left press on the window's body did not focus it");
        Assert.False(bench.CanvasFocused, "the canvas kept the focus");
        bench.Click(bench.CloseBox());
        bench.Frame(Rest, false);
        Assert.False(bench.ToolOpen, "the close box did not close the window");
        // ImGui finds the focused window gone at the next frame's start.
        bench.Frame(Rest, false);
        Assert.True(bench.CanvasFocused,
            $"after closing the focused window: canvas {bench.CanvasFocused}, host {bench.HostFocused}");
    }

    // ----- allocation -----

    /// <summary>
    /// Warm frames allocate nothing (the plan's rule for the library): the
    /// order, the hold over a node below (by the rectangle and by a pin) and
    /// a press held on it, with another window over the canvas.
    /// </summary>
    [Fact]
    public void WarmFramesAllocateNothing()
    {
        using var bench = new Bench();
        Vector2 p = bench.EmptyAreaOfTwoOverButtonOfOne();
        bench.Tool(new Vector2(560, 420), new Vector2(150, 100));
        Vector2 pin = bench.OutPin(2) + new Vector2(6, 0);
        Vector2[] mouse = [p, p, Rest, pin, pin, pin, Rest, new Vector2(600, 450), new Vector2(600, 450), Rest];
        bool[] left = [false, true, false, false, true, false, false, false, true, false];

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

    /// <summary>
    /// A host window with the node editor in it, nodes shown at will, and
    /// optionally another window over it; one frame at a time, recording what
    /// the tests check.
    /// </summary>
    private sealed class Bench : IDisposable
    {
        private const int MaxId = 8;
        private static readonly Vector2 HostPos = new(20, 20), HostSize = new(760, 560);
        private static readonly Vector2 SpacerSize = new(140, 60);

        private readonly ImGuiContextPtr _gui;
        private readonly NodesContext _nodes;
        private readonly EditorContext _editor;
        private readonly bool[] _shown = new bool[MaxId];
        private readonly int[] _ids = new int[MaxId];
        private readonly int[] _order = new int[MaxId];
        private bool _tool, _toolOpen;
        private Vector2 _toolPos, _toolSize;

        public readonly bool[] ButtonActive = new bool[MaxId];
        public readonly Vector2[] ButtonMin = new Vector2[MaxId], ButtonMax = new Vector2[MaxId];
        public readonly Vector2[] SpacerMin = new Vector2[MaxId], SpacerMax = new Vector2[MaxId];
        public readonly Vector2[] InMin = new Vector2[MaxId], InMax = new Vector2[MaxId];
        public readonly Vector2[] OutMin = new Vector2[MaxId], OutMax = new Vector2[MaxId];
        public readonly Vector2[] ItemMin = new Vector2[MaxId], ItemMax = new Vector2[MaxId];

        /// <summary>Whether to begin the nodes top first, by
        /// <see cref="NodeEditor.GetNodeSubmissionOrder"/>, or in id
        /// order.</summary>
        public bool TopFirst = true;

        public bool LinkStarted, LinkCreated, CanvasHovered;

        /// <summary>Which window had the focus in the frame: the canvas's own
        /// window, the host itself (not its children), the tool window.</summary>
        public bool CanvasFocused, HostFocused, ToolFocused;

        public bool ToolOpen => _tool && _toolOpen;

        private float _fontSize;

        /// <summary>The centre of the tool window's close box, where ImGui
        /// puts it: at the title bar's right end, inside its frame
        /// padding.</summary>
        public Vector2 CloseBox()
        {
            MakeCurrent();
            Vector2 padding = ImGui.GetStyle().FramePadding;
            return new Vector2(
                _toolPos.X + _toolSize.X - padding.X - _fontSize * 0.5f, _toolPos.Y + padding.Y + _fontSize * 0.5f);
        }
        public int LinkStartedAt, CreatedStart, CreatedEnd, HoveredNode;
        public uint HoveredId;

        public Bench()
        {
            _gui = HeadlessImGui.Create(new Vector2(800, 600));
            _nodes = NodeEditor.CreateContext();
            NodeEditor.SetCurrentContext(_nodes);
            _editor = NodeEditor.EditorContextCreate();
            NodeEditor.EditorContextSet(_editor);
        }

        public void MakeCurrent()
        {
            ImGui.SetCurrentContext(_gui);
            NodeEditor.SetCurrentContext(_nodes);
            NodeEditor.EditorContextSet(_editor);
        }

        /// <summary>Shows a node from the next frame on, at a grid position
        /// (a node placed first goes below one placed after).</summary>
        public void Show(int id, Vector2 gridPos)
        {
            MakeCurrent();
            NodeEditor.SetNodeGridSpacePos(id, gridPos);
            _shown[id] = true;
        }

        public void Hide(int id) => _shown[id] = false;

        public void Place(int id, Vector2 screenPos)
        {
            MakeCurrent();
            NodeEditor.SetNodeScreenSpacePos(id, screenPos);
        }

        public void Tool(Vector2 pos, Vector2 size)
        {
            _tool = true;
            _toolOpen = true;
            _toolPos = pos;
            _toolSize = size;
        }

        /// <summary>Two frames with the mouse away, so pins and rectangles
        /// are where the nodes now are.</summary>
        public void Settle()
        {
            Frame(Rest, false);
            Frame(Rest, false);
        }

        public void Click(Vector2 at)
        {
            Frame(at, false);
            Frame(at, true);
            Frame(at, false);
        }

        public Vector2 Pos(int id)
        {
            MakeCurrent();
            return NodeEditor.GetNodeScreenSpacePos(id);
        }

        public Vector2 Size(int id)
        {
            MakeCurrent();
            return NodeEditor.GetNodeDimensions(id);
        }

        public Vector2 Panning()
        {
            MakeCurrent();
            return NodeEditor.EditorContextGetPanning();
        }

        public bool Selected(int id)
        {
            MakeCurrent();
            return NodeEditor.IsNodeSelected(id);
        }

        public int SelectedCount()
        {
            MakeCurrent();
            return NodeEditor.NumSelectedNodes();
        }

        public Vector2 ButtonCentre(int id) => Centre(ButtonMin[id], ButtonMax[id]);

        public Vector2 SpacerCentre(int id) => Centre(SpacerMin[id], SpacerMax[id]);

        /// <summary>The output pin's centre, as imnodes places it: on the
        /// node's right edge, level with its attribute.</summary>
        public Vector2 OutPin(int id) => new(Pos(id).X + Size(id).X, (OutMin[id].Y + OutMax[id].Y) * 0.5f);

        public Vector2 InPin(int id) => new(Pos(id).X, (InMin[id].Y + InMax[id].Y) * 0.5f);

        /// <summary>The order <see cref="NodeEditor.GetNodeSubmissionOrder"/>
        /// gives for these ids.</summary>
        public int[] Order(params int[] ids)
        {
            MakeCurrent();
            var order = new int[ids.Length];
            NodeEditor.GetNodeSubmissionOrder(ids, order);
            return order;
        }

        /// <summary>Node 1 below, node 2 on top with its empty area over node
        /// 1's button; returns the button's centre.</summary>
        public Vector2 EmptyAreaOfTwoOverButtonOfOne()
        {
            Show(1, new Vector2(40, 40));
            Show(2, new Vector2(400, 300));
            Frame(Rest, false);
            Vector2 p = ButtonCentre(1);
            Place(2, Pos(2) + p - SpacerCentre(2));
            Settle();
            Assert.True(Inside(SpacerMin[2], SpacerMax[2], p), "the scene is not as meant");
            return p;
        }

        public void Frame(Vector2 mouse, bool left, bool middle = false)
        {
            MakeCurrent();
            var io = ImGui.GetIO();
            io.AddMousePosEvent(mouse.X, mouse.Y);
            io.AddMouseButtonEvent(0, left);
            io.AddMouseButtonEvent(2, middle);
            ImGui.NewFrame();
            ImGui.SetNextWindowPos(HostPos);
            ImGui.SetNextWindowSize(HostSize);
            ImGui.Begin("host",
                ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings |
                ImGuiWindowFlags.NoBringToFrontOnFocus);
            _fontSize = ImGui.GetFontSize();
            NodeEditor.BeginNodeEditor();
            int count = 0;
            for (int id = 0; id < MaxId; id++)
            {
                if (_shown[id])
                {
                    _ids[count++] = id;
                }
            }
            if (TopFirst)
            {
                NodeEditor.GetNodeSubmissionOrder(_ids.AsSpan(0, count), _order);
            }
            for (int k = 0; k < count; k++)
            {
                DrawNode(_ids[TopFirst ? _order[k] : k]);
            }
            CanvasHovered = NodeEditor.IsEditorHovered();
            CanvasFocused = ImGui.IsWindowFocused();
            NodeEditor.EndNodeEditor();
            HostFocused = ImGui.IsWindowFocused();
            LinkStarted = NodeEditor.IsLinkStarted(out LinkStartedAt);
            LinkCreated = NodeEditor.IsLinkCreated(out CreatedStart, out CreatedEnd);
            if (!NodeEditor.IsNodeHovered(out HoveredNode))
            {
                HoveredNode = -1;
            }
            ImGui.End();
            ToolFocused = false;
            if (ToolOpen)
            {
                // A tool window as the editor's: a title bar, a close box.
                ImGui.SetNextWindowPos(_toolPos);
                ImGui.SetNextWindowSize(_toolSize);
                ImGui.Begin("tool", ref _toolOpen, ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoCollapse);
                ToolFocused = ImGui.IsWindowFocused();
                ImGui.TextUnformatted("tool");
                ImGui.End();
            }
            HoveredId = ImGui.GetCurrentContext().HoveredId;
            ImGui.Render();
        }

        private void DrawNode(int id)
        {
            NodeEditor.BeginNode(id);
            NodeEditor.BeginInputAttribute(id * 10);
            ImGui.TextUnformatted("< in");
            NodeEditor.EndInputAttribute();
            InMin[id] = ImGui.GetItemRectMin();
            InMax[id] = ImGui.GetItemRectMax();
            NodeEditor.BeginStaticAttribute(id * 10 + 1);
            ImGui.Button("press");
            ButtonActive[id] = ImGui.IsItemActive();
            ButtonMin[id] = ImGui.GetItemRectMin();
            ButtonMax[id] = ImGui.GetItemRectMax();
            ImGui.Dummy(SpacerSize);
            SpacerMin[id] = ImGui.GetItemRectMin();
            SpacerMax[id] = ImGui.GetItemRectMax();
            NodeEditor.EndStaticAttribute();
            NodeEditor.BeginOutputAttribute(id * 10 + 2);
            ImGui.TextUnformatted("out >");
            NodeEditor.EndOutputAttribute();
            OutMin[id] = ImGui.GetItemRectMin();
            OutMax[id] = ImGui.GetItemRectMax();
            NodeEditor.EndNode();
            ItemMin[id] = ImGui.GetItemRectMin();
            ItemMax[id] = ImGui.GetItemRectMax();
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
