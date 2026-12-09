using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using CSharpSynthRack.Nodes;
using CSharpSynthRack.Tests.App;
using Hexa.NET.ImGui;
using Hexa.NET.ImNodes;

namespace CSharpSynthRack.Tests.Nodes;

/// <summary>
/// The port against imnodes itself (plan step N1.2): the same scene of nodes,
/// title bars, attributes and pins, driven by the same mouse, through native
/// imnodes (Hexa.NET.ImNodes, cimnodes.dll) and through the port, each in its
/// own headless ImGui context. Every frame, every draw list ImGui renders
/// (vertices, indices, commands) and what each library reports (hover,
/// positions, panning, selection) must be the same, bit for bit. The mouse
/// hovers nodes and pins (one pin covered by another node), drags a node
/// behind another to the front, pans, box-selects, Ctrl-adds to the
/// selection and drags two nodes, drags a node out of the canvas so it
/// auto-pans, presses a button inside a node, and clicks empty canvas; a node
/// comes and one goes. Links and the minimap are step N1.3's, so the scene
/// has none and never presses a pin.
/// </summary>
[Collection(ImGuiContextCollection.Name)]
public unsafe class NodeEditorOracleTests
{
    // One heap for both native libraries, as the editor's GuiWindow sets it.
    private static readonly ImGuiMemAllocFunc s_alloc = (size, _) => NativeMemory.Alloc(size);
    private static readonly ImGuiMemFreeFunc s_free = (ptr, _) => NativeMemory.Free(ptr);

    private static readonly Vector2 Display = new(800, 600);
    private static readonly Vector2 HostPos = new(20, 20);
    private static readonly Vector2 HostSize = new(760, 560);

    /// <summary>The style and IO a run uses: imnodes' defaults, or a variant
    /// with primary grid lines, grid snapping, pins set out from the edge, no
    /// node outline and Alt as the three-button-mouse emulation.</summary>
    public enum Variant
    {
        Defaults,
        Snapping,
    }

    /// <summary>One frame's input.</summary>
    private readonly record struct Input(Vector2 Mouse, bool Left = false, bool Middle = false, bool Ctrl = false, bool Alt = false);

    /// <summary>A node of the scene, shown in phases <paramref name="From"/>
    /// to <paramref name="Until"/> (exclusive).</summary>
    private sealed record SceneNode(
        int Id, Vector2 Pos, string? Title, PinShape In, PinShape Out,
        bool Coloured = false, bool Button = false, int From = 0, int Until = int.MaxValue);

    private static readonly SceneNode[] Scene =
    [
        new(1, new Vector2(40, 40), "osc (#1)", PinShape.CircleFilled, PinShape.CircleFilled, Button: true),
        new(2, new Vector2(80, 70), "filter (#2)", PinShape.Triangle, PinShape.TriangleFilled),
        new(3, new Vector2(420, 260), "mixer (#3)", PinShape.Quad, PinShape.QuadFilled, Coloured: true),
        new(4, new Vector2(60, 330), null, PinShape.Circle, PinShape.CircleFilled, Until: 7),
        new(5, new Vector2(300, 60), "late (#5)", PinShape.CircleFilled, PinShape.Circle, From: 7),
    ];

    private static int InAttr(int node) => node * 10 + 1;

    private static int StaticAttr(int node) => node * 10 + 2;

    private static int OutAttr(int node) => node * 10 + 3;

    /// <summary>One library and its own ImGui context.</summary>
    private abstract class Side : IDisposable
    {
        public ImGuiContextPtr Gui;
        public readonly float[] Values = new float[8];
        public readonly bool[] Placed = new bool[8];
        public readonly bool[] Shown = new bool[8];
        public Vector2 ButtonMin, ButtonMax;

        public abstract void MakeCurrent();

        public abstract void BeginNodeEditor();

        public abstract void EndNodeEditor();

        public abstract void SetNodeGridSpacePos(int id, Vector2 pos);

        public abstract void PushColorStyle(NodesCol item, uint colour);

        public abstract void PopColorStyle();

        public abstract void BeginNode(int id);

        public abstract void EndNode();

        public abstract void BeginNodeTitleBar();

        public abstract void EndNodeTitleBar();

        public abstract void BeginInputAttribute(int id, PinShape shape);

        public abstract void EndInputAttribute();

        public abstract void BeginOutputAttribute(int id, PinShape shape);

        public abstract void EndOutputAttribute();

        public abstract void BeginStaticAttribute(int id);

        public abstract void EndStaticAttribute();

        public abstract string State();

        public abstract void Dispose();

        /// <summary>One frame of the scene, as an app would draw it.</summary>
        public void Frame(Input input, int phase)
        {
            MakeCurrent();
            var io = ImGui.GetIO();
            io.AddKeyEvent(ImGuiKey.ModCtrl, input.Ctrl);
            io.AddKeyEvent(ImGuiKey.ModAlt, input.Alt);
            io.AddMousePosEvent(input.Mouse.X, input.Mouse.Y);
            io.AddMouseButtonEvent(0, input.Left);
            io.AddMouseButtonEvent(2, input.Middle);
            ImGui.NewFrame();
            ImGui.SetNextWindowPos(HostPos);
            ImGui.SetNextWindowSize(HostSize);
            ImGui.Begin("host", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);
            ImGui.TextUnformatted("header");
            BeginNodeEditor();
            foreach (var node in Scene)
            {
                Shown[node.Id] = phase >= node.From && phase < node.Until;
                if (!Shown[node.Id]) continue;
                if (!Placed[node.Id])
                {
                    SetNodeGridSpacePos(node.Id, node.Pos);
                    Placed[node.Id] = true;
                }
                if (node.Coloured)
                {
                    PushColorStyle(NodesCol.TitleBar, 0xFF2020C0);
                    PushColorStyle(NodesCol.NodeBackground, 0xFF303060);
                    PushColorStyle(NodesCol.Pin, 0xFF00C0C0);
                    PushColorStyle(NodesCol.PinHovered, 0xFF00FFFF);
                }
                BeginNode(node.Id);
                if (node.Title is not null)
                {
                    BeginNodeTitleBar();
                    ImGui.TextUnformatted(node.Title);
                    EndNodeTitleBar();
                }
                BeginInputAttribute(InAttr(node.Id), node.In);
                ImGui.TextUnformatted("< in");
                EndInputAttribute();
                BeginStaticAttribute(StaticAttr(node.Id));
                if (node.Button)
                {
                    ImGui.Button("press");
                }
                else
                {
                    ImGui.SetNextItemWidth(70);
                    ImGui.DragFloat("v", ref Values[node.Id]);
                }
                EndStaticAttribute();
                if (node.Button)
                {
                    ButtonMin = ImGui.GetItemRectMin();
                    ButtonMax = ImGui.GetItemRectMax();
                }
                BeginOutputAttribute(OutAttr(node.Id), node.Out);
                ImGui.TextUnformatted("out >");
                EndOutputAttribute();
                EndNode();
                if (node.Coloured)
                {
                    for (int i = 0; i < 4; i++) PopColorStyle();
                }
            }
            EndNodeEditor();
            ImGui.End();
            ImGui.Render();
        }
    }

    private sealed class NativeSide : Side
    {
        private readonly ImNodesContextPtr _nodes;
        private readonly ImNodesEditorContextPtr _editor;

        public NativeSide(Variant variant)
        {
            ImGui.SetAllocatorFunctions(s_alloc, s_free);
            ImNodes.SetAllocatorFunctions(s_alloc, s_free, null);
            Gui = HeadlessImGui.Create(Display);
            ImNodes.SetImGuiContext(Gui);
            _nodes = ImNodes.CreateContext();
            ImNodes.SetCurrentContext(_nodes);
            _editor = ImNodes.EditorContextCreate();
            ImNodes.EditorContextSet(_editor);
            if (variant == Variant.Snapping)
            {
                var style = ImNodes.GetStyle();
                style.Flags = ImNodesStyleFlags.GridLines | ImNodesStyleFlags.GridLinesPrimary | ImNodesStyleFlags.GridSnapping;
                style.PinOffset = 3f;
                ImNodes.GetIO().EmulateThreeButtonMouse.Modifier = (bool*)&ImGui.GetIO().Handle->KeyAlt;
            }
        }

        public override void MakeCurrent()
        {
            ImGui.SetCurrentContext(Gui);
            ImNodes.SetImGuiContext(Gui);
            ImNodes.SetCurrentContext(_nodes);
            ImNodes.EditorContextSet(_editor);
        }

        public override void BeginNodeEditor() => ImNodes.BeginNodeEditor();

        public override void EndNodeEditor() => ImNodes.EndNodeEditor();

        public override void SetNodeGridSpacePos(int id, Vector2 pos) => ImNodes.SetNodeGridSpacePos(id, pos);

        public override void PushColorStyle(NodesCol item, uint colour) => ImNodes.PushColorStyle((ImNodesCol)(int)item, colour);

        public override void PopColorStyle() => ImNodes.PopColorStyle();

        public override void BeginNode(int id) => ImNodes.BeginNode(id);

        public override void EndNode() => ImNodes.EndNode();

        public override void BeginNodeTitleBar() => ImNodes.BeginNodeTitleBar();

        public override void EndNodeTitleBar() => ImNodes.EndNodeTitleBar();

        public override void BeginInputAttribute(int id, PinShape shape) => ImNodes.BeginInputAttribute(id, (ImNodesPinShape)(int)shape);

        public override void EndInputAttribute() => ImNodes.EndInputAttribute();

        public override void BeginOutputAttribute(int id, PinShape shape) => ImNodes.BeginOutputAttribute(id, (ImNodesPinShape)(int)shape);

        public override void EndOutputAttribute() => ImNodes.EndOutputAttribute();

        public override void BeginStaticAttribute(int id) => ImNodes.BeginStaticAttribute(id);

        public override void EndStaticAttribute() => ImNodes.EndStaticAttribute();

        public override string State()
        {
            var s = new StringBuilder();
            int node = 0, pin = 0, attr = 0;
            s.Append("node ").Append(ImNodes.IsNodeHovered(ref node) ? node : -1);
            s.Append(", pin ").Append(ImNodes.IsPinHovered(ref pin) ? pin : -1);
            s.Append(", active ").Append(ImNodes.IsAnyAttributeActive(ref attr) ? attr : -1);
            Vector2 pan = ImNodes.EditorContextGetPanning();
            s.Append(", pan ").Append(Bits(pan));
            int n = ImNodes.NumSelectedNodes();
            var selected = new int[n];
            if (n > 0)
            {
                fixed (int* p = selected) ImNodes.GetSelectedNodes(p);
            }
            s.Append(", selected [").Append(string.Join(' ', selected)).Append(']');
            foreach (var sceneNode in Scene)
            {
                if (Shown[sceneNode.Id])
                    s.Append(", #").Append(sceneNode.Id).Append(' ').Append(Bits(ImNodes.GetNodeGridSpacePos(sceneNode.Id)));
            }
            return s.ToString();
        }

        public override void Dispose()
        {
            MakeCurrent();
            ImNodes.EditorContextSet(null);
            ImNodes.EditorContextFree(_editor);
            ImNodes.DestroyContext(_nodes);
            ImNodes.SetCurrentContext(null);
            ImNodes.SetImGuiContext(null);
            ImGui.DestroyContext(Gui);
        }
    }

    private sealed class PortSide : Side
    {
        private readonly NodesContext _nodes;
        private readonly EditorContext _editor;

        public PortSide(Variant variant)
        {
            Gui = HeadlessImGui.Create(Display);
            _nodes = NodeEditor.CreateContext();
            NodeEditor.SetCurrentContext(_nodes);
            _editor = NodeEditor.EditorContextCreate();
            NodeEditor.EditorContextSet(_editor);
            if (variant == Variant.Snapping)
            {
                var style = NodeEditor.GetStyle();
                style.Flags = NodesStyleFlags.GridLines | NodesStyleFlags.GridLinesPrimary | NodesStyleFlags.GridSnapping;
                style.PinOffset = 3f;
                NodeEditor.GetIO().EmulateThreeButtonMouse = ModifierKey.Alt;
            }
        }

        public override void MakeCurrent()
        {
            ImGui.SetCurrentContext(Gui);
            NodeEditor.SetCurrentContext(_nodes);
            NodeEditor.EditorContextSet(_editor);
        }

        public override void BeginNodeEditor() => NodeEditor.BeginNodeEditor();

        public override void EndNodeEditor() => NodeEditor.EndNodeEditor();

        public override void SetNodeGridSpacePos(int id, Vector2 pos) => NodeEditor.SetNodeGridSpacePos(id, pos);

        public override void PushColorStyle(NodesCol item, uint colour) => NodeEditor.PushColorStyle(item, colour);

        public override void PopColorStyle() => NodeEditor.PopColorStyle();

        public override void BeginNode(int id) => NodeEditor.BeginNode(id);

        public override void EndNode() => NodeEditor.EndNode();

        public override void BeginNodeTitleBar() => NodeEditor.BeginNodeTitleBar();

        public override void EndNodeTitleBar() => NodeEditor.EndNodeTitleBar();

        public override void BeginInputAttribute(int id, PinShape shape) => NodeEditor.BeginInputAttribute(id, shape);

        public override void EndInputAttribute() => NodeEditor.EndInputAttribute();

        public override void BeginOutputAttribute(int id, PinShape shape) => NodeEditor.BeginOutputAttribute(id, shape);

        public override void EndOutputAttribute() => NodeEditor.EndOutputAttribute();

        public override void BeginStaticAttribute(int id) => NodeEditor.BeginStaticAttribute(id);

        public override void EndStaticAttribute() => NodeEditor.EndStaticAttribute();

        public override string State()
        {
            var s = new StringBuilder();
            s.Append("node ").Append(NodeEditor.IsNodeHovered(out int node) ? node : -1);
            s.Append(", pin ").Append(NodeEditor.IsPinHovered(out int pin) ? pin : -1);
            s.Append(", active ").Append(NodeEditor.IsAnyAttributeActive(out int attr) ? attr : -1);
            s.Append(", pan ").Append(Bits(NodeEditor.EditorContextGetPanning()));
            var selected = new int[NodeEditor.NumSelectedNodes()];
            NodeEditor.GetSelectedNodes(selected);
            s.Append(", selected [").Append(string.Join(' ', selected)).Append(']');
            foreach (var sceneNode in Scene)
            {
                if (Shown[sceneNode.Id])
                    s.Append(", #").Append(sceneNode.Id).Append(' ').Append(Bits(NodeEditor.GetNodeGridSpacePos(sceneNode.Id)));
            }
            return s.ToString();
        }

        /// <summary>A node's rectangle on screen, as the last frame left it.</summary>
        public (Vector2 Min, Vector2 Max) NodeRect(int id)
        {
            MakeCurrent();
            var min = NodeEditor.GetNodeScreenSpacePos(id);
            return (min, min + NodeEditor.GetNodeDimensions(id));
        }

        /// <summary>A pin's centre on screen, as the last frame drew it.</summary>
        public Vector2 PinPos(int attributeId)
        {
            MakeCurrent();
            var pins = NodeEditor.Editor.Pins;
            return pins.Pool[ObjectPools.Find(pins, attributeId)].Pos;
        }

        /// <summary>The canvas's rectangle on screen.</summary>
        public (Vector2 Min, Vector2 Max) Canvas()
        {
            MakeCurrent();
            Rect r = NodeEditor.G.CanvasRectScreenSpace;
            return (r.Min, r.Max);
        }

        public override void Dispose()
        {
            MakeCurrent();
            NodeEditor.DestroyContext(_nodes);
            NodeEditor.SetCurrentContext(null);
            ImGui.DestroyContext(Gui);
        }
    }

    /// <summary>A vector with its exact bits, so a difference in the last
    /// place shows.</summary>
    private static string Bits(Vector2 v) =>
        $"({v.X:R}={BitConverter.SingleToInt32Bits(v.X):X8}, {v.Y:R}={BitConverter.SingleToInt32Bits(v.Y):X8})";

    /// <summary>Every draw list of the frame just rendered, as text: each
    /// command, vertex and index, floats by their bits. The texture a
    /// command draws with is left out: each context has its own font
    /// atlas.</summary>
    private static List<string> DrawData()
    {
        var lists = new List<string>();
        var data = ImGui.GetDrawData();
        for (int l = 0; l < data.CmdListsCount; l++)
        {
            ImDrawListPtr list = data.CmdLists[l];
            var s = new StringBuilder();
            for (int c = 0; c < list.CmdBuffer.Size; c++)
            {
                var cmd = list.CmdBuffer[c];
                s.Append("cmd ").Append(c).Append(": clip ")
                    .Append(Bits(new Vector2(cmd.ClipRect.X, cmd.ClipRect.Y))).Append(' ')
                    .Append(Bits(new Vector2(cmd.ClipRect.Z, cmd.ClipRect.W)))
                    .Append(", elems ").Append(cmd.ElemCount).Append(", idx ").Append(cmd.IdxOffset)
                    .Append(", vtx ").Append(cmd.VtxOffset).Append('\n');
            }
            for (int v = 0; v < list.VtxBuffer.Size; v++)
            {
                var vert = list.VtxBuffer[v];
                s.Append("vtx ").Append(v).Append(": ").Append(Bits(vert.Pos)).Append(' ')
                    .Append(Bits(vert.Uv)).Append(' ').Append(vert.Col.ToString("X8")).Append('\n');
            }
            s.Append("idx");
            for (int i = 0; i < list.IdxBuffer.Size; i++) s.Append(' ').Append(list.IdxBuffer[i]);
            lists.Add(s.ToString());
        }
        return lists;
    }

    /// <summary>The first line where two renders differ, with its
    /// neighbours, or null.</summary>
    private static string? FirstDifference(List<string> native, List<string> port)
    {
        if (native.Count != port.Count) return $"{native.Count} draw lists natively, {port.Count} in the port";
        for (int l = 0; l < native.Count; l++)
        {
            if (native[l] == port[l]) continue;
            string[] a = native[l].Split('\n'), b = port[l].Split('\n');
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
            {
                string x = i < a.Length ? a[i] : "(none)", y = i < b.Length ? b[i] : "(none)";
                if (x != y) return $"draw list {l}, line {i}:\n  imnodes: {Trim(x)}\n  port:    {Trim(y)}";
            }
        }
        return null;
    }

    private static string Trim(string s) => s.Length > 400 ? s[..400] + "..." : s;

    /// <summary>A point inside <paramref name="inside"/>, clear of the other
    /// rectangles and of every pin's hover circle (scanned from the top
    /// left, 12 px in).</summary>
    private static Vector2 Clear((Vector2 Min, Vector2 Max) inside, IEnumerable<(Vector2 Min, Vector2 Max)> others, IEnumerable<Vector2> pins)
    {
        for (float y = inside.Min.Y + 12; y < inside.Max.Y - 4; y += 3)
        {
            for (float x = inside.Min.X + 12; x < inside.Max.X - 4; x += 3)
            {
                var p = new Vector2(MathF.Floor(x), MathF.Floor(y));
                if (others.Any(o => p.X >= o.Min.X - 2 && p.Y >= o.Min.Y - 2 && p.X < o.Max.X + 2 && p.Y < o.Max.Y + 2)) continue;
                if (pins.Any(q => Vector2.Distance(p, q) < 14)) continue;
                return p;
            }
        }
        throw new InvalidOperationException($"no clear point in {inside}");
    }

    /// <summary>The mouse script: steps of (phase, frames, input), each
    /// input worked out from the port's last frame when the step starts.</summary>
    private static IEnumerable<(int Phase, int Frames, Func<PortSide, Input> Input)> Script(Variant variant)
    {
        Vector2 Empty(PortSide p)
        {
            var c = p.Canvas();
            return new Vector2(c.Max.X - 30, c.Max.Y - 30);
        }

        IEnumerable<Vector2> AllPins(PortSide p, params int[] nodes) =>
            nodes.SelectMany(n => new[] { p.PinPos(InAttr(n)), p.PinPos(OutAttr(n)) });

        // 0: settle, the mouse on empty canvas.
        yield return (0, 4, p => new Input(Empty(p)));
        // 1: over node 1 where node 2 doesn't cover it, then over node 2's
        // input pin, then over node 1's output pin, which node 2 covers.
        yield return (1, 3, p => new Input(Clear(p.NodeRect(1), [p.NodeRect(2)], AllPins(p, 1, 2))));
        yield return (1, 3, p => new Input(p.PinPos(InAttr(2))));
        yield return (1, 3, p => new Input(p.PinPos(OutAttr(1))));
        // 2: press on node 1's title bar, left of node 2, and drag it in two
        // steps; it comes to the front.
        Vector2 grab = default;
        yield return (2, 2, p => new Input(grab = p.NodeRect(1).Min + new Vector2(6, 6)));
        yield return (2, 2, p => new Input(grab, Left: true));
        yield return (2, 2, p => new Input(grab + new Vector2(15, 12), Left: true));
        yield return (2, 2, p => new Input(grab + new Vector2(30, 25), Left: true));
        yield return (2, 3, p => new Input(grab + new Vector2(30, 25)));
        // 3: pan with the middle button from empty canvas (with Alt and the
        // left button in the variant).
        Vector2 pan = default;
        bool alt = variant == Variant.Snapping;
        yield return (3, 2, p => new Input(pan = Empty(p)));
        yield return (3, 2, p => new Input(pan, Left: alt, Middle: !alt, Alt: alt));
        yield return (3, 2, p => new Input(pan - new Vector2(25, 15), Left: alt, Middle: !alt, Alt: alt));
        yield return (3, 2, p => new Input(pan - new Vector2(50, 30), Left: alt, Middle: !alt, Alt: alt));
        yield return (3, 2, p => new Input(pan - new Vector2(50, 30)));
        // 4: box-select node 3.
        Vector2 from = default, to = default;
        yield return (4, 2, p => new Input(from = p.NodeRect(3).Min - new Vector2(12, 12)));
        yield return (4, 2, p => new Input(from, Left: true));
        yield return (4, 2, p => new Input((from + (to = p.NodeRect(3).Max + new Vector2(12, 12))) / 2, Left: true));
        yield return (4, 2, p => new Input(to, Left: true));
        yield return (4, 3, p => new Input(to));
        // 5: Ctrl and a press on node 2 add it to the selection; a drag moves
        // both selected nodes.
        Vector2 two = default;
        yield return (5, 2, p => new Input(two = Clear(p.NodeRect(2), [p.NodeRect(1)], AllPins(p, 1, 2)), Ctrl: true));
        yield return (5, 2, p => new Input(two, Left: true, Ctrl: true));
        yield return (5, 2, p => new Input(two + new Vector2(10, 0), Left: true, Ctrl: true));
        yield return (5, 2, p => new Input(two + new Vector2(20, 0), Left: true, Ctrl: true));
        yield return (5, 3, p => new Input(two + new Vector2(20, 0)));
        // 6: drag node 4 out of the canvas to the left: the canvas auto-pans
        // while the mouse is out.
        Vector2 four = default;
        yield return (6, 2, p => new Input(four = Clear(p.NodeRect(4), [], AllPins(p, 4))));
        yield return (6, 2, p => new Input(four, Left: true));
        yield return (6, 4, p => new Input(new Vector2(6, four.Y), Left: true));
        yield return (6, 2, p => new Input(four, Left: true));
        yield return (6, 3, p => new Input(four));
        // 7: node 4 goes and node 5 comes, on top; press node 1's button.
        Vector2 button = default;
        yield return (7, 3, p => new Input(button = (p.ButtonMin + p.ButtonMax) / 2));
        yield return (7, 2, p => new Input(button, Left: true));
        yield return (7, 3, p => new Input(button));
        // 8: over node 5's title, then a click on empty canvas clears the
        // selection.
        yield return (8, 3, p => new Input(p.NodeRect(5).Min + new Vector2(10, 6)));
        Vector2 empty = default;
        yield return (8, 2, p => new Input(empty = Empty(p)));
        yield return (8, 2, p => new Input(empty, Left: true));
        yield return (8, 3, p => new Input(empty));
        // 9: over node 3's pins, drawn in its own colours.
        yield return (9, 3, p => new Input(p.PinPos(InAttr(3))));
        yield return (9, 3, p => new Input(p.PinPos(OutAttr(3))));
    }

    [Theory]
    [InlineData(Variant.Defaults)]
    [InlineData(Variant.Snapping)]
    public void ThePortDrawsAndBehavesAsImnodes(Variant variant)
    {
        using var native = new NativeSide(variant);
        using var port = new PortSide(variant);
        int frame = 0;
        var seen = new List<string>();
        foreach (var (phase, frames, input) in Script(variant))
        {
            var step = input(port);
            for (int i = 0; i < frames; i++, frame++)
            {
                native.Frame(step, phase);
                var nativeDraw = DrawData();
                string nativeState = native.State();
                port.Frame(step, phase);
                var portDraw = DrawData();
                string portState = port.State();

                string? diff = FirstDifference(nativeDraw, portDraw);
                Assert.True(diff is null, $"frame {frame} (phase {phase}, mouse {step}): {diff}");
                Assert.True(nativeState == portState, $"frame {frame} (phase {phase}, mouse {step}):\n  imnodes: {nativeState}\n  port:    {portState}");
                seen.Add($"{phase}|{portState}");
            }
        }
        Assert.True(frame > 80, $"the script ran {frame} frames");

        // The script did what it says, so the comparison covered it.
        string all = string.Join('\n', seen);
        bool Saw(int phase, string text) => seen.Any(s => s.StartsWith($"{phase}|", StringComparison.Ordinal) && s.Contains(text, StringComparison.Ordinal));
        Assert.True(Saw(1, "node 1, pin -1"), "node 1 hovered\n" + all);
        Assert.True(Saw(1, "node -1, pin 21"), "node 2's input pin hovered\n" + all);
        Assert.True(Saw(1, "node 2, pin -1"), "node 1's covered pin left to node 2\n" + all);
        Assert.True(Saw(2, "selected [1]"), "node 1 selected by its press\n" + all);
        Assert.True(Saw(4, "selected [3]"), "node 3 box-selected\n" + all);
        Assert.True(Saw(5, "selected [3 2]"), "node 2 added with Ctrl\n" + all);
        Assert.True(Saw(7, "active 12"), "node 1's button held\n" + all);
        Assert.True(Saw(8, "selected []"), "the selection cleared\n" + all);
        Assert.True(Saw(9, "pin 31") && Saw(9, "pin 33"), "node 3's pins hovered\n" + all);
        // Positions and panning moved as the drags and pans say (bits aside).
        string Pan(int phase) => seen.Last(s => s.StartsWith($"{phase}|", StringComparison.Ordinal)).Split(", pan ")[1].Split(", selected")[0];
        Assert.NotEqual(Pan(2), Pan(3));
        Assert.NotEqual(Pan(5), Pan(6)); // auto-pan, while node 4 was dragged out
    }

    /// <summary>
    /// Once warm, a frame of the port allocates nothing on the managed heap
    /// (the plan's rule for the port, as ImGui's own frames): the script runs
    /// twice, and the second time round, with every pool, list and map
    /// already grown, the frames themselves add no bytes. Node 4 leaves and
    /// node 5 comes in the first pass and the other way round in the second,
    /// so freed slots are reused too. The mouse is worked out outside the
    /// measured frame (that uses LINQ).
    /// </summary>
    [Theory]
    [InlineData(Variant.Defaults)]
    [InlineData(Variant.Snapping)]
    public void WarmFramesOfThePortAllocateNothing(Variant variant)
    {
        using var port = new PortSide(variant);
        long warm = 0;
        int frames = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var (phase, count, input) in Script(variant))
            {
                var step = input(port);
                for (int i = 0; i < count; i++)
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    port.Frame(step, phase);
                    long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                    if (pass == 1)
                    {
                        warm += bytes;
                        frames++;
                    }
                }
            }
        }
        Assert.True(frames > 80, $"the second pass ran {frames} frames");
        Assert.Equal(0, warm);
    }
}
