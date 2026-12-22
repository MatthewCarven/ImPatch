// Ported from imnodes (commit b2ec254): ImNodesStyle, ImNodesIO, the
// StyleColors* presets and the style variable table, imnodes.h and
// imnodes.cpp. imnodes is MIT-licensed, Copyright (c) 2019 Johann Muszynski:
// see LICENSE-imnodes.md beside this file.

using System.Numerics;
using Hexa.NET.ImGui;

namespace ImPatch;

/// <summary>
/// The look of the editor (imnodes' <c>ImNodesStyle</c>), with imnodes'
/// defaults. A new instance has every colour zero; a context's style starts
/// with <see cref="NodeEditor.StyleColorsDark"/>'s colours, as in imnodes.
/// Change values mid-frame with <see cref="NodeEditor.PushStyleVar(ImPatchStyleVar, float)"/>
/// and <see cref="NodeEditor.PushColorStyle"/>.
/// </summary>
public sealed class ImPatchStyle
{
    /// <summary>The distance between the grid's lines, and the step
    /// <see cref="ImPatchStyleFlags.GridSnapping"/> snaps to, in pixels.</summary>
    public float GridSpacing = 24f;

    /// <summary>The radius of a node's rounded corners.</summary>
    public float NodeCornerRounding = 4f;
    /// <summary>The room between a node's edge and its content, each side.</summary>
    public Vector2 NodePadding = new(8f, 8f);
    /// <summary>The thickness of the line round a node
    /// (<see cref="ImPatchStyleFlags.NodeOutline"/>).</summary>
    public float NodeBorderThickness = 1f;

    /// <summary>A link's thickness. Each link takes the value current at its
    /// <see cref="NodeEditor.Link(int, int, int)"/> call (imnodes read one value for every
    /// link when the editor ended); the link being made, and the minimap's
    /// scale of each link, follow suit.</summary>
    public float LinkThickness = 3f;
    /// <summary>How finely a link's curve is cut into straight lines: segments
    /// per pixel of the straight distance between its ends, at least one.
    /// Hover tests use the same lines.</summary>
    public float LinkLineSegmentsPerLength = 0.1f;
    /// <summary>How near the mouse must be to a link's curve to hover it.</summary>
    public float LinkHoverDistance = 10f;

    /// <summary>How far a link's outline (<see cref="ImPatchCol.LinkOutline"/>)
    /// shows on each side of it: the outline is the link's curve drawn
    /// <c>2 × LinkOutlineThickness</c> wider, under the link. Taken per link
    /// at <see cref="NodeEditor.Link(int, int, int)"/>; the link being made takes the value
    /// current when the editor ends. Zero, the default, draws none, as
    /// imnodes. Not in imnodes.</summary>
    public float LinkOutlineThickness;

    /// <summary>The radius a link's bend points are drawn at, in screen
    /// pixels whatever the zoom, as pins are; the one under the mouse or
    /// being dragged is drawn half as large again. They show only with
    /// <see cref="ImPatchIO.EditableLinkPoints"/> on, while their link is
    /// hovered or selected (plan step W4). Not in imnodes.</summary>
    public float LinkPointRadius = 4f;

    /// <summary>How near the mouse must be to a link's bend point to hover it
    /// (screen pixels). A hovered point takes the press before its link
    /// does (plan step W4). Not in imnodes.</summary>
    public float LinkPointHoverRadius = 8f;

    /// <summary>The size of the plug drawn at a loose link's free end
    /// (<see cref="NodeEditor.LooseLink(int, int, System.Numerics.Vector2)"/>), in screen pixels whatever the
    /// zoom: its barrel is this tall and half as long again, centred on the
    /// end, and a tip half as long and two fifths as tall points on the way
    /// the link runs (plan step W5). Not in imnodes.</summary>
    public float LooseEndPlugSize = 8f;

    /// <summary>How near the mouse must be to a loose link's free end to
    /// hover its plug, in screen pixels (<see cref="ImPatchIO.LooseLinkEnds"/>,
    /// plan step W5). Not in imnodes.</summary>
    public float LooseEndHoverRadius = 12f;

    /// <summary>The radius of the dot drawn where a branch hangs from its
    /// trunk (<see cref="NodeEditor.Link(int, int, int, System.ReadOnlySpan{System.Numerics.Vector2}, LinkJunction)"/>),
    /// in screen pixels whatever the zoom; half as large again while the
    /// trunk's bend point under it is hovered or dragged (plan step W6). Not
    /// in imnodes.</summary>
    public float JunctionDotRadius = 5f;

    /// <summary>
    /// How much longer than its straight path a link hangs, as a fraction
    /// (0.05 is 5 %), so it sags as a cable would (plan step W8). Each piece
    /// of the curve between its knots (pins, bend points, a free end, a
    /// branch's dot) droops below the curve imnodes draws, most at its
    /// middle, by its horizontal span times √(105 · slack / 256), which
    /// makes a level piece about <c>slack</c> longer than a straight line;
    /// so a wider piece droops further, one running straight up or down
    /// not at all, and the drawing keeps its shape at any zoom. The droop
    /// is 16 t²(1 − t)² of that along the piece, so the curve leaves and
    /// reaches every knot as before (level at a pin) and the pieces still
    /// meet smoothly. Hover, the box selector, the minimap,
    /// a point added by a double-click, a branch's new point and a label all
    /// follow the curve as it hangs. Taken per link at
    /// <see cref="NodeEditor.Link(int, int, int)"/>; the link being made takes the value
    /// current when the editor ends. Zero, the default (or less), draws and
    /// hit-tests imnodes' curve exactly. Not in imnodes.
    /// </summary>
    public float LinkSlack;

    /// <summary>How long a swinging link (<see cref="ImPatchIO.SwingingLinks"/>,
    /// plan step W9) takes to swing to and fro, in seconds: each point of its
    /// rope is pulled back towards its place on the curve by a spring with
    /// this period. Read when the editor ends; below 0.05, 0.05. Not in
    /// imnodes.</summary>
    public float LinkSwingPeriod = 0.8f;

    /// <summary>How fast a swinging link (plan step W9) dies down: the time,
    /// in seconds, in which its points' speed falls to about a third (1/e)
    /// with nothing pulling them; 0 stops a swing at once. Read when the
    /// editor ends. Not in imnodes.</summary>
    public float LinkSwingFade = 0.3f;

    /// <summary>The size of the text of link and pin labels
    /// (<see cref="NodeEditor.SetNextLinkLabel"/>, <see cref="NodeEditor.SetNextPinLabel"/>),
    /// in screen pixels, so a label stays legible at any zoom an app gives
    /// its nodes; 0, the default, takes ImGui's current font size when the
    /// editor ends. Read when the editor ends, for every label (plan step
    /// W7). Not in imnodes.</summary>
    public float LabelFontSize;

    /// <summary>The room round a label's text inside its tag, each side
    /// (screen pixels; plan step W7). Not in imnodes.</summary>
    public Vector2 LabelPadding = new(3f, 1f);

    /// <summary>How far a pin's label tag starts from the pin's centre, on
    /// the side away from its node (screen pixels; plan step W7). Not in
    /// imnodes.</summary>
    public float PinLabelOffset = 8f;

    /// <summary>How far a pin's label tag's outline
    /// (<see cref="ImPatchCol.PinLabelOutline"/>) shows each side of it, none
    /// at 0 (screen pixels; read when the editor ends; plan step W7). Not in
    /// imnodes.</summary>
    public float PinLabelOutlineThickness = 1f;

    /// <summary>The radius of <see cref="PinShape.Circle"/> and <see cref="PinShape.CircleFilled"/>.</summary>
    public float PinCircleRadius = 4f;

    /// <summary>The side of <see cref="PinShape.Quad"/> and <see cref="PinShape.QuadFilled"/>.</summary>
    public float PinQuadSideLength = 7f;

    /// <summary>The side of the equilateral <see cref="PinShape.Triangle"/> and <see cref="PinShape.TriangleFilled"/>.</summary>
    public float PinTriangleSideLength = 9.5f;

    /// <summary>The line thickness of the pin shapes that aren't filled.</summary>
    public float PinLineThickness = 1f;

    /// <summary>How near the mouse has to be to a pin's centre to hover it.</summary>
    public float PinHoverRadius = 10f;

    /// <summary>How far pins sit outside the node's edge.</summary>
    public float PinOffset;

    /// <summary>The padding between the minimap's edge and its content.</summary>
    public Vector2 MiniMapPadding = new(8f, 8f);

    /// <summary>The minimap's distance from the canvas edge.</summary>
    public Vector2 MiniMapOffset = new(4f, 4f);

    /// <summary>The grid and outline switches. The node outline and grid lines
    /// are on by default.</summary>
    public ImPatchStyleFlags Flags = ImPatchStyleFlags.NodeOutline | ImPatchStyleFlags.GridLines;

    /// <summary>The colours, indexed by <see cref="ImPatchCol"/>, packed as
    /// ImGui packs them (<c>IM_COL32</c>: red in the low byte).</summary>
    public readonly uint[] Colors = new uint[(int)ImPatchCol.Count];

    /// <summary>A float style value by name, for the style stack (imnodes'
    /// <c>GStyleVarInfo</c> table, which works by field offsets).</summary>
    internal ref float FloatVar(ImPatchStyleVar item, out bool found)
    {
        found = true;
        switch (item)
        {
            case ImPatchStyleVar.GridSpacing: return ref GridSpacing;
            case ImPatchStyleVar.NodeCornerRounding: return ref NodeCornerRounding;
            case ImPatchStyleVar.NodeBorderThickness: return ref NodeBorderThickness;
            case ImPatchStyleVar.LinkThickness: return ref LinkThickness;
            case ImPatchStyleVar.LinkLineSegmentsPerLength: return ref LinkLineSegmentsPerLength;
            case ImPatchStyleVar.LinkHoverDistance: return ref LinkHoverDistance;
            case ImPatchStyleVar.PinCircleRadius: return ref PinCircleRadius;
            case ImPatchStyleVar.PinQuadSideLength: return ref PinQuadSideLength;
            case ImPatchStyleVar.PinTriangleSideLength: return ref PinTriangleSideLength;
            case ImPatchStyleVar.PinLineThickness: return ref PinLineThickness;
            case ImPatchStyleVar.PinHoverRadius: return ref PinHoverRadius;
            case ImPatchStyleVar.PinOffset: return ref PinOffset;
            case ImPatchStyleVar.LinkOutlineThickness: return ref LinkOutlineThickness;
            case ImPatchStyleVar.LinkPointRadius: return ref LinkPointRadius;
            case ImPatchStyleVar.LinkPointHoverRadius: return ref LinkPointHoverRadius;
            case ImPatchStyleVar.LooseEndPlugSize: return ref LooseEndPlugSize;
            case ImPatchStyleVar.LooseEndHoverRadius: return ref LooseEndHoverRadius;
            case ImPatchStyleVar.JunctionDotRadius: return ref JunctionDotRadius;
            case ImPatchStyleVar.LinkSlack: return ref LinkSlack;
            default:
                found = false;
                return ref GridSpacing;
        }
    }

    /// <summary>A vector style value by name, for the style stack.</summary>
    internal ref Vector2 VectorVar(ImPatchStyleVar item, out bool found)
    {
        found = true;
        switch (item)
        {
            case ImPatchStyleVar.NodePadding: return ref NodePadding;
            case ImPatchStyleVar.MiniMapPadding: return ref MiniMapPadding;
            case ImPatchStyleVar.MiniMapOffset: return ref MiniMapOffset;
            default:
                found = false;
                return ref NodePadding;
        }
    }

    /// <summary>ImGui's <c>IM_COL32</c>.</summary>
    internal static uint Col32(byte r, byte g, byte b, byte a) =>
        ((uint)a << 24) | ((uint)b << 16) | ((uint)g << 8) | r;

    /// <summary>imnodes' <c>StyleColorsDark</c>, the default.</summary>
    internal void SetColorsDark()
    {
        uint[] c = Colors;
        c[(int)ImPatchCol.NodeBackground] = Col32(50, 50, 50, 255);
        c[(int)ImPatchCol.NodeBackgroundHovered] = Col32(75, 75, 75, 255);
        c[(int)ImPatchCol.NodeBackgroundSelected] = Col32(75, 75, 75, 255);
        c[(int)ImPatchCol.NodeOutline] = Col32(100, 100, 100, 255);
        // title bar colors match ImGui's titlebg colors
        c[(int)ImPatchCol.TitleBar] = Col32(41, 74, 122, 255);
        c[(int)ImPatchCol.TitleBarHovered] = Col32(66, 150, 250, 255);
        c[(int)ImPatchCol.TitleBarSelected] = Col32(66, 150, 250, 255);
        // link colors match ImGui's slider grab colors
        c[(int)ImPatchCol.Link] = Col32(61, 133, 224, 200);
        c[(int)ImPatchCol.LinkHovered] = Col32(66, 150, 250, 255);
        c[(int)ImPatchCol.LinkSelected] = Col32(66, 150, 250, 255);
        // pin colors match ImGui's button colors
        c[(int)ImPatchCol.Pin] = Col32(53, 150, 250, 180);
        c[(int)ImPatchCol.PinHovered] = Col32(53, 150, 250, 255);

        c[(int)ImPatchCol.BoxSelector] = Col32(61, 133, 224, 30);
        c[(int)ImPatchCol.BoxSelectorOutline] = Col32(61, 133, 224, 150);

        c[(int)ImPatchCol.GridBackground] = Col32(40, 40, 50, 200);
        c[(int)ImPatchCol.GridLine] = Col32(200, 200, 200, 40);
        c[(int)ImPatchCol.GridLinePrimary] = Col32(240, 240, 240, 60);

        // minimap colors
        c[(int)ImPatchCol.MiniMapBackground] = Col32(25, 25, 25, 150);
        c[(int)ImPatchCol.MiniMapBackgroundHovered] = Col32(25, 25, 25, 200);
        c[(int)ImPatchCol.MiniMapOutline] = Col32(150, 150, 150, 100);
        c[(int)ImPatchCol.MiniMapOutlineHovered] = Col32(150, 150, 150, 200);
        c[(int)ImPatchCol.MiniMapNodeBackground] = Col32(200, 200, 200, 100);
        c[(int)ImPatchCol.MiniMapNodeBackgroundHovered] = Col32(200, 200, 200, 255);
        c[(int)ImPatchCol.MiniMapNodeBackgroundSelected] = c[(int)ImPatchCol.MiniMapNodeBackgroundHovered];
        c[(int)ImPatchCol.MiniMapNodeOutline] = Col32(200, 200, 200, 100);
        c[(int)ImPatchCol.MiniMapLink] = c[(int)ImPatchCol.Link];
        c[(int)ImPatchCol.MiniMapLinkSelected] = c[(int)ImPatchCol.LinkSelected];
        c[(int)ImPatchCol.MiniMapCanvas] = Col32(200, 200, 200, 25);
        c[(int)ImPatchCol.MiniMapCanvasOutline] = Col32(200, 200, 200, 200);

        // Not in imnodes. One outline for links of any colour has to show
        // against the canvas, so it is light on this dark one: a link as dark
        // as the canvas keeps a visible edge. The same in every state.
        c[(int)ImPatchCol.LinkOutline] = Col32(200, 200, 200, 200);
        c[(int)ImPatchCol.LinkOutlineHovered] = c[(int)ImPatchCol.LinkOutline];
        c[(int)ImPatchCol.LinkOutlineSelected] = c[(int)ImPatchCol.LinkOutline];

        // Not in imnodes: labels (plan step W7), white on the tags this
        // preset's blue links and pins make.
        c[(int)ImPatchCol.LinkLabelText] = Col32(255, 255, 255, 255);
        c[(int)ImPatchCol.PinLabelText] = Col32(255, 255, 255, 255);
        c[(int)ImPatchCol.PinLabelOutline] = Col32(20, 20, 20, 255);
    }

    /// <summary>imnodes' <c>StyleColorsClassic</c>. As in imnodes, it leaves
    /// <see cref="ImPatchCol.MiniMapNodeBackgroundHovered"/> as it was.</summary>
    internal void SetColorsClassic()
    {
        uint[] c = Colors;
        c[(int)ImPatchCol.NodeBackground] = Col32(50, 50, 50, 255);
        c[(int)ImPatchCol.NodeBackgroundHovered] = Col32(75, 75, 75, 255);
        c[(int)ImPatchCol.NodeBackgroundSelected] = Col32(75, 75, 75, 255);
        c[(int)ImPatchCol.NodeOutline] = Col32(100, 100, 100, 255);
        c[(int)ImPatchCol.TitleBar] = Col32(69, 69, 138, 255);
        c[(int)ImPatchCol.TitleBarHovered] = Col32(82, 82, 161, 255);
        c[(int)ImPatchCol.TitleBarSelected] = Col32(82, 82, 161, 255);
        c[(int)ImPatchCol.Link] = Col32(255, 255, 255, 100);
        c[(int)ImPatchCol.LinkHovered] = Col32(105, 99, 204, 153);
        c[(int)ImPatchCol.LinkSelected] = Col32(105, 99, 204, 153);
        c[(int)ImPatchCol.Pin] = Col32(89, 102, 156, 170);
        c[(int)ImPatchCol.PinHovered] = Col32(102, 122, 179, 200);
        c[(int)ImPatchCol.BoxSelector] = Col32(82, 82, 161, 100);
        c[(int)ImPatchCol.BoxSelectorOutline] = Col32(82, 82, 161, 255);
        c[(int)ImPatchCol.GridBackground] = Col32(40, 40, 50, 200);
        c[(int)ImPatchCol.GridLine] = Col32(200, 200, 200, 40);
        c[(int)ImPatchCol.GridLinePrimary] = Col32(240, 240, 240, 60);

        // minimap colors
        c[(int)ImPatchCol.MiniMapBackground] = Col32(25, 25, 25, 100);
        c[(int)ImPatchCol.MiniMapBackgroundHovered] = Col32(25, 25, 25, 200);
        c[(int)ImPatchCol.MiniMapOutline] = Col32(150, 150, 150, 100);
        c[(int)ImPatchCol.MiniMapOutlineHovered] = Col32(150, 150, 150, 200);
        c[(int)ImPatchCol.MiniMapNodeBackground] = Col32(200, 200, 200, 100);
        c[(int)ImPatchCol.MiniMapNodeBackgroundSelected] = c[(int)ImPatchCol.MiniMapNodeBackgroundHovered];
        c[(int)ImPatchCol.MiniMapNodeBackgroundSelected] = Col32(200, 200, 240, 255);
        c[(int)ImPatchCol.MiniMapNodeOutline] = Col32(200, 200, 200, 100);
        c[(int)ImPatchCol.MiniMapLink] = c[(int)ImPatchCol.Link];
        c[(int)ImPatchCol.MiniMapLinkSelected] = c[(int)ImPatchCol.LinkSelected];
        c[(int)ImPatchCol.MiniMapCanvas] = Col32(200, 200, 200, 25);
        c[(int)ImPatchCol.MiniMapCanvasOutline] = Col32(200, 200, 200, 200);

        // Not in imnodes: light, on the same dark canvas as the dark preset,
        // in every state.
        c[(int)ImPatchCol.LinkOutline] = Col32(200, 200, 200, 200);
        c[(int)ImPatchCol.LinkOutlineHovered] = c[(int)ImPatchCol.LinkOutline];
        c[(int)ImPatchCol.LinkOutlineSelected] = c[(int)ImPatchCol.LinkOutline];

        // Not in imnodes: labels (plan step W7), white, as on the dark preset.
        c[(int)ImPatchCol.LinkLabelText] = Col32(255, 255, 255, 255);
        c[(int)ImPatchCol.PinLabelText] = Col32(255, 255, 255, 255);
        c[(int)ImPatchCol.PinLabelOutline] = Col32(20, 20, 20, 255);
    }

    /// <summary>imnodes' <c>StyleColorsLight</c>. As in imnodes, it leaves
    /// <see cref="ImPatchCol.MiniMapNodeBackgroundHovered"/> as it was.</summary>
    internal void SetColorsLight()
    {
        uint[] c = Colors;
        c[(int)ImPatchCol.NodeBackground] = Col32(240, 240, 240, 255);
        c[(int)ImPatchCol.NodeBackgroundHovered] = Col32(240, 240, 240, 255);
        c[(int)ImPatchCol.NodeBackgroundSelected] = Col32(240, 240, 240, 255);
        c[(int)ImPatchCol.NodeOutline] = Col32(100, 100, 100, 255);
        c[(int)ImPatchCol.TitleBar] = Col32(248, 248, 248, 255);
        c[(int)ImPatchCol.TitleBarHovered] = Col32(209, 209, 209, 255);
        c[(int)ImPatchCol.TitleBarSelected] = Col32(209, 209, 209, 255);
        // original imgui values: 66, 150, 250
        c[(int)ImPatchCol.Link] = Col32(66, 150, 250, 100);
        // original imgui values: 117, 138, 204
        c[(int)ImPatchCol.LinkHovered] = Col32(66, 150, 250, 242);
        c[(int)ImPatchCol.LinkSelected] = Col32(66, 150, 250, 242);
        // original imgui values: 66, 150, 250
        c[(int)ImPatchCol.Pin] = Col32(66, 150, 250, 160);
        c[(int)ImPatchCol.PinHovered] = Col32(66, 150, 250, 255);
        c[(int)ImPatchCol.BoxSelector] = Col32(90, 170, 250, 30);
        c[(int)ImPatchCol.BoxSelectorOutline] = Col32(90, 170, 250, 150);
        c[(int)ImPatchCol.GridBackground] = Col32(225, 225, 225, 255);
        c[(int)ImPatchCol.GridLine] = Col32(180, 180, 180, 100);
        c[(int)ImPatchCol.GridLinePrimary] = Col32(120, 120, 120, 100);

        // minimap colors
        c[(int)ImPatchCol.MiniMapBackground] = Col32(25, 25, 25, 100);
        c[(int)ImPatchCol.MiniMapBackgroundHovered] = Col32(25, 25, 25, 200);
        c[(int)ImPatchCol.MiniMapOutline] = Col32(150, 150, 150, 100);
        c[(int)ImPatchCol.MiniMapOutlineHovered] = Col32(150, 150, 150, 200);
        c[(int)ImPatchCol.MiniMapNodeBackground] = Col32(200, 200, 200, 100);
        c[(int)ImPatchCol.MiniMapNodeBackgroundSelected] = c[(int)ImPatchCol.MiniMapNodeBackgroundHovered];
        c[(int)ImPatchCol.MiniMapNodeBackgroundSelected] = Col32(200, 200, 240, 255);
        c[(int)ImPatchCol.MiniMapNodeOutline] = Col32(200, 200, 200, 100);
        c[(int)ImPatchCol.MiniMapLink] = c[(int)ImPatchCol.Link];
        c[(int)ImPatchCol.MiniMapLinkSelected] = c[(int)ImPatchCol.LinkSelected];
        c[(int)ImPatchCol.MiniMapCanvas] = Col32(200, 200, 200, 25);
        c[(int)ImPatchCol.MiniMapCanvasOutline] = Col32(200, 200, 200, 200);

        // Not in imnodes: dark, on this light canvas, so a link as light as
        // the canvas keeps a visible edge, in every state.
        c[(int)ImPatchCol.LinkOutline] = Col32(60, 60, 60, 200);
        c[(int)ImPatchCol.LinkOutlineHovered] = c[(int)ImPatchCol.LinkOutline];
        c[(int)ImPatchCol.LinkOutlineSelected] = c[(int)ImPatchCol.LinkOutline];

        // Not in imnodes: labels (plan step W7), dark on the pale tags this
        // light preset's colours make.
        c[(int)ImPatchCol.LinkLabelText] = Col32(30, 30, 30, 255);
        c[(int)ImPatchCol.PinLabelText] = Col32(30, 30, 30, 255);
        c[(int)ImPatchCol.PinLabelOutline] = Col32(255, 255, 255, 255);
    }
}

/// <summary>
/// How the editor reads the mouse and keyboard (imnodes' <c>ImNodesIO</c>).
/// The three modifiers are read from ImGui's IO each frame; see
/// <see cref="ModifierKey"/>.
/// </summary>
public sealed class ImPatchIO
{
    /// <summary>With this modifier held, a left drag pans the canvas, as the
    /// <see cref="AltMouseButton"/> does. Off by default.</summary>
    public ModifierKey EmulateThreeButtonMouse;

    /// <summary>With this modifier held, a left press on a link detaches it at
    /// its nearer end. The caller deletes the link, on
    /// <see cref="NodeEditor.IsLinkDestroyed"/>. Off by default.</summary>
    public ModifierKey LinkDetachWithModifierClick;

    /// <summary>With this modifier held, a left press on a node adds it to the
    /// selection or takes it out. <see cref="ModifierKey.None"/> means Ctrl,
    /// as in imnodes.</summary>
    public ModifierKey MultipleSelectModifier;

    /// <summary>The mouse button that pans the canvas.</summary>
    public ImGuiMouseButton AltMouseButton = ImGuiMouseButton.Middle;

    /// <summary>How fast the canvas pans, in pixels per second, while an
    /// element is dragged with the mouse outside the canvas.</summary>
    public float AutoPanningSpeed = 1000f;

    /// <summary>
    /// Click-click links (plan step W3; not in imnodes): a click on a pin, a
    /// press and release with the mouse kept within ImGui's drag threshold,
    /// holds a new link from it. The held link follows the mouse with no
    /// button down, snapping to pins as a dragged one does, and the next
    /// press ends it. A left press on a pin it snaps to makes the link
    /// (<see cref="NodeEditor.IsLinkCreated(out int, out int)"/>); a left press
    /// anywhere else, a right press, Escape, or its pin no longer being
    /// submitted lets it go (<see cref="NodeEditor.IsLinkDropped(bool)"/>).
    /// The press that ends it does nothing else. A left press in the minimap
    /// moves the view and the pan button pans, keeping the link held; there
    /// is no auto-panning while it is held, and no ImGui item on the canvas
    /// takes the mouse. A link begun by detaching one (with
    /// <see cref="LinkDetachWithModifierClick"/> or
    /// <see cref="AttributeFlags.EnableLinkDetachWithDragClick"/>) is never
    /// held. Off by default: a link is made only by a press, drag and release,
    /// as in imnodes.
    /// </summary>
    public bool HoldLinksOnClick;

    /// <summary>
    /// Editable bend points (plan step W4; not in imnodes). A link's points
    /// are the app's, passed to <see cref="NodeEditor.Link(int, int, int, System.ReadOnlySpan{System.Numerics.Vector2})"/>
    /// each frame; the link's curve passes through them whether this is on
    /// or off. On, the user edits them, and the library reports each edit
    /// for the app to make (<see cref="NodeEditor.GetLinkPointEdits"/>): a
    /// double-click on a link adds a point where the curve passes nearest
    /// the mouse, held by the press for a drag; a press on a point selects
    /// the link and drags the point; a double-click on a point removes it;
    /// and a node drag carries the points of every link whose two nodes it
    /// moves. The points show while their link is hovered or selected. Off,
    /// the default, nothing edits them or shows them, and a double-click on
    /// a link selects it, as in imnodes.
    /// </summary>
    public bool EditableLinkPoints;

    /// <summary>
    /// Loose link ends (plan step W5; not in imnodes). On:
    /// <list type="bullet">
    /// <item>a link being made that is let go of on free canvas (released
    /// there after a drag, or a held link pressed there; free canvas is
    /// inside the canvas, under no pin and no node, and not on the minimap)
    /// is left loose: <see cref="NodeEditor.IsLinkLeftLoose"/> reports where,
    /// and <see cref="NodeEditor.IsLinkDropped(bool)"/> does not. The app
    /// submits it from the next frame with <see cref="NodeEditor.LooseLink(int, int, System.Numerics.Vector2)"/>.
    /// Let go of anywhere else it is dropped, as before;</item>
    /// <item>Escape or a right press lets go of a link being dragged, as of
    /// a held one, reported as dropped;</item>
    /// <item>a press on a loose link's plug, or a press on a loose link with
    /// <see cref="LinkDetachWithModifierClick"/> held, picks it up: it is
    /// reported destroyed (<see cref="NodeEditor.IsLinkDestroyed"/>), and a
    /// link is made from its pin as from a press on the pin, through its
    /// bend points;</item>
    /// <item>with <see cref="HoldLinksOnClick"/> on too, a click that
    /// detaches a link (with <see cref="LinkDetachWithModifierClick"/> held)
    /// holds the detached end, rather than plugging it straight back;</item>
    /// <item>a node drag carries the free ends and bend points of its loose
    /// links, reported as edits (<see cref="LinkPointEditKind.EndMoved"/>,
    /// <see cref="LinkPointEditKind.Moved"/>).</item>
    /// </list>
    /// Off, the default, a link let go of on empty canvas is dropped and a
    /// loose link is drawn, hovered and selected as a link, as in imnodes.
    /// </summary>
    public bool LooseLinkEnds;

    /// <summary>
    /// Branching links (plan step W6; not in imnodes). With this modifier
    /// held, and <see cref="EditableLinkPoints"/> on, a left press on a link
    /// between two pins starts a new link from the link's output, branching
    /// from a dot on it: from the bend point under the mouse, or from a new
    /// point where the link's curve passes nearest the mouse, added to the
    /// link (reported as an <see cref="LinkPointEditKind.Added"/> edit) only
    /// once the branch is made or left loose. The new link is made, held
    /// and let go of as one begun from the output's pin is, and is reported
    /// as begun there (<see cref="NodeEditor.IsLinkStarted"/>);
    /// <see cref="NodeEditor.IsLinkBranching"/> says which link and point it
    /// branches from, for the app to submit it as a branch
    /// (<see cref="NodeEditor.Link(int, int, int, System.ReadOnlySpan{System.Numerics.Vector2}, LinkJunction)"/>).
    /// <see cref="LinkDetachWithModifierClick"/> held as well detaches
    /// instead, and a press on a pin starts a link from the pin as ever. A
    /// loose link is no trunk: the press does what it does without the
    /// modifier. <see cref="ModifierKey.None"/>, the default, is off.
    /// </summary>
    public ModifierKey LinkBranchModifier;

    /// <summary>
    /// Links that swing (plan step W9; not in imnodes). On, a link that
    /// hangs (<see cref="ImPatchStyle.LinkSlack"/> above zero; a taut one has
    /// nothing to swing) is a rope between its knots (its pins or free end,
    /// its bend points, a branch's dot, none of which swing): when they move
    /// it is left behind and swings, pulled back towards the curve it hangs
    /// in (<see cref="ImPatchStyle.LinkSwingPeriod"/>) and dying down
    /// (<see cref="ImPatchStyle.LinkSwingFade"/>), until it rests on that curve
    /// exactly. The link being made swings behind the mouse, and goes on
    /// swinging as the link it becomes. Hover, the box selector, the minimap,
    /// a point added or a branch begun, and a label all follow it as it
    /// swings. A pan never swings links; an app that zooms by moving its
    /// nodes calls <see cref="NodeEditor.CarryLinkSwing"/> as it does. Links
    /// new to the editor start at rest. Off, the default, links hang still,
    /// exactly as before.
    /// </summary>
    public bool SwingingLinks;

    /// <summary>How far the ropes step each frame, in seconds
    /// (<see cref="SwingingLinks"/>): 1/60 by default, a fixed step, so the
    /// same frames give the same picture every time, and real time on a 60 Hz
    /// display. Never ImGui's measured frame time unless the app sets it so.
    /// Taken as at most 1/20; 0 (or less) holds every swing still. Not in
    /// imnodes.</summary>
    public float LinkSwingStep = 1f / 60f;

    /// <summary>Whether a modifier is held, as imnodes reads its
    /// <c>bool*</c>: <see cref="ModifierKey.None"/> is never held.</summary>
    internal static bool IsHeld(ModifierKey key, ImGuiIOPtr io) => key switch
    {
        ModifierKey.Ctrl => io.KeyCtrl,
        ModifierKey.Shift => io.KeyShift,
        ModifierKey.Alt => io.KeyAlt,
        ModifierKey.Super => io.KeySuper,
        _ => false,
    };
}
