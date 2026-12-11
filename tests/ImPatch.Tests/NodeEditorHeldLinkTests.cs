using System.Numerics;
using CSharpSynthRack.Nodes;
using CSharpSynthRack.Tests.App;
using Hexa.NET.ImGui;

namespace CSharpSynthRack.Tests.Nodes;

/// <summary>
/// Click-click links (plan step W3, editor-design §8), headless, frame by
/// frame. With <see cref="NodesIO.HoldLinksOnClick"/> on, a click on a pin (a
/// press and release within ImGui's drag threshold) holds a link from it: the
/// link follows the mouse with no button down, a press on a pin it may join
/// makes it, and any other press, Escape or a right press lets it go, the
/// press doing nothing else. The view's own moves (a middle drag, the
/// minimap) keep it. With the flag off, imnodes' default, a click drops the
/// link as imnodes does. Three nodes in a row, each with an input pin, a
/// button, an empty area and an output pin; link 1 joins node 1's output to
/// node 2's input and link 2 node 2's to node 3's, each when submitted.
/// </summary>
[Collection(ImGuiContextCollection.Name)]
public sealed class NodeEditorHeldLinkTests
{
    /// <summary>Where the mouse waits: on the display, off the host
    /// window.</summary>
    private static readonly Vector2 Rest = new(795, 595);

    /// <summary>Empty canvas below the nodes, clear of the minimap.</summary>
    private static readonly Vector2 Empty = new(300, 420);

    /// <summary>The style's link colour, unlike anything else drawn.</summary>
    private const uint LinkColour = 0xFF20C0A0;

    private static int In(int node) => node * 10;

    private static int Out(int node) => node * 10 + 2;

    private static Vector2 Centre(Vector2 min, Vector2 max) => (min + max) * 0.5f;

    // ----- holding and making -----

    [Fact]
    public void AClickOnAPinHoldsALinkThatFollowsTheMouse()
    {
        using var bench = new Bench();
        bench.Click(bench.OutPin(1));
        Assert.True(bench.Held);
        Assert.Equal(Out(1), bench.HeldAt);
        Assert.False(bench.Dropped);
        Assert.False(bench.Created);

        // No button is down: the link follows the mouse, drawn to it.
        bench.Capture = true;
        foreach (Vector2 mouse in new[] { Empty, Empty + new Vector2(120, 60) })
        {
            bench.Frame(mouse);
            Assert.True(bench.Held);
            var (count, maxX, maxY) = bench.Drawn(LinkColour);
            Assert.True(count > 0, "the held link is not drawn");
            Assert.InRange(maxX, mouse.X - 4, mouse.X + 4);
            Assert.InRange(maxY, mouse.Y - 4, mouse.Y + 4);
        }
    }

    [Fact]
    public void ThenAPressOnAPinItMayJoinMakesTheLinkAndNothingElse()
    {
        using var bench = new Bench();
        bench.Click(bench.OutPin(1));
        Vector2 pin = bench.InPin(2), node = bench.Pos(2);
        bench.Frame(pin);
        Assert.True(bench.Held);
        Assert.False(bench.Created);

        bench.Frame(pin, left: true);
        Assert.True(bench.Created);
        Assert.Equal((Out(1), In(2)), (bench.CreatedStart, bench.CreatedEnd));
        Assert.False(bench.Held);
        Assert.False(bench.Dropped);
        Assert.False(bench.Started);

        // The app adds the link. The button held and dragged, then let go
        // of: nothing more, and nothing hovered till the button is up.
        bench.Linked[1] = true;
        foreach (var (mouse, left) in new[] { (pin, true), (pin + new Vector2(40, 30), true), (pin, false) })
        {
            bench.Frame(mouse, left);
            Assert.False(bench.Created || bench.Started || bench.Dropped || bench.Held);
            Assert.False(bench.LinkHovered);
        }
        Assert.False(bench.Selected(2));
        Assert.Equal(node, bench.Pos(2));
        bench.Frame(pin);
        Assert.True(bench.LinkHovered);
        Assert.Equal(1, bench.HoveredLink);
    }

    [Fact]
    public void ALinkHeldFromAnInputIsMadeOutputFirst()
    {
        using var bench = new Bench();
        bench.Click(bench.InPin(3));
        Assert.Equal(In(3), bench.HeldAt);
        bench.Frame(bench.OutPin(1));
        bench.Frame(bench.OutPin(1), left: true);
        Assert.True(bench.Created);
        Assert.Equal((Out(1), In(3)), (bench.CreatedStart, bench.CreatedEnd));
    }

    /// <summary>
    /// A press on a pin the link may not join (its own node's, one of the
    /// same kind, the pin it came from, or one it already joins) lets it go
    /// with nothing made, and starts no new link.
    /// </summary>
    [Theory]
    [InlineData("own node")]
    [InlineData("same kind")]
    [InlineData("same pin")]
    [InlineData("duplicate")]
    public void APressOnAPinItMayNotJoinLetsItGo(string which)
    {
        using var bench = new Bench();
        if (which == "duplicate")
        {
            bench.Linked[1] = true;
            bench.Settle();
        }
        bench.Click(bench.OutPin(1));
        Vector2 pin = which switch
        {
            "own node" => bench.InPin(1),
            "same kind" => bench.OutPin(2),
            "same pin" => bench.OutPin(1),
            _ => bench.InPin(2),
        };
        bench.Frame(pin);
        Assert.True(bench.Held);

        bench.Frame(pin, left: true);
        Assert.True(bench.Dropped);
        Assert.Equal(Out(1), bench.DroppedAt);
        Assert.False(bench.Created);
        Assert.False(bench.Started);
        Assert.False(bench.Held);

        bench.Frame(pin + new Vector2(30, 0), left: true);
        bench.Frame(pin + new Vector2(30, 0));
        Assert.False(bench.Created || bench.Started || bench.Dropped || bench.Held);
    }

    // ----- any other press lets it go, and does nothing else -----

    [Fact]
    public void APressOnEmptyCanvasLetsItGoAndNeitherBoxesNorClearsTheSelection()
    {
        using var bench = new Bench();
        bench.Click(bench.SpacerCentre(3));
        Assert.True(bench.Selected(3));
        bench.Click(bench.OutPin(1));
        Assert.True(bench.Held);

        bench.Frame(Empty, left: true);
        Assert.True(bench.Dropped);
        Assert.Equal(Out(1), bench.DroppedAt);
        Assert.False(bench.Held);

        // Dragged over node 2, as a box would be, and let go of.
        bench.Frame(bench.SpacerCentre(2), left: true);
        bench.Frame(bench.SpacerCentre(2));
        Assert.False(bench.Selected(2));
        Assert.True(bench.Selected(3));
        Assert.False(bench.Held);
    }

    /// <summary>
    /// While a link is held the canvas holds the mouse over the nodes: their
    /// controls take no hover (ImGui's hovered item is the canvas's), and a press on one (or on a node's empty
    /// area) lets the link go without pressing, selecting or moving
    /// anything.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APressOnANodeLetsItGoWithoutPressingSelectingOrMovingIt(bool onTheButton)
    {
        using var bench = new Bench();
        bench.Click(bench.OutPin(1));
        Vector2 at = onTheButton ? bench.ButtonCentre(2) : bench.SpacerCentre(2), node = bench.Pos(2);
        bench.Frame(at);
        Assert.True(bench.Held);
        Assert.False(bench.ButtonHovered(2));

        bench.Frame(at, left: true);
        Assert.True(bench.Dropped);
        Assert.False(bench.ButtonActive[2]);

        bench.Frame(at + new Vector2(40, 30), left: true);
        Assert.False(bench.ButtonActive[2]);
        bench.Frame(at + new Vector2(40, 30));
        Assert.False(bench.Selected(2));
        Assert.Equal(node, bench.Pos(2));
        Assert.False(bench.Held);

        // Let go of, the node's button takes the mouse again.
        bench.Frame(bench.ButtonCentre(2));
        Assert.True(bench.ButtonHovered(2));
    }

    [Fact]
    public void APressOnALinkLetsItGoWithoutSelectingIt()
    {
        using var bench = new Bench();
        bench.Linked[2] = true;
        bench.Settle();
        bench.Click(bench.OutPin(1));
        Vector2 middle = bench.Middle(2);
        bench.Frame(middle);
        Assert.True(bench.Held);

        bench.Frame(middle, left: true);
        Assert.True(bench.Dropped);

        // Nothing is hovered till the button is up.
        bench.Frame(middle, left: true);
        Assert.False(bench.LinkHovered);
        bench.Frame(middle);
        Assert.False(bench.LinkHovered);
        Assert.False(bench.LinkSelected(2));
        Assert.False(bench.Held);
        bench.Frame(middle);
        Assert.True(bench.LinkHovered);
    }

    /// <summary>
    /// A press on another window over the canvas is that window's: it lets
    /// the link go, and never reaches the pin beneath it.
    /// </summary>
    [Fact]
    public void APressOnAWindowOverAPinLetsItGoAndMakesNothing()
    {
        using var bench = new Bench();
        Vector2 pin = bench.InPin(2);
        bench.Tool(pin - new Vector2(40, 40), new Vector2(140, 100));
        bench.Settle();
        bench.Click(bench.OutPin(1));
        bench.Frame(pin);
        Assert.True(bench.Held);

        bench.Frame(pin, left: true);
        Assert.True(bench.Dropped);
        Assert.False(bench.Created);
        bench.Frame(pin);
        Assert.True(bench.ToolFocused);
        Assert.False(bench.Held);
        Assert.False(bench.Created);
    }

    /// <summary>
    /// A press on a control drawn before the canvas in the same window (the
    /// editor's toolbar) lets the link go, and the control takes the press
    /// as usual.
    /// </summary>
    [Fact]
    public void APressOnAControlAboveTheCanvasLetsItGoAndPressesTheControl()
    {
        using var bench = new Bench();
        bench.Toolbar = true;
        bench.Settle();
        bench.Click(bench.OutPin(1));
        Vector2 button = bench.ToolbarCentre();
        bench.Frame(button);
        Assert.True(bench.Held);

        bench.Frame(button, left: true);
        Assert.True(bench.Dropped);
        Assert.False(bench.Held);
        Assert.True(bench.ToolbarActive);
        bench.Frame(button);
        Assert.True(bench.ToolbarPressed);
        Assert.False(bench.Held || bench.Dropped);
    }

    // ----- Escape and the right button -----

    [Fact]
    public void EscapeLetsItGo()
    {
        using var bench = new Bench();
        bench.Click(bench.OutPin(1));
        bench.Frame(Empty);
        Assert.True(bench.Held);

        bench.Frame(Empty, escape: true);
        Assert.True(bench.Dropped);
        Assert.Equal(Out(1), bench.DroppedAt);
        Assert.False(bench.Held);
        bench.Frame(Empty);
        Assert.False(bench.Held || bench.Dropped);

        // A press on a pin now starts a link of its own.
        bench.Frame(bench.InPin(2));
        bench.Frame(bench.InPin(2), left: true);
        Assert.True(bench.Started);
        Assert.Equal(In(2), bench.StartedAt);
        Assert.False(bench.Created);
    }

    /// <summary>
    /// A right press lets the link go, and until the button is up again no
    /// link is hovered, so the release that opens a link's menu in the
    /// editor finds none.
    /// </summary>
    [Fact]
    public void ARightPressLetsItGoAndHoversNoLinkTillItsRelease()
    {
        using var bench = new Bench();
        bench.Linked[2] = true;
        bench.Settle();
        Vector2 middle = bench.Middle(2);
        bench.Frame(middle);
        Assert.True(bench.LinkHovered);
        bench.Click(bench.OutPin(1));
        bench.Frame(middle);
        Assert.True(bench.Held);

        bench.Frame(middle, right: true);
        Assert.True(bench.Dropped);
        Assert.False(bench.Held);
        bench.Frame(middle, right: true);
        Assert.False(bench.LinkHovered);
        bench.Frame(middle);
        Assert.False(bench.LinkHovered);

        bench.Frame(middle);
        Assert.True(bench.LinkHovered);
        Assert.Equal(2, bench.HoveredLink);
    }

    // ----- moving the view keeps it -----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AMiddleDragPansTheViewAndKeepsIt(bool overANode)
    {
        using var bench = new Bench();
        bench.Click(bench.OutPin(1));
        Vector2 from = overANode ? bench.SpacerCentre(2) : Empty, to = from + new Vector2(40, 25);
        Vector2 before = bench.Panning();

        bench.Frame(from);
        bench.Frame(from, middle: true);
        bench.Frame(to, middle: true);
        Assert.True(bench.Held);
        bench.Frame(to);
        Assert.True(bench.Held);
        Assert.False(bench.Dropped);
        Assert.Equal(before + new Vector2(40, 25), bench.Panning());
        Assert.False(bench.Selected(2));

        // Still made where node 2's input now is.
        bench.Frame(bench.InPin(2));
        bench.Frame(bench.InPin(2), left: true);
        Assert.True(bench.Created);
        Assert.Equal((Out(1), In(2)), (bench.CreatedStart, bench.CreatedEnd));
    }

    [Fact]
    public void APressInTheMinimapMovesTheViewAndKeepsIt()
    {
        using var bench = new Bench();
        bench.MiniMap = true;
        bench.Settle();
        Vector2 map = bench.MiniMapCorner();
        bench.Click(bench.OutPin(1));
        Vector2 before = bench.Panning();

        bench.Frame(map);
        bench.Frame(map, left: true);
        Assert.True(bench.Held);
        Assert.False(bench.Dropped);
        bench.Frame(map);
        Assert.True(bench.Held);
        Assert.NotEqual(before, bench.Panning());

        bench.Frame(bench.InPin(2));
        bench.Frame(bench.InPin(2));
        bench.Frame(bench.InPin(2), left: true);
        Assert.True(bench.Created);
        Assert.Equal((Out(1), In(2)), (bench.CreatedStart, bench.CreatedEnd));
    }

    /// <summary>A link dragged past the canvas's edge pans the view (imnodes'
    /// auto-pan); a held one, with no button down, doesn't.</summary>
    [Fact]
    public void AHeldLinkNeverPansTheViewByItself()
    {
        using (var drag = new Bench())
        {
            Vector2 pin = drag.OutPin(1), before = drag.Panning();
            drag.Frame(pin);
            drag.Frame(pin, left: true);
            for (int i = 0; i < 5; i++) drag.Frame(Rest, left: true);
            Assert.NotEqual(before, drag.Panning());
        }

        using var bench = new Bench();
        bench.Click(bench.OutPin(1));
        Vector2 held = bench.Panning();
        for (int i = 0; i < 5; i++) bench.Frame(Rest);
        Assert.True(bench.Held);
        Assert.Equal(held, bench.Panning());
    }

    // ----- its pin gone -----

    [Fact]
    public void ALinkHeldFromAPinNoLongerSubmittedIsLetGo()
    {
        using var bench = new Bench();
        bench.Click(bench.OutPin(3));
        Assert.True(bench.Held);

        bench.Shown[3] = false;
        bench.Frame(Empty);
        Assert.True(bench.Dropped);
        Assert.Equal(Out(3), bench.DroppedAt);
        Assert.False(bench.Held);

        bench.Frame(Empty);
        Assert.False(bench.Dropped || bench.Held);
        bench.Shown[3] = true;
        bench.Frame(Empty);
        bench.Frame(Empty);
        Assert.False(bench.Dropped || bench.Held);
    }

    // ----- what is not a click -----

    [Fact]
    public void ADragIsAsItWas()
    {
        using var bench = new Bench();
        Vector2 pin = bench.OutPin(1);

        // Let go of away from a pin: dropped.
        bench.Frame(pin);
        bench.Frame(pin, left: true);
        Assert.True(bench.Started);
        bench.Frame(Empty, left: true);
        bench.Frame(Empty);
        Assert.True(bench.Dropped);
        Assert.False(bench.Held);

        // Let go of on a pin: made on the release.
        bench.Frame(pin);
        bench.Frame(pin, left: true);
        bench.Frame(bench.InPin(2), left: true);
        Assert.False(bench.Created);
        bench.Frame(bench.InPin(2));
        Assert.True(bench.Created);
        Assert.Equal((Out(1), In(2)), (bench.CreatedStart, bench.CreatedEnd));
        Assert.False(bench.Held);
    }

    /// <summary>A click may wander within ImGui's drag threshold (6 pixels)
    /// and still hold the link.</summary>
    [Fact]
    public void AClickMayWanderWithinTheDragThreshold()
    {
        using var bench = new Bench();
        Vector2 pin = bench.OutPin(1), near = pin + new Vector2(4, 0);
        bench.Frame(pin);
        bench.Frame(pin, left: true);
        bench.Frame(near, left: true);
        bench.Frame(near);
        Assert.True(bench.Held);
    }

    /// <summary>A move in the frame the button comes up in counts: ImGui
    /// stops measuring the drag once the button is up.</summary>
    [Fact]
    public void AMoveAsTheButtonComesUpMakesItADrag()
    {
        using var bench = new Bench();
        Vector2 pin = bench.OutPin(1);
        bench.Frame(pin);
        bench.Frame(pin, left: true);
        bench.Frame(pin + new Vector2(0, 20));
        Assert.True(bench.Dropped);
        Assert.False(bench.Held);
    }

    [Fact]
    public void WithTheFlagOffAClickDropsTheLinkAsImnodesDoes()
    {
        using var bench = new Bench(hold: false);
        bench.Click(bench.OutPin(1));
        Assert.True(bench.Dropped);
        Assert.False(bench.Held);
        bench.Frame(Empty);
        Assert.False(bench.Held);
    }

    /// <summary>A link detached by a modifier click is never held: the click
    /// takes the link away, as in imnodes.</summary>
    [Fact]
    public void ALinkDetachedByAModifierClickIsNeverHeld()
    {
        using var bench = new Bench();
        NodeEditor.GetIO().LinkDetachWithModifierClick = ModifierKey.Ctrl;
        bench.Linked[1] = true;
        bench.Settle();
        Vector2 near = Vector2.Lerp(bench.OutPin(1), bench.InPin(2), 0.8f);

        bench.Frame(near, ctrl: true);
        bench.Frame(near, left: true, ctrl: true);
        Assert.True(bench.Destroyed);
        bench.Frame(near, ctrl: true);
        Assert.True(bench.Dropped);
        Assert.False(bench.Held);
        bench.Frame(near);
        Assert.False(bench.Held);
    }

    /// <summary>A plain click on a pin a link already joins holds a new link
    /// from it (imnodes starts one there on a press), leaving the old one
    /// alone.</summary>
    [Fact]
    public void AClickOnAJoinedPinHoldsANewLink()
    {
        using var bench = new Bench();
        NodeEditor.GetIO().LinkDetachWithModifierClick = ModifierKey.Ctrl;
        bench.Linked[1] = true;
        bench.Settle();
        bench.Click(bench.InPin(2));
        Assert.True(bench.Held);
        Assert.Equal(In(2), bench.HeldAt);
        Assert.False(bench.Destroyed);
    }

    // ----- allocation -----

    /// <summary>Warm frames allocate nothing (the plan's rule for the
    /// library) holding, making and letting go of links every way, the
    /// minimap shown.</summary>
    [Fact]
    public void WarmFramesAllocateNothing()
    {
        using var bench = new Bench();
        bench.MiniMap = true;
        bench.Linked[2] = true;
        bench.Settle();
        Vector2 pin = bench.OutPin(1), target = bench.InPin(2), middle = bench.Middle(2), pan = Empty + new Vector2(40, 25);
        var frames = new List<(Vector2 Mouse, bool Left, bool Right, bool Middle, bool Escape)>();
        void Add(Vector2 mouse, bool left = false, bool right = false, bool mid = false, bool esc = false) =>
            frames.Add((mouse, left, right, mid, esc));
        void Click(Vector2 at)
        {
            Add(at);
            Add(at, left: true);
            Add(at);
        }

        Click(pin);
        Add(Empty);
        Add(middle);
        Add(Empty, mid: true);
        Add(pan, mid: true);
        Add(pan);
        Add(pan, mid: true);
        Add(Empty, mid: true);
        Add(Empty);
        Add(target);
        Add(target, left: true);
        Add(target);
        Click(pin);
        Add(Empty, esc: true);
        Add(Empty);
        Click(pin);
        Add(middle, right: true);
        Add(middle);
        Click(pin);
        Add(Empty, left: true);
        Add(Empty);
        Add(Rest);

        long warm = 0;
        for (int pass = 0; pass < 5; pass++)
        {
            foreach (var f in frames)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                bench.Frame(f.Mouse, f.Left, f.Right, f.Middle, f.Escape);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (pass >= 3)
                {
                    warm += bytes;
                }
            }
        }
        Assert.Equal(0, warm);
    }

    private sealed class Bench : IDisposable
    {
        private static readonly Vector2 HostPos = new(20, 20), HostSize = new(760, 560);
        private static readonly Vector2 SpacerSize = new(100, 40);

        private readonly ImGuiContextPtr _gui;
        private readonly NodesContext _nodes;
        private readonly EditorContext _editor;
        private readonly Vector2[] _pos = new Vector2[4], _size = new Vector2[4];
        private readonly Vector2[] _inMin = new Vector2[4], _inMax = new Vector2[4];
        private readonly Vector2[] _outMin = new Vector2[4], _outMax = new Vector2[4];
        private readonly Vector2[] _buttonMin = new Vector2[4], _buttonMax = new Vector2[4];
        private readonly Vector2[] _spacerMin = new Vector2[4], _spacerMax = new Vector2[4];
        private readonly List<(Vector2 Pos, uint Col)> _vertices = [];
        private bool _tool, _toolOpen;
        private Vector2 _toolPos, _toolSize;

        /// <summary>Nodes 1 to 3, each shown or not.</summary>
        public readonly bool[] Shown = [false, true, true, true];

        /// <summary>Links 1 and 2, each submitted or not.</summary>
        public readonly bool[] Linked = new bool[3];

        public readonly bool[] ButtonActive = new bool[4];
        private readonly uint[] _buttonId = new uint[4];
        private uint _hoveredId;

        /// <summary>Whether ImGui's hovered item, as the last frame ended,
        /// is node <paramref name="id"/>'s button (<c>IsItemHovered</c>
        /// heeds no other item's hover).</summary>
        public bool ButtonHovered(int id) => _hoveredId != 0 && _hoveredId == _buttonId[id];

        public bool MiniMap;

        /// <summary>Whether a button is drawn above the canvas, in the host
        /// window, as the editor's toolbar is.</summary>
        public bool Toolbar;

        /// <summary>The toolbar button as the last frame left it: held down,
        /// and pressed (released over it).</summary>
        public bool ToolbarActive, ToolbarPressed;

        private Vector2 _toolbarMin, _toolbarMax;

        /// <summary>Whether <see cref="Frame"/> keeps the frame's vertices
        /// for <see cref="Drawn"/>.</summary>
        public bool Capture;

        /// <summary>The queries, after the last frame's editor ended.</summary>
        public bool Held, Started, Dropped, Created, Destroyed, LinkHovered, ToolFocused;

        public int HeldAt, StartedAt, DroppedAt, CreatedStart, CreatedEnd, HoveredLink;

        /// <summary>The three nodes at one height, 260 apart, drawn for two
        /// frames, so they and their pins are laid out; links are held on a
        /// click unless <paramref name="hold"/> is false.</summary>
        public Bench(bool hold = true)
        {
            _gui = HeadlessImGui.Create(new Vector2(800, 600));
            // Every event of a frame in that frame, a key's among them.
            ImGui.GetIO().ConfigInputTrickleEventQueue = false;
            _nodes = NodeEditor.CreateContext();
            NodeEditor.SetCurrentContext(_nodes);
            _editor = NodeEditor.EditorContextCreate();
            NodeEditor.EditorContextSet(_editor);
            NodeEditor.GetIO().HoldLinksOnClick = hold;
            NodeEditor.GetStyle().Colors[(int)NodesCol.Link] = LinkColour;
            for (int id = 1; id <= 3; id++)
            {
                NodeEditor.SetNodeGridSpacePos(id, new Vector2(40 + 260 * (id - 1), 120));
            }
            Settle();
        }

        public void MakeCurrent()
        {
            ImGui.SetCurrentContext(_gui);
            NodeEditor.SetCurrentContext(_nodes);
            NodeEditor.EditorContextSet(_editor);
        }

        /// <summary>Two frames with the mouse away, so pins and rectangles
        /// are where the nodes now are.</summary>
        public void Settle()
        {
            Frame(Rest);
            Frame(Rest);
        }

        /// <summary>A press and release where the mouse is moved to, with no
        /// move between.</summary>
        public void Click(Vector2 at)
        {
            Frame(at);
            Frame(at, left: true);
            Frame(at);
        }

        public void Tool(Vector2 pos, Vector2 size)
        {
            _tool = true;
            _toolOpen = true;
            _toolPos = pos;
            _toolSize = size;
        }

        public Vector2 Pos(int id) => _pos[id];

        public Vector2 ToolbarCentre() => Centre(_toolbarMin, _toolbarMax);

        public Vector2 OutPin(int id) => new(_pos[id].X + _size[id].X, (_outMin[id].Y + _outMax[id].Y) * 0.5f);

        public Vector2 InPin(int id) => new(_pos[id].X, (_inMin[id].Y + _inMax[id].Y) * 0.5f);

        public Vector2 ButtonCentre(int id) => Centre(_buttonMin[id], _buttonMax[id]);

        public Vector2 SpacerCentre(int id) => Centre(_spacerMin[id], _spacerMax[id]);

        /// <summary>Halfway along link <paramref name="link"/>, from node
        /// <paramref name="link"/>'s output to the next node's input.</summary>
        public Vector2 Middle(int link) => (OutPin(link) + InPin(link + 1)) * 0.5f;

        /// <summary>Just inside the minimap's top-left corner, as the last
        /// frame drew it.</summary>
        public Vector2 MiniMapCorner()
        {
            MakeCurrent();
            return _editor.MiniMapRectScreenSpace.Min + new Vector2(4, 4);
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

        public bool LinkSelected(int id)
        {
            MakeCurrent();
            return NodeEditor.IsLinkSelected(id);
        }

        /// <summary>The captured vertices of one colour (alpha aside): how
        /// many, and how far right and down they reach.</summary>
        public (int Count, float MaxX, float MaxY) Drawn(uint colour)
        {
            int count = 0;
            float maxX = float.MinValue, maxY = float.MinValue;
            foreach (var (pos, col) in _vertices)
            {
                if ((col & 0x00FFFFFFu) != (colour & 0x00FFFFFFu)) continue;
                count++;
                maxX = MathF.Max(maxX, pos.X);
                maxY = MathF.Max(maxY, pos.Y);
            }
            return (count, maxX, maxY);
        }

        public void Frame(
            Vector2 mouse, bool left = false, bool right = false, bool middle = false, bool escape = false, bool ctrl = false)
        {
            MakeCurrent();
            var io = ImGui.GetIO();
            io.AddMousePosEvent(mouse.X, mouse.Y);
            io.AddMouseButtonEvent(0, left);
            io.AddMouseButtonEvent(1, right);
            io.AddMouseButtonEvent(2, middle);
            io.AddKeyEvent(ImGuiKey.Escape, escape);
            io.AddKeyEvent(ImGuiKey.LeftCtrl, ctrl);
            io.AddKeyEvent(ImGuiKey.ModCtrl, ctrl);
            ImGui.NewFrame();
            ImGui.SetNextWindowPos(HostPos);
            ImGui.SetNextWindowSize(HostSize);
            ImGui.Begin("host",
                ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings |
                ImGuiWindowFlags.NoBringToFrontOnFocus);
            ToolbarActive = ToolbarPressed = false;
            if (Toolbar)
            {
                ToolbarPressed = ImGui.Button("toolbar");
                ToolbarActive = ImGui.IsItemActive();
                _toolbarMin = ImGui.GetItemRectMin();
                _toolbarMax = ImGui.GetItemRectMax();
            }
            NodeEditor.BeginNodeEditor();
            for (int id = 1; id <= 3; id++)
            {
                if (Shown[id]) DrawNode(id);
            }
            for (int link = 1; link <= 2; link++)
            {
                if (Linked[link]) NodeEditor.Link(link, Out(link), In(link + 1));
            }
            if (MiniMap)
            {
                NodeEditor.MiniMap(0.2f, MiniMapLocation.BottomRight);
            }
            NodeEditor.EndNodeEditor();
            Held = NodeEditor.IsLinkHeld(out HeldAt);
            Started = NodeEditor.IsLinkStarted(out StartedAt);
            Dropped = NodeEditor.IsLinkDropped(out DroppedAt);
            Created = NodeEditor.IsLinkCreated(out CreatedStart, out CreatedEnd);
            Destroyed = NodeEditor.IsLinkDestroyed(out _);
            LinkHovered = NodeEditor.IsLinkHovered(out HoveredLink);
            ImGui.End();
            ToolFocused = false;
            if (_tool && _toolOpen)
            {
                ImGui.SetNextWindowPos(_toolPos);
                ImGui.SetNextWindowSize(_toolSize);
                ImGui.Begin("tool", ref _toolOpen, ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoCollapse);
                ToolFocused = ImGui.IsWindowFocused();
                ImGui.TextUnformatted("tool");
                ImGui.End();
            }
            _hoveredId = ImGui.GetCurrentContext().HoveredId;
            ImGui.Render();
            for (int id = 1; id <= 3; id++)
            {
                if (!Shown[id]) continue;
                _pos[id] = NodeEditor.GetNodeScreenSpacePos(id);
                _size[id] = NodeEditor.GetNodeDimensions(id);
            }
            if (!Capture) return;
            _vertices.Clear();
            var data = ImGui.GetDrawData();
            for (int l = 0; l < data.CmdListsCount; l++)
            {
                ImDrawListPtr list = data.CmdLists[l];
                for (int v = 0; v < list.VtxBuffer.Size; v++)
                {
                    var vert = list.VtxBuffer[v];
                    _vertices.Add((vert.Pos, vert.Col));
                }
            }
        }

        private void DrawNode(int id)
        {
            NodeEditor.BeginNode(id);
            NodeEditor.BeginInputAttribute(In(id));
            ImGui.TextUnformatted("< in");
            NodeEditor.EndInputAttribute();
            _inMin[id] = ImGui.GetItemRectMin();
            _inMax[id] = ImGui.GetItemRectMax();
            NodeEditor.BeginStaticAttribute(id * 10 + 1);
            ImGui.Button("press");
            ButtonActive[id] = ImGui.IsItemActive();
            _buttonId[id] = ImGui.GetItemID();
            _buttonMin[id] = ImGui.GetItemRectMin();
            _buttonMax[id] = ImGui.GetItemRectMax();
            ImGui.Dummy(SpacerSize);
            _spacerMin[id] = ImGui.GetItemRectMin();
            _spacerMax[id] = ImGui.GetItemRectMax();
            NodeEditor.EndStaticAttribute();
            NodeEditor.BeginOutputAttribute(Out(id));
            ImGui.TextUnformatted("out >");
            NodeEditor.EndOutputAttribute();
            _outMin[id] = ImGui.GetItemRectMin();
            _outMax[id] = ImGui.GetItemRectMax();
            NodeEditor.EndNode();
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
