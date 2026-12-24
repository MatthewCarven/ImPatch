using System.Numerics;
using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

namespace ImPatch.Tests;

/// <summary>
/// <see cref="FrameGuard"/>: a frame counts as changed exactly when its
/// picture differs from the last one shown. The danger is a stale picture,
/// so every way a canvas's picture can change is tried here, one by one and
/// then in a long random session, and on every frame the guard's answer is
/// checked against the bench's own reading of the whole draw data (each
/// vertex, index and command, through Hexa's wrappers), against the picture
/// a screen would then be showing. The bench plays the renderer as well: it
/// marks ImGui's textures made once a frame is shown.
/// </summary>
[Collection(ImGuiContextCollection.Name)]
public sealed class FrameGuardTests
{
    /// <summary>On the display, off the host window.</summary>
    private static readonly Vector2 Away = new(795, 595);

    /// <summary>Empty canvas, clear of the nodes, links and minimap.</summary>
    private static readonly Vector2 Empty = new(110, 500);

    // ----- a still canvas -----

    /// <summary>The first frame counts as changed, a still canvas's later
    /// ones don't, with the mouse away, resting on a node or moving over
    /// empty canvas.</summary>
    [Fact]
    public void AStillCanvasIsShownOnceAndNotAgain()
    {
        using var bench = new Bench();
        Assert.True(bench.Frame(), "the first frame was not shown");
        bench.UntilStill();
        for (int i = 0; i < 50; i++) Assert.False(bench.Frame(), $"still frame {i} was shown again");

        bench.Mouse = Empty;
        bench.UntilStill();
        for (int i = 0; i < 50; i++)
        {
            bench.Mouse = Empty + new Vector2(i, i % 7);
            Assert.False(bench.Frame(), $"a mouse moving over empty canvas drew frame {i}");
        }

        bench.Mouse = bench.NodeCentre(1);
        Assert.True(bench.Frame(), "the hovered node was not shown");
        bench.UntilStill();
        Assert.False(bench.Frame());
    }

    // ----- each way a picture changes -----

    public static TheoryData<string> Changes => new(Bench.Changes.Keys);

    /// <summary>Each change shows at once, or within the few frames ImGui
    /// takes over it, the canvas comes to a rest that is not shown again,
    /// and undoing the change shows too.</summary>
    [Theory]
    [MemberData(nameof(Changes))]
    public void AChangeIsShown(string change)
    {
        using var bench = new Bench();
        bench.UntilStill();
        var before = bench.OnScreen;
        var (make, undo) = Bench.Changes[change];

        make(bench);
        Assert.True(bench.ShownWithin(4), $"{change}: not shown");
        bench.UntilStill();
        var after = bench.OnScreen;
        if (change is not ("shake" or "skipped frame")) Assert.NotEqual(before, after);

        undo(bench);
        Assert.True(bench.ShownWithin(4), $"{change}, undone: not shown");
        bench.UntilStill();
    }

    /// <summary>A swinging link is shown on every frame it moves, to the
    /// last, and the canvas then rests on the picture of a link that never
    /// swung.</summary>
    [Fact]
    public void ASwingIsShownFrameByFrameUntilItRests()
    {
        using var bench = new Bench();
        bench.UntilStill();
        var still = bench.OnScreen;
        bench.Shake = true;
        int swung = 0;
        do
        {
            Assert.True(bench.Frame(), $"swinging frame {swung} was not shown");
            swung++;
            Assert.True(swung < 900, "the links never came to rest");
        }
        while (bench.Swinging);
        Assert.True(swung > 30, $"the shake lasted {swung} frames");
        bench.UntilStill();
        Assert.Equal(still, bench.OnScreen);
    }

    /// <summary>
    /// A long random session of every change above, clicks, drags, wheels,
    /// keys and still frames, from fixed seeds: the bench checks the guard's
    /// answer on every frame. Both answers come up often.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ThroughARandomSessionTheScreenIsNeverStale(int seed)
    {
        using var bench = new Bench();
        var random = new Random(seed);
        string[] names = [.. Bench.Changes.Keys];
        int shown = 0, skipped = 0;
        for (int i = 0; i < 8000; i++)
        {
            switch (random.Next(160))
            {
                case 0: Bench.Changes[names[random.Next(names.Length)]].Make(bench); break;
                case 1 or 2: Bench.Changes[names[random.Next(names.Length)]].Undo(bench); break;
                case 3 or 4: bench.Mouse = new Vector2(random.Next(800), random.Next(600)); break;
                case 5: bench.Mouse = bench.NodeCentre(random.Next(1, 4)); break;
                case 6: bench.Left = !bench.Left; break;
                case 7: bench.Left = false; break;
                case 8: bench.Guard.Invalidate(); bench.ScreenLost(); break;
            }
            if (bench.Frame()) shown++;
            else skipped++;
        }
        Assert.True(shown > 200, $"only {shown} frames were shown");
        Assert.True(skipped > 200, $"only {skipped} frames were skipped");
    }

    // ----- what the draw data alone can show -----

    /// <summary>Each part of the draw data counts by itself: the same
    /// vertices clipped elsewhere, drawn in another order or in another
    /// colour.</summary>
    [Theory]
    [InlineData("clip")]
    [InlineData("order")]
    [InlineData("colour")]
    public void ADifferenceInOnePartAloneCounts(string part)
    {
        bool differ = false;
        using var bench = new Bench
        {
            Extra = list =>
            {
                Vector2 at = new(600, 500);
                uint colour = differ && part == "colour" ? 0xFF00FF01 : 0xFF00FF00;
                list.PushClipRect(at, at + new Vector2(differ && part == "clip" ? 49 : 50, 50));
                list.PrimReserve(3, 3);
                uint first = list.VtxCurrentIdx;
                Span<ushort> order = differ && part == "order" ? [1, 2, 0] : [0, 1, 2];
                foreach (ushort i in order) list.PrimWriteIdx((ushort)(first + i));
                list.PrimWriteVtx(at, default, colour);
                list.PrimWriteVtx(at + new Vector2(40, 0), default, colour);
                list.PrimWriteVtx(at + new Vector2(0, 40), default, colour);
                list.PopClipRect();
            },
        };
        bench.UntilStill();
        differ = true;
        Assert.True(bench.Frame(), $"another {part} was not shown");
        Assert.False(bench.Frame());
        differ = false;
        Assert.True(bench.Frame());
    }

    /// <summary>The same lists drawn elsewhere, or at another size or
    /// scale, are another picture.</summary>
    [Theory]
    [InlineData("position")]
    [InlineData("size")]
    [InlineData("scale")]
    public void WhereTheListsAreDrawnCounts(string part)
    {
        using var bench = new Bench();
        bench.UntilStill();
        ImDrawDataPtr data = ImGui.GetDrawData();
        Assert.False(bench.Guard.HasChanged(data));
        switch (part)
        {
            case "position": data.DisplayPos += Vector2.UnitX; break;
            case "size": data.DisplaySize += Vector2.UnitY; break;
            default: data.FramebufferScale *= 2f; break;
        }
        Assert.True(bench.Guard.HasChanged(data));
        Assert.False(bench.Guard.HasChanged(data));
    }

    /// <summary>A texture waiting for the renderer has the frame drawn, as
    /// the renderer uploads it then, though nothing else changed; once made,
    /// the canvas is still again.</summary>
    [Theory]
    [InlineData(ImTextureStatus.WantCreate)]
    [InlineData(ImTextureStatus.WantUpdates)]
    [InlineData(ImTextureStatus.WantDestroy)]
    public void ATextureWaitingForTheRendererHasTheFrameDrawn(object status)
    {
        using var bench = new Bench();
        bench.UntilStill();
        bench.TextureNext = (ImTextureStatus)status;
        Assert.True(bench.Frame(), "the texture would never be uploaded");
        Assert.False(bench.Frame());
    }

    /// <summary>A frame with a draw callback always counts as changed: what
    /// it draws can't be known.</summary>
    [Fact]
    public void AFrameWithADrawCallbackAlwaysCounts()
    {
        bool callBack = true;
        ImDrawCallback nothing = NothingToDraw();
        using var bench = new Bench { Extra = list => { if (callBack) AddCallback(list, nothing); } };
        for (int i = 0; i < 10; i++) Assert.True(bench.Frame(), $"frame {i} was skipped");
        callBack = false;
        bench.UntilStill();
        Assert.False(bench.Frame());
        GC.KeepAlive(nothing);
    }

    private static unsafe ImDrawCallback NothingToDraw() => (_, _) => { };

    private static unsafe void AddCallback(ImDrawListPtr list, ImDrawCallback callback) => list.AddCallback(callback, null);

    /// <summary>A screen that lost its picture gets it back.</summary>
    [Fact]
    public void AfterInvalidateTheSameFrameIsShownOnceMore()
    {
        using var bench = new Bench();
        bench.UntilStill();
        bench.Guard.Invalidate();
        bench.ScreenLost();
        Assert.True(bench.Frame());
        Assert.False(bench.Frame());
    }

    /// <summary>With no draw data to compare (before ImGui's first frame),
    /// the answer is to draw, and the next real frame counts too.</summary>
    [Fact]
    public void WithNothingToCompareTheFrameCounts()
    {
        using var bench = new Bench();
        bench.UntilStill();
        Assert.True(bench.Guard.HasChanged(default));
        bench.ScreenLost();
        Assert.True(bench.Frame());
        Assert.False(bench.Frame());
    }

    /// <summary>Each window's guard keeps to its own frames.</summary>
    [Fact]
    public void TwoGuardsDontShareWhatTheyHaveShown()
    {
        using var bench = new Bench();
        bench.UntilStill();
        var other = new FrameGuard();
        Assert.True(other.HasChanged(ImGui.GetDrawData()));
        Assert.False(other.HasChanged(ImGui.GetDrawData()));
        Assert.False(bench.Frame());
    }

    /// <summary>Once it has seen the largest frame, neither answer
    /// allocates.</summary>
    [Fact]
    public void AWarmGuardAllocatesNothing()
    {
        using var bench = new Bench();
        bench.UntilStill();
        ImDrawDataPtr data = ImGui.GetDrawData();
        bench.Guard.HasChanged(data);
        int changed = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            if (i % 2 == 0) bench.Guard.Invalidate();
            if (bench.Guard.HasChanged(data)) changed++;
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(100, changed);
        Assert.Equal(0, bytes);
    }

    // ----- the bench -----

    /// <summary>A whole frame's draw data, read through Hexa's wrappers: what
    /// a screen shows once it is drawn.</summary>
    private sealed record Picture(string Frame, (Vector2, Vector2, uint)[] Vertices, ushort[] Indices)
    {
        public bool Equals(Picture? other) =>
            other is not null && Frame == other.Frame && Vertices.AsSpan().SequenceEqual(other.Vertices) && Indices.AsSpan().SequenceEqual(other.Indices);

        public override int GetHashCode() => HashCode.Combine(Frame, Vertices.Length, Indices.Length);

        public override string ToString() => $"{Vertices.Length} vertices, {Frame}";

        public static Picture Of(ImDrawDataPtr data)
        {
            var frame = new System.Text.StringBuilder();
            frame.Append(data.DisplayPos).Append(data.DisplaySize).Append(data.FramebufferScale);
            var vertices = new List<(Vector2, Vector2, uint)>(data.TotalVtxCount);
            var indices = new List<ushort>(data.TotalIdxCount);
            for (int l = 0; l < data.CmdListsCount; l++)
            {
                ImDrawListPtr list = data.CmdLists[l];
                frame.Append("| ").Append(list.VtxBuffer.Size).Append(' ').Append(list.IdxBuffer.Size);
                for (int c = 0; c < list.CmdBuffer.Size; c++)
                {
                    ImDrawCmd command = list.CmdBuffer[c];
                    frame.Append(' ').Append(command.ClipRect).Append(command.VtxOffset).Append(',').Append(command.IdxOffset).Append(',').Append(command.ElemCount);
                }
                for (int v = 0; v < list.VtxBuffer.Size; v++)
                {
                    ImDrawVert vertex = list.VtxBuffer[v];
                    vertices.Add((vertex.Pos, vertex.Uv, vertex.Col));
                }
                for (int i = 0; i < list.IdxBuffer.Size; i++) indices.Add(list.IdxBuffer[i]);
            }
            return new Picture(frame.ToString(), [.. vertices], [.. indices]);
        }
    }

    /// <summary>An app with a canvas of three nodes, a plain link, a bent
    /// one, a branch and a loose one, hanging and swinging, a minimap and a
    /// line of text of its own, that shows only the frames the guard says
    /// changed.</summary>
    private sealed class Bench : IDisposable
    {
        private readonly ImGuiContextPtr _gui;
        private readonly ImPatchContext _nodes;
        private readonly EditorContext _first, _second;
        private bool _textureMade;

        public readonly FrameGuard Guard = new();
        public Vector2 Mouse = Away, Display = new(800, 600), FramebufferScale = Vector2.One;
        public bool Left, Shake, Minimap = true, Third = true, SecondContext, PinLabel;
        public string? LinkLabel;
        public string Text = "the app's own", PinText = "out";
        public float Slack = 0.1f, Thickness = 3f, Outline, Zoom = 1f;
        public uint Colour = 0xFF3050D0, NodeColour = 0xFF323232;
        public List<Vector2> Bends = [new(330, 60)];
        public Vector2 LooseEnd = new(150, 330), NodeAt = new(380, 90);
        public Action<ImDrawListPtr>? Extra;
        public ImTextureStatus? TextureNext;

        /// <summary>What the screen shows: the last frame shown.</summary>
        public Picture? OnScreen;

        /// <summary>Each way the picture can change, and its undoing. A
        /// change that waits on the mouse moves it.</summary>
        public static readonly Dictionary<string, (Action<Bench> Make, Action<Bench> Undo)> Changes = new()
        {
            ["node moved"] = (b => b.Move(1, new(12, 5)), b => b.Move(1, new(-12, -5))),
            ["node moved by less than a pixel"] = (b => b.Move(1, new(0.25f, 0)), b => b.Move(1, new(-0.25f, 0))),
            ["node placed by the app"] = (b => b.Place(2, new(400, 130)), b => b.Place(2, new(380, 90))),
            ["pin moved"] = (b => b.PinText = "a longer output", b => b.PinText = "out"),
            ["bend point moved"] = (b => b.Bends[0] = new(330, 75), b => b.Bends[0] = new(330, 60)),
            ["bend point added"] = (b => { if (b.Bends.Count < 2) b.Bends.Add(new(350, 200)); }, b => { if (b.Bends.Count > 1) b.Bends.RemoveAt(1); }),
            ["loose end moved"] = (b => b.LooseEnd = new(170, 350), b => b.LooseEnd = new(150, 330)),
            ["slack"] = (b => b.Slack = 0.2f, b => b.Slack = 0.1f),
            ["link colour"] = (b => b.Colour = 0xFF3050D1, b => b.Colour = 0xFF3050D0),
            ["link thickness"] = (b => b.Thickness = 4f, b => b.Thickness = 3f),
            ["link outline"] = (b => b.Outline = 1f, b => b.Outline = 0f),
            ["node colour"] = (b => b.NodeColour = 0xFF403232, b => b.NodeColour = 0xFF323232),
            ["link label"] = (b => b.LinkLabel = "2", b => b.LinkLabel = null),
            ["pin label"] = (b => b.PinLabel = true, b => b.PinLabel = false),
            ["node hovered"] = (b => b.Mouse = b.NodeCentre(1), b => b.Mouse = Away),
            ["pin hovered"] = (b => b.Mouse = b.OutPin(1), b => b.Mouse = Away),
            ["link hovered"] = (b => b.Mouse = b.OnLink(), b => b.Mouse = Away),
            ["node selected"] = (b => b.Select(true, false), b => b.Select(false, false)),
            ["link selected"] = (b => b.Select(false, true), b => b.Select(false, false)),
            ["box selector"] = (b => { b.Mouse = Empty; b.Left = true; b.Frame(); b.Mouse = Empty + new Vector2(60, -40); }, b => { b.Left = false; b.Frame(); b.Mouse = Away; }),
            ["link dragged"] = (b => { b.Mouse = b.OutPin(1); b.Frame(); b.Left = true; b.Frame(); b.Mouse = Empty; }, b => { b.Left = false; b.Frame(); b.Mouse = Away; }),
            ["minimap"] = (b => b.Minimap = false, b => b.Minimap = true),
            ["pan"] = (b => b.Pan(new(9, 4)), b => b.Pan(new(-9, -4))),
            ["zoom"] = (b => b.Zoom = 0.8f, b => b.Zoom = 1f),
            ["link and node removed"] = (b => b.Third = false, b => { if (!b.Third) b.Place(3, new(380, 270)); b.Third = true; }),
            ["shake"] = (b => b.Shake = true, b => b.Shake = true),
            ["skipped frame"] = (b => { b.Display = Vector2.Zero; b.Frame(); b.Display = new(800, 600); }, b => { b.Display = Vector2.Zero; b.Frame(); b.Display = new(800, 600); }),
            ["another editor context"] = (b => b.SecondContext = true, b => b.SecondContext = false),
            ["display resized"] = (b => b.Display = new(790, 600), b => b.Display = new(800, 600)),
            ["framebuffer scale"] = (b => b.FramebufferScale = new(1.25f), b => b.FramebufferScale = Vector2.One),
            ["the app's own text"] = (b => b.Text = "the app's owm", b => b.Text = "the app's own"),
        };

        public Bench()
        {
            _gui = HeadlessImGui.Create(Display);
            ImGui.GetIO().ConfigInputTrickleEventQueue = false;
            _nodes = NodeEditor.CreateContext();
            NodeEditor.SetCurrentContext(_nodes);
            _second = NodeEditor.EditorContextCreate();
            NodeEditor.EditorContextSet(_second);
            NodeEditor.SetNodeGridSpacePos(1, new(90, 160));
            NodeEditor.SetNodeGridSpacePos(2, new(300, 60));
            NodeEditor.SetNodeGridSpacePos(3, new(300, 260));
            _first = NodeEditor.EditorContextCreate();
            NodeEditor.EditorContextSet(_first);
            NodeEditor.SetNodeGridSpacePos(1, new(40, 60));
            NodeEditor.SetNodeGridSpacePos(2, new(380, 90));
            NodeEditor.SetNodeGridSpacePos(3, new(380, 270));
        }

        public bool Swinging
        {
            get
            {
                for (int id = 1; id <= 4; id++)
                {
                    if (NodeEditor.GetLinkSwing(id) > 0f) return true;
                }
                return false;
            }
        }

        public void Move(int node, Vector2 by) => NodeEditor.SetNodeGridSpacePos(node, NodeEditor.GetNodeGridSpacePos(node) + by);

        public void Place(int node, Vector2 at) => NodeEditor.SetNodeGridSpacePos(node, at);

        public void Pan(Vector2 by) => NodeEditor.EditorContextResetPanning(NodeEditor.EditorContextGetPanning() + by);

        public void Select(bool node, bool link)
        {
            NodeEditor.ClearNodeSelection();
            NodeEditor.ClearLinkSelection();
            if (node) NodeEditor.SelectNode(1);
            if (link) NodeEditor.SelectLink(1);
        }

        public Vector2 NodeCentre(int node) =>
            node == 3 && !Third ? Away : NodeEditor.GetNodeScreenSpacePos(node) + NodeEditor.GetNodeDimensions(node) * 0.5f;

        public Vector2 OutPin(int node) => _outPins[node];

        /// <summary>A quarter of the way along link 1 as it hangs
        /// still.</summary>
        public Vector2 OnLink() => NodeEditor.GetLinkCurvePoint([_outPins[1], _inPins[2]], 0, 0.25f, Slack);

        private readonly Vector2[] _outPins = new Vector2[4], _inPins = new Vector2[4];

        /// <summary>The screen lost what it showed.</summary>
        public void ScreenLost() => OnScreen = null;

        /// <summary>Frames until ten in a row change nothing.</summary>
        public void UntilStill()
        {
            for (int still = 0, frames = 0; still < 10; frames++)
            {
                Assert.True(frames < 1500, "the canvas never came to rest");
                still = Frame() ? 0 : still + 1;
            }
        }

        public bool ShownWithin(int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                if (Frame()) return true;
            }
            return false;
        }

        /// <summary>A frame, shown if the guard says it changed: true if it
        /// was. Either way the screen must then show this very
        /// frame, and a frame it showed already must not be shown again, but
        /// for a texture or callback.</summary>
        public bool Frame()
        {
            var io = ImGui.GetIO();
            io.DeltaTime = 1f / 60f;
            io.DisplaySize = Display;
            io.DisplayFramebufferScale = FramebufferScale;
            io.AddMousePosEvent(Mouse.X, Mouse.Y);
            io.AddMouseButtonEvent(0, Left);
            ImGui.NewFrame();
            NodeEditor.EditorContextSet(SecondContext ? _second : _first);
            Submit();
            ImGui.Render();

            var textures = ImGui.GetPlatformIO().Textures;
            if (TextureNext is { } status)
            {
                for (int i = 0; i < textures.Size; i++) textures[i].SetStatus(status);
                TextureNext = null;
            }
            bool waits = false;
            for (int i = 0; i < textures.Size; i++) waits |= textures[i].Status != ImTextureStatus.Ok;

            ImDrawDataPtr data = ImGui.GetDrawData();
            bool shown = Guard.HasChanged(data);
            Picture now = Picture.Of(data);
            if (shown)
            {
                if (!waits && Extra is null) Assert.False(now.Equals(OnScreen), "a frame the screen showed already was shown again");
                OnScreen = now;
                for (int i = 0; i < textures.Size; i++)
                {
                    if (!_textureMade) textures[i].SetTexID(new ImTextureID(1ul));
                    textures[i].SetStatus(ImTextureStatus.Ok);
                }
                _textureMade = true;
            }
            else
            {
                Assert.True(now.Equals(OnScreen), "the screen is stale");
                Assert.False(waits, "a texture was left waiting");
            }
            return shown;
        }

        private void Submit()
        {
            ImPatchIO nodesIo = NodeEditor.GetIO();
            nodesIo.SwingingLinks = true;
            nodesIo.EditableLinkPoints = false;
            ImPatchStyle style = NodeEditor.GetStyle();
            style.LinkSlack = Slack;
            style.LinkThickness = Thickness;
            style.LinkOutlineThickness = Outline;
            style.Colors[(int)ImPatchCol.NodeBackground] = NodeColour;
            ImGui.SetNextWindowPos(new(20, 20));
            ImGui.SetNextWindowSize(new(760, 560));
            ImGui.Begin("host", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);
            ImGui.TextUnformatted(Text);
            NodeEditor.BeginNodeEditor();
            if (Shake) NodeEditor.ShakeLinks();
            Shake = false;
            if (Zoom != _zoomed)
            {
                for (int id = 1; id <= (Third ? 3 : 2); id++) Place(id, NodeEditor.GetNodeGridSpacePos(id) * (Zoom / _zoomed));
                NodeEditor.CarryLinkSwing();
                _zoomed = Zoom;
            }
            for (int id = 1; id <= (Third ? 3 : 2); id++) Node(id);
            if (LinkLabel is not null) NodeEditor.SetNextLinkLabel(LinkLabel);
            NodeEditor.PushColorStyle(ImPatchCol.Link, Colour);
            NodeEditor.Link(1, 11, 20);
            NodeEditor.PopColorStyle();
            if (Third)
            {
                NodeEditor.Link(2, 11, 30, CollectionsMarshal.AsSpan(Bends));
                NodeEditor.Link(3, 11, 10, default, new LinkJunction(2, 0));
            }
            NodeEditor.LooseLink(4, 11, LooseEnd);
            if (Minimap) NodeEditor.MiniMap(0.2f, MiniMapLocation.BottomRight);
            NodeEditor.EndNodeEditor();
            Extra?.Invoke(ImGui.GetWindowDrawList());
            ImGui.End();
        }

        private float _zoomed = 1f;

        private void Node(int id)
        {
            NodeEditor.BeginNode(id);
            NodeEditor.BeginNodeTitleBar();
            ImGui.TextUnformatted("node");
            NodeEditor.EndNodeTitleBar();
            NodeEditor.BeginInputAttribute(id * 10);
            ImGui.TextUnformatted("in");
            NodeEditor.EndInputAttribute();
            float inAt = 0.5f * (ImGui.GetItemRectMin().Y + ImGui.GetItemRectMax().Y);
            if (PinLabel) NodeEditor.SetNextPinLabel("3");
            NodeEditor.BeginOutputAttribute(id * 10 + 1);
            ImGui.TextUnformatted(id == 1 ? PinText : "out");
            NodeEditor.EndOutputAttribute();
            float outAt = 0.5f * (ImGui.GetItemRectMin().Y + ImGui.GetItemRectMax().Y);
            NodeEditor.EndNode();
            Vector2 at = NodeEditor.GetNodeScreenSpacePos(id);
            _inPins[id] = new(at.X, inAt);
            _outPins[id] = new(at.X + NodeEditor.GetNodeDimensions(id).X, outAt);
        }

        public void Dispose()
        {
            NodeEditor.DestroyContext(_nodes);
            NodeEditor.SetCurrentContext(null);
            ImGui.DestroyContext(_gui);
        }
    }
}
