using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ImPatch;
using Hexa.NET.ImGui;

namespace ImPatch.Tests;

/// <summary>
/// The port against what imnodes itself did: a
/// scene of nodes, title bars, attributes, pins, links and a minimap, driven
/// by a scripted mouse through the port in a headless ImGui context, frame by
/// frame against a recording of native imnodes (Hexa.NET.ImNodes,
/// cimnodes.dll) running the same script. The test keeps its links as an app
/// does, adding the links the library reports made (one link per input, as
/// the editor's cable rules allow, so it refuses a second) and removing the
/// ones it reports destroyed. Every frame, every draw list ImGui renders
/// (vertices, indices, commands, by a fingerprint) and what the library
/// reports (hover, positions, panning, selection, the link events, the
/// minimap's hover callback) must match the recording, bit for bit. The mouse hovers nodes and
/// pins (one pin covered by another node), drags a node behind another to
/// the front, pans, box-selects nodes and links, Ctrl-adds to the selection
/// and drags two nodes, drags a node out of the canvas so it auto-pans,
/// presses a button inside a node, and clicks empty canvas; a node comes and
/// one goes, with their links. Then it hovers a link (by its middle, below
/// its end, beside its last segment), clicks it with a node selected,
/// box-selects it alone, makes links from an output and from an input (over
/// pins that make their links on snapping, in the variant), passes over a
/// pin of the same kind, drags a duplicate, has a link refused, drags from a
/// linked input out of the canvas and drops it on the minimap (which
/// detaches it, in the variant), detaches links with Ctrl at a pin and along
/// a curve, and hovers, presses and drags in the minimap. Then, with the
/// view panned back near the start: a node taken out of the selection with
/// the modifier and held stays hovered and doesn't move; a link dragged from
/// a node to its own input is dropped; a link made on snapping that the app
/// refuses is dragged off the pin again; a narrow box across a link's last
/// segment takes it; a link that runs from right to left is hovered beside
/// its bulge; a link dragged over the minimap leaves its nodes unhovered;
/// clicks set the depth order and a box round two nodes lifts them in
/// imnodes' order; and with one node left and no minimap, a press where the
/// minimap was starts a box. Each frame also compares IsAttributeActive for
/// every attribute.
/// </summary>
/// <remarks>
/// <para>This test once ran native imnodes beside the port, in a second
/// ImGui context, and compared the two directly. The recordings (one file
/// per <see cref="Variant"/>) were made from native imnodes then, when the
/// port matched every line of all three, and imnodes was removed after. A
/// line is a frame: its number and phase, a fingerprint of each draw list
/// (<see cref="Fingerprint"/>), and the state as text.</para>
/// <para>There is a set of recordings for each maker of CPU, in
/// <c>Reference/nodeoracle/intel/</c>, <c>amd/</c> and so on, and the test
/// reads the one for the CPU it runs on (<see cref="CpuVendor"/>). The
/// fingerprints are bit for bit, and native ImGui normalises its lines'
/// widths with SSE's approximate reciprocal square root, whose low bits
/// Intel and AMD compute differently: anti-aliased lines move by a few
/// ten-thousandths of a pixel, and where the editor auto-pans, positions
/// drift. Native imnodes was recorded on Intel; the AMD set is the port's
/// own, recorded on an AMD CPU from a build that matched the Intel set
/// line for line. A CPU with no set fails, and says how to make one.</para>
/// <para>To change the port on purpose (a feature that draws links
/// differently, say, or a new depth order), set
/// <c>IMPATCH_RERECORD_ORACLE=1</c> and run this test: it writes the
/// port's own recordings over this CPU's set in the source tree, then
/// fails, so a rerecording never passes unseen. Review the diff (the events
/// and state should mostly stay put), commit it, and run again without the
/// variable. Then rerecord the other makers' sets on their CPUs (CI runs on
/// AMD), and check that their state changed as this one's did. From then
/// on the recording is the port's, not imnodes': git history keeps
/// imnodes' own.</para>
/// </remarks>
[Collection(ImGuiContextCollection.Name)]
public class NodeEditorOracleTests
{
    /// <summary>Set to 1 to write the port's recordings over the source
    /// tree's (see the remarks).</summary>
    private const string RerecordVariable = "IMPATCH_RERECORD_ORACLE";

    private static readonly Vector2 Display = new(800, 600);
    private static readonly Vector2 HostPos = new(20, 20);
    private static readonly Vector2 HostSize = new(760, 560);

    /// <summary>The style and IO a run uses: imnodes' defaults with the
    /// minimap at the bottom left, or a variant with primary grid lines, grid
    /// snapping, pins set out from the edge, no node outline, Alt as the
    /// three-button-mouse emulation, other link and minimap sizes, the
    /// minimap at the top right, and two attribute flags: node 2's input and
    /// node 5's output make their links on snapping, and a drag from node 5's
    /// input detaches its link. Ctrl+click detaches links in both, as in the
    /// app. Or a styled variant: imnodes' classic colours with hovered and
    /// selected node colours of their own, every style variable pushed
    /// through PushStyleVar to a value of its own (the pin offset first),
    /// Shift to add to the selection and to detach links, the right button
    /// to pan, a button in node 3's input attribute, the view panned at the
    /// start, and the minimap at the top left.</summary>
    public enum Variant
    {
        Defaults,
        Snapping,
        Styled,
    }

    /// <summary>One frame's input. <c>Ctrl</c> is the variant's modifier
    /// (Shift in the styled one) and <c>Middle</c> its panning button (the
    /// right one in the styled variant); <c>Pan</c>, when set, resets the
    /// panning before the frame.</summary>
    private readonly record struct Input(
        Vector2 Mouse, bool Left = false, bool Middle = false, bool Ctrl = false, bool Alt = false, Vector2? Pan = null);

    /// <summary>A node of the scene, shown in phases <paramref name="From"/>
    /// to <paramref name="Until"/> (exclusive).</summary>
    private sealed record SceneNode(
        int Id, Vector2 Pos, string? Title, PinShape In, PinShape Out,
        bool Coloured = false, bool Button = false, int From = 0, int Until = int.MaxValue);

    private static readonly SceneNode[] Scene =
    [
        new(1, new Vector2(40, 40), "osc (#1)", PinShape.CircleFilled, PinShape.CircleFilled, Button: true, Until: 22),
        new(2, new Vector2(80, 70), "filter (#2)", PinShape.Triangle, PinShape.TriangleFilled, Until: 22),
        new(3, new Vector2(420, 260), "mixer (#3)", PinShape.Quad, PinShape.QuadFilled, Coloured: true, Until: 22),
        new(4, new Vector2(60, 330), null, PinShape.Circle, PinShape.CircleFilled, Until: 7),
        new(5, new Vector2(300, 60), "late (#5)", PinShape.CircleFilled, PinShape.Circle, From: 7),
    ];

    private static int InAttr(int node) => node * 10 + 1;

    private static int StaticAttr(int node) => node * 10 + 2;

    private static int OutAttr(int node) => node * 10 + 3;

    /// <summary>A link of the scene: its id and its two attributes.</summary>
    private readonly record struct Cable(int Id, int Start, int End);

    /// <summary>The links a side starts with: node 1 to node 3, node 3 to
    /// node 4 (while node 4 is shown) and node 2 to node 5 (once node 5 is).
    /// A link is submitted only while both its nodes are.</summary>
    private static readonly Cable[] InitialCables =
    [
        new(1, OutAttr(1), InAttr(3)),
        new(2, OutAttr(3), InAttr(4)),
        new(3, OutAttr(2), InAttr(5)),
    ];

    /// <summary>The attribute flags on a node's output in a variant.</summary>
    private static AttributeFlags OutFlags(int node, Variant variant) =>
        variant == Variant.Snapping && node == 5 ? AttributeFlags.EnableLinkCreationOnSnap : AttributeFlags.None;

    /// <summary>The attribute flags on a node's input in a variant.</summary>
    private static AttributeFlags InFlags(int node, Variant variant) => variant != Variant.Snapping
        ? AttributeFlags.None
        : node switch
        {
            2 => AttributeFlags.EnableLinkCreationOnSnap,
            5 => AttributeFlags.EnableLinkDetachWithDragClick,
            _ => AttributeFlags.None,
        };

    /// <summary>The styled variant's colours over imnodes' classic ones:
    /// hovered and selected nodes in colours of their own.</summary>
    private static readonly (ImPatchCol Item, uint Colour)[] StyledColours =
    [
        (ImPatchCol.NodeBackgroundHovered, 0xFF504038),
        (ImPatchCol.NodeBackgroundSelected, 0xFF385038),
        (ImPatchCol.TitleBarHovered, 0xFFA05080),
        (ImPatchCol.TitleBarSelected, 0xFF50A0C0),
    ];

    /// <summary>The styled variant's float style values, pushed in this
    /// order: the pin offset first, so a push that lands in another field
    /// shows.</summary>
    private static readonly (ImPatchStyleVar Var, float Value)[] StyledFloats =
    [
        (ImPatchStyleVar.PinOffset, -2f),
        (ImPatchStyleVar.GridSpacing, 32f),
        (ImPatchStyleVar.NodeCornerRounding, 6f),
        (ImPatchStyleVar.NodeBorderThickness, 2f),
        (ImPatchStyleVar.LinkThickness, 3.5f),
        (ImPatchStyleVar.LinkLineSegmentsPerLength, 0.08f),
        (ImPatchStyleVar.LinkHoverDistance, 9f),
        (ImPatchStyleVar.PinCircleRadius, 5f),
        (ImPatchStyleVar.PinQuadSideLength, 8f),
        (ImPatchStyleVar.PinTriangleSideLength, 10.5f),
        (ImPatchStyleVar.PinLineThickness, 1.5f),
        (ImPatchStyleVar.PinHoverRadius, 12f),
    ];

    /// <summary>The styled variant's vector style values.</summary>
    private static readonly (ImPatchStyleVar Var, Vector2 Value)[] StyledVectors =
    [
        (ImPatchStyleVar.NodePadding, new Vector2(6f, 7f)),
        (ImPatchStyleVar.MiniMapPadding, new Vector2(7f, 6f)),
        (ImPatchStyleVar.MiniMapOffset, new Vector2(5f, 9f)),
    ];

    /// <summary>The styled variant's panning at the start, which keeps the
    /// nodes clear of its minimap in the top left corner.</summary>
    private static readonly Vector2 StyledPan = new(150, 100);

    /// <summary>The scene over one library and its own ImGui context. Once
    /// there were two sides, native imnodes and the port; only the
    /// port's is left (<see cref="PortSide"/>).</summary>
    private abstract class Side : IDisposable
    {
        public ImGuiContextPtr Gui;
        public Variant Variant;
        public readonly float[] Values = new float[8];
        public readonly bool[] Shown = new bool[8];
        public Vector2 ButtonMin, ButtonMax;

        /// <summary>The button in node 3's input attribute (styled variant).</summary>
        public Vector2 PinButtonMin, PinButtonMax;

        /// <summary>The attributes IsAttributeActive named this frame: bit
        /// 3 × node id + 0, 1 or 2 for its input, static and output
        /// attribute.</summary>
        public int ActiveAttributes;

        /// <summary>The links, as the app keeps its cables.</summary>
        public readonly Cable[] Cables = new Cable[16];
        public int CableCount;
        private int _nextCableId;

        /// <summary>The nodes the minimap's hover callback named this frame,
        /// one bit per id.</summary>
        public int MiniMapHovers;

        public void ResetCables()
        {
            InitialCables.CopyTo(Cables, 0);
            CableCount = InitialCables.Length;
            _nextCableId = InitialCables.Length + 1;
        }

        private void AddCable(int start, int end) => Cables[CableCount++] = new Cable(_nextCableId++, start, end);

        /// <summary>Whether an input has its link already: the app, like
        /// the editor's cable rules, takes one link per input and refuses
        /// the rest.</summary>
        private bool Fed(int input)
        {
            for (int i = 0; i < CableCount; i++)
            {
                if (Cables[i].End == input) return true;
            }
            return false;
        }

        private void RemoveCable(int id)
        {
            for (int i = 0; i < CableCount; i++)
            {
                if (Cables[i].Id != id) continue;
                Array.Copy(Cables, i + 1, Cables, i, CableCount - i - 1);
                CableCount--;
                return;
            }
            throw new InvalidOperationException($"no link {id} to destroy");
        }

        public abstract void MakeCurrent();

        public abstract void BeginNodeEditor();

        public abstract void EndNodeEditor();

        public abstract void SetNodeGridSpacePos(int id, Vector2 pos);

        public abstract void PushColorStyle(ImPatchCol item, uint colour);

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

        public abstract void PushAttributeFlag(AttributeFlags flag);

        public abstract void PopAttributeFlag();

        public abstract void Link(int id, int start, int end);

        public abstract void MiniMap(float fraction, MiniMapLocation location);

        public abstract void ResetPanning(Vector2 pan);

        public abstract bool AttributeActive();

        public abstract bool LinkCreated(out int start, out int end);

        public abstract bool LinkDestroyed(out int id);

        public abstract string State();

        public abstract void Dispose();

        /// <summary>One frame of the scene, as an app would draw it.</summary>
        public void Frame(Input input, int phase)
        {
            MakeCurrent();
            var io = ImGui.GetIO();
            bool styled = Variant == Variant.Styled;
            io.AddKeyEvent(ImGuiKey.ModCtrl, input.Ctrl && !styled);
            io.AddKeyEvent(ImGuiKey.ModShift, input.Ctrl && styled);
            io.AddKeyEvent(ImGuiKey.ModAlt, input.Alt);
            io.AddMousePosEvent(input.Mouse.X, input.Mouse.Y);
            io.AddMouseButtonEvent(0, input.Left);
            io.AddMouseButtonEvent(styled ? 1 : 2, input.Middle);
            ImGui.NewFrame();
            ImGui.SetNextWindowPos(HostPos);
            ImGui.SetNextWindowSize(HostSize);
            ImGui.Begin("host", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);
            ImGui.TextUnformatted("header");
            MiniMapHovers = 0;
            ActiveAttributes = 0;
            if (input.Pan is Vector2 pan) ResetPanning(pan);
            BeginNodeEditor();
            foreach (var node in Scene)
            {
                bool wasShown = Shown[node.Id];
                Shown[node.Id] = phase >= node.From && phase < node.Until;
                if (!Shown[node.Id]) continue;
                // Placed whenever it (re)appears, as the app places a module it adds.
                if (!wasShown) SetNodeGridSpacePos(node.Id, node.Pos);
                if (node.Coloured)
                {
                    PushColorStyle(ImPatchCol.TitleBar, 0xFF2020C0);
                    PushColorStyle(ImPatchCol.NodeBackground, 0xFF303060);
                    PushColorStyle(ImPatchCol.Pin, 0xFF00C0C0);
                    PushColorStyle(ImPatchCol.PinHovered, 0xFF00FFFF);
                }
                BeginNode(node.Id);
                if (node.Title is not null)
                {
                    BeginNodeTitleBar();
                    ImGui.TextUnformatted(node.Title);
                    EndNodeTitleBar();
                }
                AttributeFlags flags = InFlags(node.Id, Variant);
                if (flags != AttributeFlags.None) PushAttributeFlag(flags);
                BeginInputAttribute(InAttr(node.Id), node.In);
                ImGui.TextUnformatted("< in");
                if (styled && node.Id == 3)
                {
                    // A control inside a pin's attribute.
                    ImGui.SameLine();
                    ImGui.SmallButton("jack");
                    PinButtonMin = ImGui.GetItemRectMin();
                    PinButtonMax = ImGui.GetItemRectMax();
                }
                EndInputAttribute();
                if (AttributeActive()) ActiveAttributes |= 1 << (node.Id * 3);
                if (flags != AttributeFlags.None) PopAttributeFlag();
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
                if (AttributeActive()) ActiveAttributes |= 1 << (node.Id * 3 + 1);
                AttributeFlags outFlags = OutFlags(node.Id, Variant);
                if (outFlags != AttributeFlags.None) PushAttributeFlag(outFlags);
                BeginOutputAttribute(OutAttr(node.Id), node.Out);
                ImGui.TextUnformatted("out >");
                EndOutputAttribute();
                if (AttributeActive()) ActiveAttributes |= 1 << (node.Id * 3 + 2);
                if (outFlags != AttributeFlags.None) PopAttributeFlag();
                EndNode();
                if (node.Coloured)
                {
                    for (int i = 0; i < 4; i++) PopColorStyle();
                }
            }
            for (int c = 0; c < CableCount; c++)
            {
                Cable cable = Cables[c];
                if (!Shown[cable.Start / 10] || !Shown[cable.End / 10]) continue;
                // Links from node 3 in their own colours, as the app colours
                // cables by kind.
                bool coloured = cable.Start / 10 == 3;
                if (coloured)
                {
                    PushColorStyle(ImPatchCol.Link, 0xC040C0FF);
                    PushColorStyle(ImPatchCol.LinkHovered, 0xFF60E0FF);
                    PushColorStyle(ImPatchCol.LinkSelected, 0xFFFFFFFF);
                }
                Link(cable.Id, cable.Start, cable.End);
                if (coloured)
                {
                    for (int i = 0; i < 3; i++) PopColorStyle();
                }
            }
            // From phase 22 there is no minimap (its last place stays behind).
            if (phase < 22)
            {
                if (Variant == Variant.Snapping) MiniMap(0.25f, MiniMapLocation.TopRight);
                else if (styled) MiniMap(0.2f, MiniMapLocation.TopLeft);
                else MiniMap(0.2f, MiniMapLocation.BottomLeft);
            }
            EndNodeEditor();
            // The app's part: keep the links as the library reports.
            if (LinkDestroyed(out int gone)) RemoveCable(gone);
            if (LinkCreated(out int start, out int end) && !Fed(end)) AddCable(start, end);
            ImGui.End();
            ImGui.Render();
        }
    }

    private sealed class PortSide : Side
    {
        private readonly ImPatchContext _nodes;
        private readonly EditorContext _editor;

        // Cached, so passing it allocates nothing.
        private static readonly MiniMapNodeHoveringCallback s_hover = (id, side) => ((PortSide)side!).MiniMapHovers |= 1 << id;

        public PortSide(Variant variant)
        {
            Variant = variant;
            ResetCables();
            Gui = HeadlessImGui.Create(Display);
            _nodes = NodeEditor.CreateContext();
            NodeEditor.SetCurrentContext(_nodes);
            _editor = NodeEditor.EditorContextCreate();
            NodeEditor.EditorContextSet(_editor);
            NodeEditor.GetIO().LinkDetachWithModifierClick = ModifierKey.Ctrl;
            if (variant == Variant.Snapping)
            {
                var style = NodeEditor.GetStyle();
                style.Flags = ImPatchStyleFlags.GridLines | ImPatchStyleFlags.GridLinesPrimary | ImPatchStyleFlags.GridSnapping;
                style.PinOffset = 3f;
                style.LinkThickness = 2.5f;
                style.LinkLineSegmentsPerLength = 0.05f;
                style.LinkHoverDistance = 8f;
                style.MiniMapPadding = new Vector2(6f, 5f);
                style.MiniMapOffset = new Vector2(10f, 6f);
                NodeEditor.GetIO().EmulateThreeButtonMouse = ModifierKey.Alt;
            }
            else if (variant == Variant.Styled)
            {
                var style = NodeEditor.GetStyle();
                NodeEditor.StyleColorsClassic(style);
                style.Flags = ImPatchStyleFlags.NodeOutline | ImPatchStyleFlags.GridLines | ImPatchStyleFlags.GridLinesPrimary;
                foreach (var (item, colour) in StyledColours) style.Colors[(int)item] = colour;
                foreach (var (v, value) in StyledFloats) NodeEditor.PushStyleVar(v, value);
                foreach (var (v, value) in StyledVectors) NodeEditor.PushStyleVar(v, value);
                var io = NodeEditor.GetIO();
                io.MultipleSelectModifier = ModifierKey.Shift;
                io.LinkDetachWithModifierClick = ModifierKey.Shift;
                io.AltMouseButton = ImGuiMouseButton.Right;
                io.AutoPanningSpeed = 700f;
                NodeEditor.EditorContextResetPanning(StyledPan);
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

        public override void PushColorStyle(ImPatchCol item, uint colour) => NodeEditor.PushColorStyle(item, colour);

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

        public override void PushAttributeFlag(AttributeFlags flag) => NodeEditor.PushAttributeFlag(flag);

        public override void PopAttributeFlag() => NodeEditor.PopAttributeFlag();

        public override void Link(int id, int start, int end) => NodeEditor.Link(id, start, end);

        public override void MiniMap(float fraction, MiniMapLocation location) =>
            NodeEditor.MiniMap(fraction, location, s_hover, this);

        public override void ResetPanning(Vector2 pan) => NodeEditor.EditorContextResetPanning(pan);

        public override bool AttributeActive() => NodeEditor.IsAttributeActive();

        public override bool LinkCreated(out int start, out int end) => NodeEditor.IsLinkCreated(out start, out end);

        public override bool LinkDestroyed(out int id) => NodeEditor.IsLinkDestroyed(out id);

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
            var links = new int[NodeEditor.NumSelectedLinks()];
            NodeEditor.GetSelectedLinks(links);
            bool isCreated = NodeEditor.IsLinkCreated(out int sn, out int sa, out int en, out int ea, out bool snap);
            AppendLinks(s, NodeEditor.IsLinkHovered(out int link) ? link : -1, links,
                NodeEditor.IsLinkStarted(out int started) ? started : -1,
                NodeEditor.IsLinkDropped(out int dropped, true) ? dropped : -1,
                NodeEditor.IsLinkDropped(out int droppedOwn, false) ? droppedOwn : -1,
                isCreated ? $"{sn}.{sa}>{en}.{ea}{(snap ? " snap" : "")}" : "-",
                NodeEditor.IsLinkDestroyed(out int destroyed) ? destroyed : -1);
            return s.ToString();
        }

        /// <summary>A point of a link's curve as the port computes it, from
        /// its output's pin (t = 0) to its input's (t = 1).</summary>
        public Vector2 CurvePoint(int outAttr, int inAttr, float t)
        {
            MakeCurrent();
            var pins = NodeEditor.Editor.Pins;
            var start = pins.Pool[ObjectPools.Find(pins, outAttr)];
            var end = pins.Pool[ObjectPools.Find(pins, inAttr)];
            var cb = NodeEditor.GetCubicBezier(start.Pos, end.Pos, start.Type, NodeEditor.GetStyle().LinkLineSegmentsPerLength);
            return NodeEditor.EvalCubicBezier(t, cb.P0, cb.P1, cb.P2, cb.P3);
        }

        /// <summary>
        /// A whole-pixel point (ImGui floors the mouse) below a link's lower
        /// end, so outside the box round its four control points, yet nearer
        /// the curve than the hover distance and clear of pins and nodes. The
        /// link is hovered there only because imnodes grows that box by the
        /// hover distance before it measures.
        /// </summary>
        public Vector2 BelowLink(int outAttr, int inAttr)
        {
            var (cb, style) = Curve(outAttr, inAttr);
            Vector2 low = cb.P0.Y > cb.P3.Y ? cb.P0 : cb.P3;
            float bottom = MathF.Max(MathF.Max(cb.P0.Y, cb.P1.Y), MathF.Max(cb.P2.Y, cb.P3.Y));
            for (int dy = 1; dy < style.LinkHoverDistance; dy++)
            {
                for (int dx = -30; dx <= 30; dx++)
                {
                    var m = new Vector2(MathF.Floor(low.X) + dx, MathF.Floor(bottom) + dy);
                    if (Clear(m, style) &&
                        NodeEditor.GetDistanceToCubicBezier(m, cb, cb.NumSegments) < style.LinkHoverDistance - 0.5f)
                    {
                        return m;
                    }
                }
            }
            throw new InvalidOperationException($"no point below link {outAttr}>{inAttr}");
        }

        /// <summary>
        /// A whole-pixel point beside a link's last straight segment, the one
        /// into its input's pin: nearer that segment than the hover distance,
        /// but farther than it from every other segment, and clear of pins and
        /// nodes. Only the last segment can make the link hovered there.
        /// </summary>
        public Vector2 BesideLastSegment(int outAttr, int inAttr)
        {
            var (cb, style) = Curve(outAttr, inAttr);
            int n = cb.NumSegments;
            float step = 1.0f / n;
            Vector2 At(int i) => NodeEditor.EvalCubicBezier(step * i, cb.P0, cb.P1, cb.P2, cb.P3);
            float Distance(Vector2 m, int first, int last)
            {
                float best = float.MaxValue;
                for (int i = first; i <= last; i++)
                {
                    Vector2 q = NodeEditor.LineClosestPoint(At(i - 1), At(i), m);
                    best = MathF.Min(best, MathF.Sqrt(NodeEditor.LengthSqr(m - q)));
                }
                return best;
            }
            Vector2 mid = (At(n - 1) + At(n)) / 2;
            for (int dy = -12; dy <= 12; dy++)
            {
                for (int dx = -12; dx <= 12; dx++)
                {
                    var m = new Vector2(MathF.Floor(mid.X) + dx, MathF.Floor(mid.Y) + dy);
                    if (Clear(m, style) &&
                        Distance(m, n, n) < style.LinkHoverDistance - 0.5f &&
                        Distance(m, 1, n - 1) >= style.LinkHoverDistance + 0.5f)
                    {
                        return m;
                    }
                }
            }
            throw new InvalidOperationException($"no point beside the last segment of link {outAttr}>{inAttr}");
        }

        /// <summary>
        /// A narrow box, as the two corners a drag goes between, straight
        /// across a link's last straight segment (the one into its input's
        /// pin) and across no other, holding neither end; its corners are clear
        /// of pins, nodes and links, so a press there starts a box. Only that
        /// last segment can make the box take the link.
        /// </summary>
        public (Vector2 From, Vector2 To) AcrossLastSegment(int outAttr, int inAttr)
        {
            var (cb, style) = Curve(outAttr, inAttr);
            int n = cb.NumSegments;
            float step = 1.0f / n;
            Vector2 At(int i) => NodeEditor.EvalCubicBezier(step * i, cb.P0, cb.P1, cb.P2, cb.P3);
            Vector2 a = At(n - 1), b = At(n);
            float reach = style.LinkHoverDistance + 1;
            for (int dx = 0; dx <= 8; dx++)
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    float x = MathF.Floor((a.X + b.X) / 2) + sign * dx;
                    float y = MathF.Floor((a.Y + b.Y) / 2);
                    for (int h = (int)reach + 1; h <= reach + 12; h++)
                    {
                        Vector2 from = new(x - 1, y - h), to = new(x + 1, y + h);
                        var box = new Rect(from, to);
                        bool others = false;
                        for (int i = 1; i < n && !others; i++)
                            others = NodeEditor.RectangleOverlapsLineSegment(box, At(i - 1), At(i));
                        if (others || !NodeEditor.RectangleOverlapsLineSegment(box, a, b) ||
                            box.Contains(cb.P0) || box.Contains(cb.P3))
                        {
                            continue;
                        }
                        if (Free(from) && Free(to)) return (from, to);
                    }
                }
            }
            throw new InvalidOperationException($"no box across the last segment of link {outAttr}>{inAttr}");
        }

        /// <summary>
        /// A whole-pixel point beside the bulge of a link that runs from right
        /// to left, past its output's pin: nearer the curve than the hover
        /// distance, but outside the box round the link's two ends grown by
        /// that distance, and clear of pins and nodes. The link is hovered
        /// there only because imnodes' box round the curve takes in its inner
        /// control points too.
        /// </summary>
        public Vector2 BesideBulge(int outAttr, int inAttr)
        {
            var (cb, style) = Curve(outAttr, inAttr);
            float d = style.LinkHoverDistance;
            float right = MathF.Max(cb.P0.X, cb.P3.X) + d;
            for (int dy = -20; dy <= 20; dy++)
            {
                for (float x = MathF.Floor(right) + 1; x <= right + d; x++)
                {
                    var m = new Vector2(x, MathF.Floor(cb.P0.Y) + dy);
                    if (Clear(m, style) && NodeEditor.GetDistanceToCubicBezier(m, cb, cb.NumSegments) < d - 0.5f)
                        return m;
                }
            }
            throw new InvalidOperationException($"no point beside the bulge of link {outAttr}>{inAttr}");
        }

        /// <summary>A box round two nodes, 8 px out, as its two corners; the
        /// first is free for a press.</summary>
        public (Vector2 Min, Vector2 Max) Around(int first, int second)
        {
            var (aMin, aMax) = NodeRect(first);
            var (bMin, bMax) = NodeRect(second);
            var min = new Vector2(MathF.Floor(MathF.Min(aMin.X, bMin.X)) - 8, MathF.Floor(MathF.Min(aMin.Y, bMin.Y)) - 8);
            var max = new Vector2(MathF.Floor(MathF.Max(aMax.X, bMax.X)) + 8, MathF.Floor(MathF.Max(aMax.Y, bMax.Y)) + 8);
            if (!Free(min)) throw new InvalidOperationException($"the corner {min} of the box round nodes {first} and {second} is taken");
            return (min, max);
        }

        /// <summary>Whether a press at <paramref name="m"/> would be over no
        /// pin, node or link (with a pixel to spare) and outside the
        /// minimap.</summary>
        private bool Free(Vector2 m)
        {
            var style = NodeEditor.GetStyle();
            if (!Clear(m, style)) return false;
            var editor = NodeEditor.Editor;
            Rect map = editor.MiniMapRectScreenSpace;
            if (m.X >= map.Min.X - 1 && m.Y >= map.Min.Y - 1 && m.X <= map.Max.X + 1 && m.Y <= map.Max.Y + 1) return false;
            for (int i = 0; i < editor.Links.Pool.Count; i++)
            {
                if (!editor.Links.InUse[i]) continue;
                var link = editor.Links.Pool[i];
                var start = editor.Pins.Pool[link.StartPinIdx];
                var end = editor.Pins.Pool[link.EndPinIdx];
                var cb = NodeEditor.GetCubicBezier(start.Pos, end.Pos, start.Type, style.LinkLineSegmentsPerLength);
                if (NodeEditor.GetDistanceToCubicBezier(m, cb, cb.NumSegments) < style.LinkHoverDistance + 1) return false;
            }
            return true;
        }

        /// <summary>A link's curve as the port works it out, and the style.</summary>
        private (NodeEditor.CubicBezier Curve, ImPatchStyle Style) Curve(int outAttr, int inAttr)
        {
            MakeCurrent();
            var pins = NodeEditor.Editor.Pins;
            var start = pins.Pool[ObjectPools.Find(pins, outAttr)];
            var end = pins.Pool[ObjectPools.Find(pins, inAttr)];
            var style = NodeEditor.GetStyle();
            return (NodeEditor.GetCubicBezier(start.Pos, end.Pos, start.Type, style.LinkLineSegmentsPerLength), style);
        }

        /// <summary>Whether the mouse at <paramref name="m"/> would be over no
        /// pin and no node (with a pixel to spare).</summary>
        private bool Clear(Vector2 m, ImPatchStyle style)
        {
            var pins = NodeEditor.Editor.Pins;
            float reach = style.PinHoverRadius + 1;
            for (int i = 0; i < pins.Pool.Count; i++)
            {
                if (pins.InUse[i] && NodeEditor.LengthSqr(pins.Pool[i].Pos - m) < reach * reach) return false;
            }
            foreach (var node in Scene)
            {
                if (!Shown[node.Id]) continue;
                var (min, max) = NodeRect(node.Id);
                if (m.X >= min.X - 1 && m.Y >= min.Y - 1 && m.X <= max.X + 1 && m.Y <= max.Y + 1) return false;
            }
            return true;
        }

        /// <summary>The minimap's rectangle, as the last frame laid it out.</summary>
        public (Vector2 Min, Vector2 Max) MiniMapRect()
        {
            MakeCurrent();
            Rect r = NodeEditor.Editor.MiniMapRectScreenSpace;
            return (r.Min, r.Max);
        }

        /// <summary>The centre of a node's rectangle in the minimap.</summary>
        public Vector2 MiniMapNodeCenter(int id)
        {
            MakeCurrent();
            var editor = NodeEditor.Editor;
            Rect r = NodeEditor.ScreenSpaceToMiniMapSpace(editor, editor.Nodes.Pool[ObjectPools.Find(editor.Nodes, id)].Rect);
            return r.GetCenter();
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

    /// <summary>The link half of a side's state: the hovered link, the
    /// selected links, this frame's link events and minimap hovers, and the
    /// links the side keeps.</summary>
    private static void AppendLinks(
        StringBuilder s, int hovered, int[] selected, int started, int dropped, int droppedOwn, string created, int destroyed)
    {
        s.Append(", link ").Append(hovered).Append(", links [").Append(string.Join(' ', selected)).Append(']');
        s.Append(", started ").Append(started).Append(", dropped ").Append(dropped).Append('/').Append(droppedOwn);
        s.Append(", created ").Append(created).Append(", destroyed ").Append(destroyed);
    }

    /// <summary>The minimap hovers and the links a side keeps.</summary>
    private static string Kept(Side side)
    {
        var s = new StringBuilder(", minimap [");
        s.Append(string.Join(' ', Enumerable.Range(0, 8).Where(id => (side.MiniMapHovers & (1 << id)) != 0)));
        s.Append("], cables [");
        s.Append(string.Join(' ', side.Cables.Take(side.CableCount).Select(c => $"{c.Id}:{c.Start}>{c.End}")));
        return s.Append("], IsAttributeActive ").Append(side.ActiveAttributes.ToString("X")).ToString();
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

    private static string Trim(string s) => s.Length > 400 ? s[..400] + "..." : s;

    /// <summary>One frame of a recording: the frame and its phase, then a
    /// fingerprint of each draw list, then the state the side reports (with
    /// <see cref="Kept"/>), as text.</summary>
    private static string RecordLine(int frame, int phase, List<string> draw, string state)
    {
        var s = new StringBuilder();
        s.Append(frame).Append(' ').Append(phase).Append(" |");
        foreach (string list in draw) s.Append(' ').Append(Fingerprint(list));
        return s.Append(" | ").Append(state).ToString();
    }

    /// <summary>A draw list as <see cref="DrawData"/> writes it, in short: its
    /// counts of commands, vertices and indices, and the first 64 bits of a
    /// SHA-256 over the whole text, so a change in any bit of any of them
    /// shows.</summary>
    private static string Fingerprint(string list)
    {
        int cmds = 0, vtx = 0, idx = 0;
        foreach (string line in list.Split('\n'))
        {
            if (line.StartsWith("cmd ", StringComparison.Ordinal)) cmds++;
            else if (line.StartsWith("vtx ", StringComparison.Ordinal)) vtx++;
            else if (line.StartsWith("idx", StringComparison.Ordinal)) idx = line.Split(' ').Length - 1;
        }
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(list)), 0, 8).ToLowerInvariant();
        return $"{cmds}c/{vtx}v/{idx}i:{hash}";
    }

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
        if (variant == Variant.Styled)
        {
            // The button in node 3's input attribute, held: that attribute is active.
            Vector2 jack = default;
            yield return (7, 2, p => new Input(jack = (p.PinButtonMin + p.PinButtonMax) / 2));
            yield return (7, 2, p => new Input(jack, Left: true));
            yield return (7, 2, p => new Input(jack));
        }
        // 8: over node 5's title, then a click on empty canvas clears the
        // selection.
        yield return (8, 3, p => new Input(p.NodeRect(5).Min + new Vector2(10, 6)));
        Vector2 empty = default;
        yield return (8, 2, p => new Input(empty = Empty(p)));
        yield return (8, 2, p => new Input(empty, Left: true));
        yield return (8, 3, p => new Input(empty));
        // 9: over node 3's pins, drawn in its own colours (its input's link
        // is hovered with it).
        yield return (9, 3, p => new Input(p.PinPos(InAttr(3))));
        yield return (9, 3, p => new Input(p.PinPos(OutAttr(3))));
        // 10: over link 1 (node 1 to node 3), a little off its middle.
        Vector2 mid = default;
        yield return (10, 3, p => new Input((mid = p.CurvePoint(OutAttr(1), InAttr(3), 0.5f)) + new Vector2(0, 3)));
        // Below link 1's lower end: outside the box round its control points,
        // but imnodes grows that box by the hover distance.
        yield return (10, 3, p => new Input(p.BelowLink(OutAttr(1), InAttr(3))));
        // Beside the last of link 1's straight segments, and only that one
        // (the variant's links have few, long segments, so there is room).
        if (variant == Variant.Snapping)
        {
            yield return (10, 3, p => new Input(p.BesideLastSegment(OutAttr(1), InAttr(3))));
        }
        // 11: a click on node 5's title selects it; then a click on link 1
        // selects the link alone.
        Vector2 title = default;
        yield return (11, 2, p => new Input(title = p.NodeRect(5).Min + new Vector2(10, 6)));
        yield return (11, 2, p => new Input(title, Left: true));
        yield return (11, 2, p => new Input(title));
        yield return (11, 2, p => new Input(mid + new Vector2(0, 3)));
        yield return (11, 2, p => new Input(mid + new Vector2(0, 3), Left: true));
        yield return (11, 3, p => new Input(mid + new Vector2(0, 3)));
        // 12: a box across link 1's middle, touching no node and neither end,
        // selects it alone.
        yield return (12, 2, p => new Input(mid + new Vector2(-20, 20)));
        yield return (12, 2, p => new Input(mid + new Vector2(-20, 20), Left: true));
        yield return (12, 2, p => new Input(mid, Left: true));
        yield return (12, 2, p => new Input(mid + new Vector2(20, -20), Left: true));
        yield return (12, 3, p => new Input(mid + new Vector2(20, -20)));
        // 13: links made by dragging. From node 3's output to node 2's input,
        // off it and back before the release (in the variant that input makes
        // its link on snapping: made, destroyed and made again).
        Vector2 src = default, dst = default;
        yield return (13, 2, p => new Input(src = p.PinPos(OutAttr(3))));
        yield return (13, 2, p => new Input(src, Left: true));
        yield return (13, 2, p => new Input((src + (dst = p.PinPos(InAttr(2)))) / 2, Left: true));
        // Over node 5's output on the way: an output doesn't take a link from
        // an output, so the link doesn't snap to it.
        yield return (13, 2, p => new Input(p.PinPos(OutAttr(5)), Left: true));
        yield return (13, 2, p => new Input(dst, Left: true));
        yield return (13, 2, p => new Input(dst + new Vector2(-30, 25), Left: true));
        yield return (13, 2, p => new Input(dst + new Vector2(1, 1), Left: true));
        yield return (13, 2, p => new Input(dst + new Vector2(1, 1)));
        // From node 1's input to node 5's output, off it and back: made all
        // the same, output first (in the variant that output makes its link
        // on snapping, so it is made, destroyed and made again).
        yield return (13, 2, p => new Input(src = p.PinPos(InAttr(1))));
        yield return (13, 2, p => new Input(src, Left: true));
        yield return (13, 2, p => new Input(dst = p.PinPos(OutAttr(5)), Left: true));
        yield return (13, 2, p => new Input(dst + new Vector2(30, 25), Left: true));
        yield return (13, 2, p => new Input(dst + new Vector2(1, 1), Left: true));
        yield return (13, 2, p => new Input(dst + new Vector2(1, 1)));
        // From node 2's input back to node 3's output: that link exists, so
        // it doesn't snap and is dropped.
        yield return (13, 2, p => new Input(src = p.PinPos(InAttr(2))));
        yield return (13, 2, p => new Input(src, Left: true));
        yield return (13, 2, p => new Input(dst = p.PinPos(OutAttr(3)), Left: true));
        yield return (13, 2, p => new Input(dst));
        // From node 5's output to node 2's input, which has its link: it
        // snaps and is made (in the variant, on snapping), but the app takes
        // one link per input and refuses it. Held there, then released.
        yield return (13, 2, p => new Input(src = p.PinPos(OutAttr(5))));
        yield return (13, 2, p => new Input(src, Left: true));
        yield return (13, 3, p => new Input(dst = p.PinPos(InAttr(2)), Left: true));
        yield return (13, 2, p => new Input(dst));
        // From node 5's input, which has link 3 (in the variant the drag
        // detaches it), out of the canvas, so it auto-pans, and dropped on
        // the minimap.
        yield return (13, 2, p => new Input(src = p.PinPos(InAttr(5))));
        yield return (13, 2, p => new Input(src, Left: true));
        yield return (13, 3, p => new Input(new Vector2(6, src.Y), Left: true));
        yield return (13, 2, p => new Input(dst = Center(p.MiniMapRect()), Left: true));
        yield return (13, 2, p => new Input(dst));
        // 14: Ctrl and a press on node 2's input detach the link there (from
        // node 3); dropped on empty canvas, it is gone.
        yield return (14, 2, p => new Input(src = p.PinPos(InAttr(2)), Ctrl: true));
        yield return (14, 2, p => new Input(src, Left: true, Ctrl: true));
        yield return (14, 2, p => new Input(dst = Empty(p), Left: true));
        yield return (14, 2, p => new Input(dst));
        // Ctrl and a press three quarters along link 1 detach its nearer end,
        // node 3's input; dropped back on it, the link is made again.
        yield return (14, 2, p => new Input(src = p.CurvePoint(OutAttr(1), InAttr(3), 0.75f), Ctrl: true));
        yield return (14, 2, p => new Input(src, Left: true, Ctrl: true));
        yield return (14, 2, p => new Input(dst = p.PinPos(InAttr(3)), Left: true));
        yield return (14, 2, p => new Input(dst));
        // 15: the minimap: over its edge, then over node 3 in it (the hover
        // callback names it); a press there centres the canvas on it, and a
        // drag inside goes on panning.
        yield return (15, 3, p => new Input(p.MiniMapRect().Min + new Vector2(2, 2)));
        Vector2 inMap = default;
        yield return (15, 3, p => new Input(inMap = p.MiniMapNodeCenter(3)));
        yield return (15, 2, p => new Input(inMap, Left: true));
        yield return (15, 2, p => new Input(inMap + new Vector2(8, 4), Left: true));
        yield return (15, 3, p => new Input(inMap + new Vector2(8, 4)));
        yield return (15, 3, p => new Input(Empty(p)));
        // 16: the view back near where it started; a click selects node 5,
        // then the modifier and a press on it take it out of the selection:
        // held and dragged then, it doesn't move and stays hovered.
        Vector2 five = default;
        Vector2 back = variant == Variant.Styled ? StyledPan + new Vector2(5, 7) : new Vector2(5, 7);
        yield return (16, 2, p => new Input(Empty(p), Pan: back));
        yield return (16, 2, p => new Input(five = p.NodeRect(5).Min + new Vector2(10, 6)));
        yield return (16, 2, p => new Input(five, Left: true));
        yield return (16, 2, p => new Input(five));
        yield return (16, 2, p => new Input(five, Ctrl: true));
        yield return (16, 2, p => new Input(five, Left: true, Ctrl: true));
        yield return (16, 2, p => new Input(five + new Vector2(12, 8), Left: true, Ctrl: true));
        yield return (16, 2, p => new Input(five + new Vector2(12, 8)));
        // 17: from node 3's output to its own input: a link doesn't join a
        // node to itself, so it doesn't snap and is dropped. Then from node
        // 3's input, which has its link, to node 5's output and off it again
        // before the release (in the variant that output makes its link on
        // snapping, the app refuses it, and leaving the pin detaches nothing).
        yield return (17, 2, p => new Input(src = p.PinPos(OutAttr(3))));
        yield return (17, 2, p => new Input(src, Left: true));
        yield return (17, 2, p => new Input(dst = p.PinPos(InAttr(3)), Left: true));
        yield return (17, 2, p => new Input(dst));
        yield return (17, 2, p => new Input(src = p.PinPos(InAttr(3))));
        yield return (17, 2, p => new Input(src, Left: true));
        yield return (17, 3, p => new Input(dst = p.PinPos(OutAttr(5)), Left: true));
        yield return (17, 2, p => new Input(dst + new Vector2(30, 20), Left: true));
        yield return (17, 2, p => new Input(dst + new Vector2(30, 20)));
        // 18: a narrow box straight across the last straight segment of the
        // link into node 3's input, holding neither of its ends, takes it.
        Vector2 boxTo = default;
        yield return (18, 2, p =>
        {
            (src, boxTo) = p.AcrossLastSegment(OutAttr(1), InAttr(3));
            return new Input(src);
        });
        yield return (18, 2, p => new Input(src, Left: true));
        yield return (18, 2, p => new Input(boxTo, Left: true));
        yield return (18, 3, p => new Input(boxTo));
        // 19: beside the bulge of the link from node 5's output back to node
        // 1's input, outside the box round its two ends: it is hovered.
        yield return (19, 3, p => new Input(p.BesideBulge(OutAttr(5), InAttr(1))));
        // 20: a link dragged from node 3's output over node 3 in the minimap:
        // while it is dragged the minimap's nodes aren't hovered. Dropped there.
        yield return (20, 2, p => new Input(src = p.PinPos(OutAttr(3))));
        yield return (20, 2, p => new Input(src, Left: true));
        yield return (20, 3, p => new Input(inMap = p.MiniMapNodeCenter(3), Left: true));
        yield return (20, 2, p => new Input(inMap));
        // 21: clicks bring node 2, then node 5, then node 1 to the front;
        // then a box round nodes 1 and 2 selects them and lifts them to the
        // top in imnodes' order.
        Vector2 at = default;
        yield return (21, 2, p => new Input(at = Clear(p.NodeRect(2), [p.NodeRect(1)], AllPins(p, 1, 2))));
        yield return (21, 2, p => new Input(at, Left: true));
        yield return (21, 2, p => new Input(at));
        yield return (21, 2, p => new Input(at = p.NodeRect(5).Min + new Vector2(10, 6)));
        yield return (21, 2, p => new Input(at, Left: true));
        yield return (21, 2, p => new Input(at));
        yield return (21, 2, p => new Input(at = Clear(p.NodeRect(1), [p.NodeRect(2)], AllPins(p, 1, 2))));
        yield return (21, 2, p => new Input(at, Left: true));
        yield return (21, 2, p => new Input(at));
        yield return (21, 2, p => new Input(at = p.Around(1, 2).Min));
        yield return (21, 2, p => new Input(at, Left: true));
        yield return (21, 2, p => new Input(boxTo = p.Around(1, 2).Max, Left: true));
        yield return (21, 3, p => new Input(boxTo));
        // 22: nodes 1 to 3 go and the minimap with them. A click selects node
        // 5, then a press where the minimap was starts a box, which clears it.
        yield return (22, 2, p => new Input(five = p.NodeRect(5).Min + new Vector2(10, 6)));
        yield return (22, 2, p => new Input(five, Left: true));
        yield return (22, 2, p => new Input(five));
        yield return (22, 2, p => new Input(at = Clear(p.MiniMapRect(), [p.NodeRect(5)], AllPins(p, 5))));
        yield return (22, 2, p => new Input(at, Left: true));
        yield return (22, 3, p => new Input(at));
    }

    private static Vector2 Center((Vector2 Min, Vector2 Max) r) => (r.Min + r.Max) / 2;

    [Theory]
    [InlineData(Variant.Defaults)]
    [InlineData(Variant.Snapping)]
    [InlineData(Variant.Styled)]
    public void ThePortDrawsAndBehavesAsImnodes(Variant variant)
    {
        bool rerecord = Environment.GetEnvironmentVariable(RerecordVariable) == "1";
        string file = RecordingName(variant);
        string[] recorded = rerecord ? [] : ReadRecording(file);
        using var port = new PortSide(variant);
        int frame = 0;
        var seen = new List<string>();
        var lines = new List<string>();
        foreach (var (phase, frames, input) in Script(variant))
        {
            var step = input(port);
            for (int i = 0; i < frames; i++, frame++)
            {
                port.Frame(step, phase);
                string state = port.State() + Kept(port);
                string line = RecordLine(frame, phase, DrawData(), state);
                if (!rerecord)
                {
                    Assert.True(frame < recorded.Length, $"frame {frame} (phase {phase}): the recording {file} ends at {recorded.Length} frames");
                    string? diff = RecordDifference(recorded[frame], line);
                    Assert.True(diff is null, $"frame {frame} (phase {phase}, mouse {step}) against {file}: {diff}");
                }
                lines.Add(line);
                seen.Add($"{phase}|{state}");
            }
        }
        Assert.True(frame > 80, $"the script ran {frame} frames");
        Assert.True(rerecord || frame == recorded.Length, $"the script ran {frame} frames; the recording {file} has {recorded.Length}");

        // The script did what it says, so the comparison covered it.
        string all = string.Join('\n', seen);
        bool Saw(int phase, params string[] texts) => seen.Any(s =>
            s.StartsWith($"{phase}|", StringComparison.Ordinal) && texts.All(t => s.Contains(t, StringComparison.Ordinal)));
        Assert.True(Saw(1, "node 1, pin -1"), "node 1 hovered\n" + all);
        Assert.True(Saw(1, "node -1, pin 21"), "node 2's input pin hovered\n" + all);
        Assert.True(Saw(1, "node 2, pin -1"), "node 1's covered pin left to node 2\n" + all);
        Assert.True(Saw(2, "selected [1]"), "node 1 selected by its press\n" + all);
        Assert.True(Saw(4, "selected [3]"), "node 3 box-selected\n" + all);
        Assert.True(Saw(5, "selected [3 2]"), "node 2 added with Ctrl\n" + all);
        Assert.True(Saw(7, "active 12"), "node 1's button held\n" + all);
        Assert.True(variant != Variant.Styled || Saw(7, "active 31"), "the button in node 3's input held\n" + all);
        Assert.True(Saw(8, "selected []"), "the selection cleared\n" + all);
        Assert.True(Saw(9, "pin 31") && Saw(9, "pin 33"), "node 3's pins hovered\n" + all);
        // Links: hover, click and box selection, made, dropped, detached.
        bool snapping = variant == Variant.Snapping;
        Assert.True(Saw(4, "links [1 2]"), "links 1 and 2 box-selected with node 3, by their ends\n" + all);
        Assert.True(Saw(5, "selected [3 2]", ", links []"), "the press on node 2 cleared the links\n" + all);
        Assert.True(Saw(9, "pin 31, active -1, ", ", link 1, "), "link 1 hovered with its pin\n" + all);
        Assert.True(Saw(10, "node -1, pin -1, ", ", link 1, "), "link 1 hovered by its middle\n" + all);
        Assert.True(seen.Where(s => s.StartsWith("10|", StringComparison.Ordinal)).All(s => s.Contains("node -1, pin -1, ", StringComparison.Ordinal) && s.Contains(", link 1, ", StringComparison.Ordinal)),
            "link 1 hovered below its end and beside its last segment\n" + all);
        Assert.True(Saw(11, "selected [5]"), "node 5 selected by a click on its title\n" + all);
        Assert.True(Saw(11, "selected []", ", link 1, links [1]"), "link 1 selected by a click, and node 5 no longer\n" + all);
        Assert.True(Saw(12, ", links []") && Saw(12, "selected []", ", link -1, links [1]"), "link 1 box-selected alone\n" + all);
        Assert.True(Saw(13, "started 33"), "a link started at node 3's output\n" + all);
        Assert.True(Saw(13, "created 3.33>2.21" + (snapping ? " snap" : ",")), "node 3 to node 2 made\n" + all);
        Assert.True(Saw(13, "created 5.53>1.11" + (snapping ? " snap" : ",")), "node 5 to node 1 made from the input\n" + all);
        Assert.True(!snapping || Saw(13, "destroyed 6,"), "node 5 to node 1, made on snapping, destroyed off the pin\n" + all);
        Assert.True(Saw(13, "dropped 21/21"), "the duplicate dropped\n" + all);
        Assert.True(Saw(13, "created 5.53>2.21" + (snapping ? " snap" : ",")), "node 5 to node 2 made, for the app to refuse\n" + all);
        Assert.True(snapping ? Saw(13, "destroyed 4,") && Saw(13, "destroyed 3,") && Saw(13, "dropped 23/-1")
                             : Saw(13, "dropped 51/51"), "the drag from node 5's input dropped on the minimap\n" + all);
        Assert.True(Saw(14, $"destroyed {(snapping ? 5 : 4)},") && Saw(14, "dropped 33/-1"), "detached with Ctrl at a pin\n" + all);
        Assert.True(Saw(14, "destroyed 1,") && Saw(14, "created 1.13>3.31,"), "detached with Ctrl along link 1, and made again\n" + all);
        Assert.True(seen.Any(s => s.StartsWith("15|", StringComparison.Ordinal) &&
                                  s.Split(", minimap [")[1].Split(']')[0].Split(' ').Contains("3")), "node 3 hovered in the minimap\n" + all);
        // Positions and panning moved as the drags and pans say (bits aside).
        string Pan(int phase) => seen.Last(s => s.StartsWith($"{phase}|", StringComparison.Ordinal)).Split(", pan ")[1].Split(", selected")[0];
        Assert.NotEqual(Pan(2), Pan(3));
        Assert.NotEqual(Pan(5), Pan(6)); // auto-pan, while node 4 was dragged out
        Assert.NotEqual(Pan(12), Pan(13)); // auto-pan, while a link was dragged out
        Assert.NotEqual(Pan(14), Pan(15)); // the minimap's press
        // The later phases did what they say.
        Assert.True(Saw(16, "selected [5]") && Saw(16, "node 5, ", "selected []"), "node 5 taken out of the selection, still hovered\n" + all);
        Assert.True(Saw(17, "dropped 33/33") && Saw(17, "dropped 31/31"), "the links to node 3 itself and off node 5 dropped\n" + all);
        Assert.True(!snapping || Saw(17, "created 5.53>3.31 snap"), "made on snapping, for the app to refuse\n" + all);
        Assert.True(seen.Any(s => s.StartsWith("18|", StringComparison.Ordinal) && !s.Contains(", links [], ", StringComparison.Ordinal)),
            "the link taken by the box across its last segment\n" + all);
        Assert.True(seen.Where(s => s.StartsWith("19|", StringComparison.Ordinal)).All(s =>
            s.Contains("node -1, pin -1, ", StringComparison.Ordinal) && !s.Contains(", link -1, ", StringComparison.Ordinal)),
            "the link hovered beside its bulge\n" + all);
        Assert.True(Saw(20, "dropped 33/33"), "the link dropped on the minimap\n" + all);
        Assert.True(Saw(21, "selected [1 2]"), "nodes 1 and 2 box-selected\n" + all);
        Assert.True(Saw(22, "selected [5]") && Saw(22, "selected []"), "the press where the minimap was cleared the selection\n" + all);

        if (rerecord)
        {
            string path = RecordingInSource(file);
            File.WriteAllText(path, string.Join('\n', RecordingHeader(variant, rerecorded: true).Concat(lines)) + "\n");
            Assert.Fail($"rerecorded {path} from the port ({frame} frames). Review the diff, commit it, and run again without {RerecordVariable}.");
        }
    }

    /// <summary>
    /// Every CPU's set records the same session: the same frames, and the
    /// same state but for float bits (each position or pan written as
    /// <c>value=bits</c>). Only the draw lists' fingerprints and the floats'
    /// last bits may differ from one maker to another. So a set rerecorded
    /// without the others fails here, on any machine, until the others are
    /// rerecorded on their CPUs too.
    /// </summary>
    [Theory]
    [InlineData(Variant.Defaults)]
    [InlineData(Variant.Snapping)]
    [InlineData(Variant.Styled)]
    public void EveryCpusSetRecordsTheSameSession(Variant variant)
    {
        string file = variant.ToString().ToLowerInvariant() + ".txt";
        var sets = Directory.GetDirectories(TestData.Reference("nodeoracle"))
            .Select(dir => (Cpu: Path.GetFileName(dir), Path: Path.Combine(dir, file)))
            .Where(set => File.Exists(set.Path))
            .OrderBy(set => set.Cpu, StringComparer.Ordinal)
            .ToArray();
        Assert.True(sets.Length >= 2, $"{sets.Length} sets of recordings for {file}: intel and amd at least");
        string[] first = WithoutFloatBits(sets[0].Path);
        foreach (var set in sets.Skip(1))
        {
            string[] other = WithoutFloatBits(set.Path);
            Assert.True(first.Length == other.Length, $"{sets[0].Cpu}/{file} has {first.Length} frames, {set.Cpu}/{file} {other.Length}");
            for (int i = 0; i < first.Length; i++)
            {
                Assert.True(first[i] == other[i],
                    $"frame {i}: {sets[0].Cpu}/{file} and {set.Cpu}/{file} differ in more than float bits:\n  {first[i]}\n  {other[i]}");
            }
        }
    }

    /// <summary>A recording's frames as their number, phase and state, each
    /// float's <c>value=bits</c> written as <c>f</c>.</summary>
    private static string[] WithoutFloatBits(string path) =>
        File.ReadAllLines(path)
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split(" | "))
            .Select(p => p[0] + " | " + Regex.Replace(p[2], @"-?[0-9][0-9.E+-]*=[0-9A-F]{8}", "f"))
            .ToArray();

    /// <summary>The recording's path in <c>Reference/nodeoracle/</c>: the
    /// folder of this CPU's set (<see cref="CpuVendor"/>), then the
    /// variant's file.</summary>
    private static string RecordingName(Variant variant) => $"{CpuVendor()}/{variant.ToString().ToLowerInvariant()}.txt";

    /// <summary>The recording's frames, its comment lines left out.</summary>
    private static string[] ReadRecording(string file)
    {
        string path = TestData.Reference(Path.Combine("nodeoracle", file));
        string? set = Path.GetDirectoryName(path);
        Assert.True(Directory.Exists(set),
            $"no recordings for this CPU ({CpuDescription()}) at {set}. Native ImGui's floating point differs " +
            $"between makers of CPU, so each has its own set. To make one, check out a commit that passes on a CPU " +
            $"with a set, set {RerecordVariable}=1, and run this test on this CPU.");
        Assert.True(File.Exists(path), $"no recording at {path}: set {RerecordVariable}=1 to make one from the port");
        return File.ReadAllLines(path).Where(l => l.Length > 0 && !l.StartsWith('#')).ToArray();
    }

    /// <summary>Where the recording lives in the source tree, found from this
    /// file's own path, for <see cref="RerecordVariable"/>. Makes the folder
    /// of a CPU's set the first time.</summary>
    private static string RecordingInSource(string file, [CallerFilePath] string here = "")
    {
        string dir = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "Reference", "nodeoracle"));
        Assert.True(Directory.Exists(dir), $"the source tree's recordings aren't at {dir}");
        string path = Path.Combine(dir, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    /// <summary>
    /// Who made this CPU, which names its set of recordings: <c>intel</c>,
    /// <c>amd</c>, or for another maker its CPUID vendor string in lower
    /// case, letters and digits only; off x86, the architecture
    /// (<c>arm64</c>, say). Native ImGui's fast reciprocal square root
    /// (SSE's <c>rsqrtss</c>) gives different low bits on Intel and AMD, and
    /// the recordings are bit for bit.
    /// </summary>
    internal static string CpuVendor()
    {
        if (!X86Base.IsSupported)
            return RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        (_, int ebx, int ecx, int edx) = X86Base.CpuId(0, 0);
        Span<byte> name = stackalloc byte[12];
        BinaryPrimitives.WriteInt32LittleEndian(name, ebx);
        BinaryPrimitives.WriteInt32LittleEndian(name[4..], edx);
        BinaryPrimitives.WriteInt32LittleEndian(name[8..], ecx);
        string vendor = Encoding.ASCII.GetString(name);
        return vendor switch
        {
            "GenuineIntel" => "intel",
            "AuthenticAMD" => "amd",
            _ => new string(vendor.Where(char.IsAsciiLetterOrDigit).ToArray()).ToLowerInvariant(),
        };
    }

    /// <summary>The CPU in words, for messages and a recording's header:
    /// its set's name, and on Windows the processor's identifier.</summary>
    private static string CpuDescription()
    {
        string? id = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER");
        return string.IsNullOrWhiteSpace(id) ? CpuVendor() : $"{CpuVendor()}: {id.Trim()}";
    }

    /// <summary>The comment lines at the top of a recording.</summary>
    private static string[] RecordingHeader(Variant variant, bool rerecorded) =>
    [
        $"# NodeEditorOracleTests, variant {variant}: the node editor, frame by frame.",
        rerecorded
            ? $"# Recorded from the port ({RerecordVariable}=1) on {DateTime.Now:yyyy-MM-dd}, on {CpuDescription()}. Native imnodes' own recording (Intel) is in git history."
            : "# Recorded from native imnodes b2ec254 (Hexa.NET.ImNodes 2.2.9, cimnodes.dll) on 2026-12-09, when the port matched every line.",
        "# A line: frame phase | each draw list as commands/vertices/indices:first 64 bits of a SHA-256 | the state the library reports.",
    ];

    /// <summary>Where a frame differs from its recording: which draw list, or
    /// which field of the state, with both values; or null.</summary>
    private static string? RecordDifference(string recorded, string now)
    {
        if (recorded == now) return null;
        string[] a = recorded.Split(" | "), b = now.Split(" | ");
        if (a.Length != 3 || b.Length != 3) return $"a line isn't three parts:\n  recorded: {Trim(recorded)}\n  now:      {Trim(now)}";
        if (a[0] != b[0]) return $"frame and phase: recorded '{a[0]}', now '{b[0]}'";
        if (a[1] != b[1])
        {
            string[] x = a[1].Split(' '), y = b[1].Split(' ');
            if (x.Length != y.Length) return $"{x.Length} draw lists recorded, {y.Length} now:\n  recorded: {a[1]}\n  now:      {b[1]}";
            for (int l = 0; l < x.Length; l++)
            {
                if (x[l] != y[l]) return $"draw list {l} (commands/vertices/indices:hash): recorded {x[l]}, now {y[l]}";
            }
        }
        List<string> f = Fields(a[2]), g = Fields(b[2]);
        for (int i = 0; i < Math.Max(f.Count, g.Count); i++)
        {
            string x = i < f.Count ? f[i] : "(none)", y = i < g.Count ? g[i] : "(none)";
            if (x != y) return $"state field {i}: recorded '{x}', now '{y}'\n  recorded: {Trim(a[2])}\n  now:      {Trim(b[2])}";
        }
        return $"lines differ:\n  recorded: {Trim(recorded)}\n  now:      {Trim(now)}";
    }

    /// <summary>A state line's fields: split at ", " outside brackets, so a
    /// position's two coordinates stay together.</summary>
    private static List<string> Fields(string state)
    {
        var fields = new List<string>();
        int depth = 0, start = 0;
        for (int i = 0; i < state.Length; i++)
        {
            char c = state[i];
            if (c is '(' or '[') depth++;
            else if (c is ')' or ']') depth--;
            else if (depth == 0 && c == ',' && i + 1 < state.Length && state[i + 1] == ' ')
            {
                fields.Add(state[start..i]);
                start = i + 2;
                i++;
            }
        }
        fields.Add(state[start..]);
        return fields;
    }

    /// <summary>
    /// Once warm, a frame of the port allocates nothing on the managed heap
    /// (the plan's rule for the port, as ImGui's own frames): the script runs
    /// five times, and in the last two, with every pool, list and map
    /// already grown, the frames themselves add no bytes. Each pass starts
    /// from the scene's first links again; nodes come and go, and links are
    /// made and destroyed, so freed slots are reused too. Three passes warm
    /// it: at a pass's first frame the links the pass before made still hold
    /// their slots, and the order the pool hands freed slots back in depends
    /// on what came before, so the link pool reaches its largest at the start
    /// of the second pass or of the third, depending on the variant (one
    /// slot, 160 B), and grows no more after. The mouse is worked out outside
    /// the measured frame (that uses LINQ).
    /// </summary>
    [Theory]
    [InlineData(Variant.Defaults)]
    [InlineData(Variant.Snapping)]
    [InlineData(Variant.Styled)]
    public void WarmFramesOfThePortAllocateNothing(Variant variant)
    {
        const int WarmPasses = 3, MeasuredPasses = 2;
        using var port = new PortSide(variant);
        long warm = 0;
        int frames = 0;
        var where = new List<string>();
        for (int pass = 0; pass < WarmPasses + MeasuredPasses; pass++)
        {
            port.ResetCables();
            foreach (var (phase, count, input) in Script(variant))
            {
                var step = input(port);
                for (int i = 0; i < count; i++)
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    port.Frame(step, phase);
                    long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                    if (pass >= WarmPasses)
                    {
                        warm += bytes;
                        if (bytes != 0) where.Add($"pass {pass}, frame {frames} (phase {phase}, mouse {step}): {bytes} B");
                        frames++;
                    }
                }
            }
        }
        Assert.True(frames > 160, $"the measured passes ran {frames} frames");
        Assert.True(warm == 0, $"{warm} B in warm frames:\n" + string.Join('\n', where));
    }
}
