using System.Numerics;
using System.Runtime.InteropServices;
using ImPatch;
using Hexa.NET.ImGui;

namespace ImPatch.Tests;

/// <summary>
/// Loose links (docs/cable-features.md#loose-links), headless, frame by frame.
/// The bench is the app: it keeps its loose links (each a start attribute,
/// a free end and bend points, in grid space), submits them with
/// <see cref="NodeEditor.LooseLink(int, int, Vector2, ReadOnlySpan{Vector2})"/>,
/// and acts on what the library reports as the editor does: a link left
/// loose becomes a loose link (keeping the points of the one picked up, if
/// it was one), a loose link picked up is taken away, and point edits and
/// carried free ends are made to its copy. Three nodes in a row as in
/// <c>NodeEditorLinkPointTests</c>, each with an input pin, a button, an empty
/// area and an output pin; link 1 joins node 1's output to node 2's input
/// and link 2 node 2's to node 3's, each when submitted. The empty canvas
/// below the nodes is where links are let go of.
/// </summary>
[Collection(ImGuiContextCollection.Name)]
public sealed class NodeEditorLooseLinkTests
{
    /// <summary>Where the mouse waits: on the display, off the host
    /// window.</summary>
    private static readonly Vector2 Rest = new(795, 595);

    /// <summary>Empty canvas, below the nodes and clear of the minimap.</summary>
    private static readonly Vector2 Empty = new(300, 400), Elsewhere = new(420, 470);

    /// <summary>The link colours, unlike anything else drawn.</summary>
    private const uint LinkColour = 0xFF20C0A0, HoveredColour = 0xFFC02040, SelectedColour = 0xFF4060E0;

    private const uint OutlineColour = 0xFF8020E0, MiniMapLinkColour = 0xFF10E0E0;

    /// <summary>The plug's size (<see cref="ImPatchStyle.LooseEndPlugSize"/>'s
    /// default).</summary>
    private const float Plug = 8f;

    private static int In(int node) => node * 10;

    private static int Out(int node) => node * 10 + 2;

    // ----- left loose -----

    /// <summary>With <see cref="ImPatchIO.LooseLinkEnds"/> off, a link let go
    /// of on empty canvas is dropped, as in imnodes, and Escape does not let
    /// go of one being dragged.</summary>
    [Fact]
    public void WithTheFlagOffALinkLetGoOfOnEmptyCanvasIsDropped()
    {
        using var bench = new Bench(looseEnds: false);
        Vector2 from = bench.OutPin(1);
        bench.Frame(from);
        bench.Frame(from, left: true);
        bench.Frame(Empty, left: true);
        bench.Frame(Empty, left: true, escape: true);
        Assert.Equal(0, bench.DroppedCount);
        bench.Frame(Empty);
        Assert.Equal((1, 0), (bench.DroppedCount, bench.LeftLooseCount));
        Assert.Empty(bench.LooseLinks);
    }

    /// <summary>
    /// A link let go of on empty canvas is left loose there: reported by
    /// <see cref="NodeEditor.IsLinkLeftLoose"/>, with the attribute it came
    /// from and the end in grid space, and not dropped. From an input it is
    /// left loose too (the app may refuse it).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALinkLetGoOfOnEmptyCanvasIsLeftLooseThere(bool fromOutput)
    {
        using var bench = new Bench();
        Vector2 from = fromOutput ? bench.OutPin(1) : bench.InPin(3);
        bench.Drag(from, Empty - from);
        Assert.True(bench.LeftLoose);
        Assert.Equal(fromOutput ? Out(1) : In(3), bench.LastLeftAt);
        Assert.Equal(bench.ToGrid(Empty), bench.LastLeftEnd);
        Assert.Equal((0, 0, 1), (bench.DroppedCount, bench.CreatedCount, bench.LeftLooseCount));
        bench.Frame(Empty);
        Assert.False(bench.LeftLoose);
        Assert.Single(bench.LooseLinks);
    }

    /// <summary>With grid snapping on, the free end is snapped to the grid,
    /// as a node's origin is.</summary>
    [Fact]
    public void WithGridSnappingTheEndIsSnapped()
    {
        using var bench = new Bench();
        bench.Snap(true);
        Vector2 from = bench.OutPin(1);
        Vector2 at = Empty + new Vector2(7, -5);
        bench.Drag(from, at - from);
        Assert.True(bench.LeftLoose);
        Vector2 end = bench.LastLeftEnd;
        Assert.Equal(0f, MathF.IEEERemainder(end.X, 24f), 3);
        Assert.Equal(0f, MathF.IEEERemainder(end.Y, 24f), 3);
        Assert.True(Vector2.Distance(end, bench.ToGrid(at)) <= 12f * MathF.Sqrt(2f));
    }

    /// <summary>Let go of on a node, on the minimap or on its own pin, a link
    /// is dropped as before, not left loose.</summary>
    [Theory]
    [InlineData("node")]
    [InlineData("minimap")]
    [InlineData("own pin")]
    public void ALinkLetGoOfOnANodeTheMiniMapOrItsOwnPinIsDropped(string where)
    {
        using var bench = new Bench { MiniMap = true };
        bench.Settle();
        Vector2 from = bench.OutPin(1);
        Vector2 to = where switch
        {
            "node" => bench.SpacerCentre(2),
            "minimap" => bench.MiniMapCentre(),
            _ => from,
        };
        bench.Frame(from);
        bench.Frame(from, left: true);
        bench.Frame(Empty, left: true);
        bench.Frame(to, left: true);
        bench.Frame(to);
        Assert.Equal((1, 0), (bench.DroppedCount, bench.LeftLooseCount));
    }

    /// <summary>Escape or a right press lets go of a link being dragged:
    /// dropped there and then, and the release after makes nothing and
    /// leaves nothing loose.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EscapeOrARightPressLetsGoOfADraggedLink(bool escape)
    {
        using var bench = new Bench();
        Vector2 from = bench.OutPin(1);
        bench.Frame(from);
        bench.Frame(from, left: true);
        bench.Frame(Empty, left: true);
        bench.Frame(Empty, left: true, right: !escape, escape: escape);
        Assert.True(bench.Dropped);
        bench.Frame(Empty, left: true);
        bench.Frame(Empty);
        bench.Frame(Empty);
        Assert.Equal((1, 0, 0), (bench.DroppedCount, bench.LeftLooseCount, bench.CreatedCount));
    }

    /// <summary>A held link clicked on empty canvas is left loose there;
    /// clicked on a node it is dropped, as before.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AHeldLinkClickedOnEmptyCanvasIsLeftLooseAndOnANodeDropped(bool onCanvas)
    {
        using var bench = new Bench(hold: true);
        bench.Click(bench.OutPin(1));
        Assert.True(bench.Held);
        Vector2 at = onCanvas ? Empty : bench.SpacerCentre(2);
        bench.Click(at);
        Assert.False(bench.Held);
        Assert.Equal(onCanvas ? (0, 1) : (1, 0), (bench.DroppedCount, bench.LeftLooseCount));
        if (onCanvas)
        {
            Assert.Equal((Out(1), bench.ToGrid(Empty)), (bench.LastLeftAt, bench.LastLeftEnd));
        }
    }

    // ----- drawing -----

    /// <summary>
    /// A loose link runs from its pin to its free end, where the plug is
    /// drawn: a barrel in the link's colour centred on the end, and a tip in
    /// the outline's colour beyond it on the way the link runs (rightwards
    /// from an output, leftwards from an input), nowhere else.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALooseLinkIsDrawnToItsEndWithAPlugThere(bool fromOutput)
    {
        using var bench = new Bench { Capture = true };
        bench.AddLoose(fromOutput ? Out(1) : In(3), bench.ToGrid(Empty));
        bench.Settle();
        Vector2 pin = fromOutput ? bench.OutPin(1) : bench.InPin(3);
        float way = fromOutput ? 1f : -1f;
        Assert.True(bench.NearestDrawn(LinkColour, pin) < 3.5f);
        Assert.True(bench.NearestDrawn(LinkColour, Empty + new Vector2(0.75f * Plug, 0.5f * Plug)) < 1.5f);
        Assert.True(bench.NearestDrawn(LinkColour, Empty - new Vector2(0.75f * Plug, 0.5f * Plug)) < 1.5f);
        Assert.True(bench.NearestDrawn(OutlineColour, Empty + new Vector2(way * 1.5f * Plug, 0.2f * Plug)) < 1.5f);
        foreach (var (pos, col) in bench.Vertices)
        {
            if ((col & 0xFFFFFF) != (OutlineColour & 0xFFFFFF)) continue;
            Assert.InRange(way * (pos.X - Empty.X), 0.75f * Plug - 1f, 1.5f * Plug + 1f);
            Assert.InRange(MathF.Abs(pos.Y - Empty.Y), 0f, 0.2f * Plug + 1f);
        }
    }

    /// <summary>The minimap draws a loose link's curve, to its free
    /// end.</summary>
    [Fact]
    public void TheMiniMapDrawsALooseLink()
    {
        using var bench = new Bench { Capture = true, MiniMap = true };
        bench.AddLoose(Out(1), bench.ToGrid(Empty));
        bench.Settle();
        bench.Settle();
        Assert.True(bench.NearestDrawn(MiniMapLinkColour, bench.MiniMapSpace(Empty)) < 3.5f);
        Assert.True(bench.NearestDrawn(MiniMapLinkColour, bench.MiniMapSpace(bench.OutPin(1))) < 3.5f);
    }

    // ----- hovering -----

    /// <summary>
    /// The plug is hovered within <see cref="ImPatchStyle.LooseEndHoverRadius"/>
    /// of the free end (the link with it), not beyond, not where a node lies
    /// over it, and not with <see cref="ImPatchIO.LooseLinkEnds"/> off.
    /// </summary>
    [Fact]
    public void ThePlugIsHoveredWithinItsRadius()
    {
        using var bench = new Bench();
        var loose = bench.AddLoose(Out(1), bench.ToGrid(Empty));
        bench.Settle();
        bench.Frame(Empty);
        Assert.True(bench.PlugHovered);
        Assert.Equal(loose.Id, bench.PlugLink);
        Assert.True(bench.LinkHovered);
        Assert.Equal(loose.Id, bench.HoveredLink);
        bench.Frame(Empty + new Vector2(0, 11));
        Assert.True(bench.PlugHovered);
        bench.Frame(Empty + new Vector2(0, 13));
        Assert.False(bench.PlugHovered);

        // Over a pin a link hangs from, that link is hovered, not as a plug.
        bench.Linked[1] = true;
        bench.Frame(Empty);
        Assert.True(bench.PlugHovered);
        bench.Frame(bench.OutPin(1));
        Assert.True(bench.LinkHovered);
        Assert.Equal(1, bench.HoveredLink);
        Assert.False(bench.PlugHovered);
        bench.Linked[1] = false;

        loose.End = bench.ToGrid(bench.SpacerCentre(2));
        bench.Frame(bench.SpacerCentre(2));
        bench.Frame(bench.SpacerCentre(2));
        Assert.False(bench.PlugHovered);
        Assert.True(bench.NodeHovered);

        loose.End = bench.ToGrid(Empty);
        bench.LooseEnds = false;
        bench.Frame(Empty);
        bench.Frame(Empty);
        Assert.False(bench.PlugHovered);
    }

    /// <summary>With points not editable (<see cref="ImPatchIO.EditableLinkPoints"/>
    /// off), a loose link's plug still hovers and its points do not.</summary>
    [Fact]
    public void WithPointsNotEditableThePlugStillHoversAndPointsDoNot()
    {
        using var bench = new Bench(editable: false);
        Vector2 point = new(240, 450);
        bench.AddLoose(Out(1), bench.ToGrid(Empty), bench.ToGrid(point));
        bench.Settle();
        bench.Frame(point);
        Assert.False(bench.PointHovered);
        bench.Frame(Empty);
        Assert.True(bench.PlugHovered);
    }

    /// <summary>A selected loose link shows its bend points, as a link does:
    /// drawn wider than the curve there; not selected or hovered, they do
    /// not show.</summary>
    [Fact]
    public void ASelectedLooseLinkShowsItsPoints()
    {
        using var bench = new Bench { Capture = true };
        Vector2 point = new(240, 450);
        var loose = bench.AddLoose(Out(1), bench.ToGrid(Empty), bench.ToGrid(point));
        bench.Settle();
        Vector2 along = NodeEditor.KnotTangent(bench.OutPin(1), point, Empty);
        float plain = bench.SpreadAcross(LinkColour, point, along, 6f);
        bench.SelectLink(loose.Id);
        bench.Settle();
        float shown = bench.SpreadAcross(SelectedColour, point, along, 6f);
        Assert.True(plain < 3f, $"the curve alone spreads {plain} px across");
        Assert.True(shown > 3.5f, $"the selected point spreads {shown} px across");
    }

    /// <summary>Of a plug and a bend point both in reach, the nearer is
    /// hovered.</summary>
    [Fact]
    public void TheNearerOfAPlugAndABendPointIsHovered()
    {
        using var bench = new Bench();
        var loose = bench.AddLoose(Out(1), bench.ToGrid(Empty), bench.ToGrid(Empty - new Vector2(10, 0)));
        bench.Settle();
        bench.Frame(Empty - new Vector2(3, 0));
        Assert.True(bench.PlugHovered);
        Assert.False(bench.PointHovered);
        bench.Frame(Empty - new Vector2(7, 0));
        Assert.False(bench.PlugHovered);
        Assert.True(bench.PointHovered);
        Assert.Equal((loose.Id, 0), (bench.PointLink, bench.PointIndex));
    }

    // ----- picking up -----

    /// <summary>
    /// A press on the plug picks the link up: reported destroyed (the bench
    /// takes it away), and a link is made from its pin; released on a pin
    /// that can take it, the link is created there.
    /// </summary>
    [Fact]
    public void APressOnThePlugPicksItUpAndAReleaseOnAPinMakesTheLink()
    {
        using var bench = new Bench();
        var loose = bench.AddLoose(Out(1), bench.ToGrid(Empty));
        bench.Settle();
        bench.Frame(Empty);
        bench.Frame(Empty, left: true);
        Assert.Equal((1, loose.Id), (bench.DestroyedCount, bench.LastDestroyed));
        Assert.Empty(bench.LooseLinks);
        Vector2 pin = bench.InPin(2);
        bench.Frame(pin, left: true);
        bench.Frame(pin, left: true);
        bench.Frame(pin);
        Assert.Equal((1, Out(1), In(2)), (bench.CreatedCount, bench.LastCreatedStart, bench.LastCreatedEnd));
        Assert.Equal(0, bench.LeftLooseCount);
    }

    /// <summary>A link picked up by its plug and let go of on empty canvas
    /// is left loose there, through its bend points, drawn through them
    /// while dragged.</summary>
    [Fact]
    public void APickedUpLinkLetGoOfOnEmptyCanvasMovesThere()
    {
        using var bench = new Bench { Capture = true };
        Vector2 point = new(240, 450);
        bench.AddLoose(Out(1), bench.ToGrid(Empty), bench.ToGrid(point));
        bench.Settle();
        bench.Frame(Empty);
        bench.Frame(Empty, left: true);
        bench.Frame(Elsewhere, left: true);
        Assert.True(bench.NearestDrawn(LinkColour, point) < 3.5f);
        bench.Frame(Elsewhere, left: true);
        bench.Frame(Elsewhere);
        Assert.Equal(1, bench.LeftLooseCount);
        var moved = Assert.Single(bench.LooseLinks);
        Assert.Equal((Out(1), bench.ToGrid(Elsewhere)), (moved.Start, moved.End));
        Assert.Equal(new[] { bench.ToGrid(point) }, moved.Points);
    }

    /// <summary>With <see cref="ImPatchIO.HoldLinksOnClick"/>, a click on the
    /// plug picks the link up and holds it, and a click on a pin makes
    /// it.</summary>
    [Fact]
    public void AClickOnThePlugHoldsTheLink()
    {
        using var bench = new Bench(hold: true);
        var loose = bench.AddLoose(Out(1), bench.ToGrid(Empty));
        bench.Settle();
        bench.Click(Empty);
        Assert.True(bench.Held);
        Assert.Equal((1, loose.Id), (bench.DestroyedCount, bench.LastDestroyed));
        bench.Click(bench.InPin(2));
        Assert.False(bench.Held);
        Assert.Equal((1, Out(1), In(2)), (bench.CreatedCount, bench.LastCreatedStart, bench.LastCreatedEnd));
    }

    /// <summary>A press on a loose link's curve selects it, as a link's;
    /// with the detach modifier held it picks it up instead. Off,
    /// <see cref="ImPatchIO.LooseLinkEnds"/> leaves both presses
    /// selecting.</summary>
    [Theory]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    public void APressOnTheCurveSelectsItAndACtrlPressPicksItUp(bool looseEnds, bool ctrl, bool picked)
    {
        using var bench = new Bench(looseEnds: looseEnds);
        var loose = bench.AddLoose(Out(1), bench.ToGrid(Empty));
        bench.Settle();
        Vector2 on = bench.OnLoose(loose, 0.5f);
        bench.Frame(on, ctrl: ctrl);
        Assert.True(bench.LinkHovered);
        Assert.False(bench.PlugHovered);
        bench.Frame(on, left: true, ctrl: ctrl);
        Assert.Equal(picked ? 1 : 0, bench.DestroyedCount);
        bench.Frame(on, ctrl: ctrl);
        Assert.Equal(!picked, bench.LinkSelected(loose.Id));
    }

    /// <summary>A loose link's curve is hovered within
    /// <see cref="ImPatchStyle.LinkHoverDistance"/> of it, as a link's, and
    /// not beyond.</summary>
    [Theory]
    [InlineData(6f, true)]
    [InlineData(15f, false)]
    public void TheCurveIsHoveredWithinTheLinksHoverDistance(float off, bool hovered)
    {
        using var bench = new Bench();
        var loose = bench.AddLoose(Out(1), bench.ToGrid(Empty));
        bench.Settle();
        Vector2 on = bench.OnLoose(loose, 0.5f);
        Vector2 along = Vector2.Normalize(bench.OnLoose(loose, 0.51f) - bench.OnLoose(loose, 0.49f));
        Vector2 across = new(-along.Y, along.X);
        if (across.Y < 0) across = -across; // away from the nodes, above
        bench.Frame(on + across * off);
        Assert.False(bench.NodeHovered || bench.PlugHovered);
        Assert.Equal(hovered, bench.LinkHovered);
    }

    /// <summary>A Ctrl+press on the pin a loose link hangs from starts a new
    /// link from the pin, as on a pin with no link, and leaves the loose one
    /// where it is: only its plug, or its curve, picks it up.</summary>
    [Fact]
    public void ACtrlPressOnItsPinStartsANewLink()
    {
        using var bench = new Bench();
        bench.AddLoose(Out(1), bench.ToGrid(Empty));
        bench.Settle();
        Vector2 pin = bench.OutPin(1);
        bench.Frame(pin, ctrl: true);
        bench.Frame(pin, left: true, ctrl: true);
        Assert.Equal(0, bench.DestroyedCount);
        bench.Frame(Elsewhere, left: true, ctrl: true);
        bench.Frame(Elsewhere, left: true);
        bench.Frame(Elsewhere);
        Assert.Equal(1, bench.LeftLooseCount);
        Assert.Equal(2, bench.LooseLinks.Count);
    }

    /// <summary>With the flag off, a press on the plug does not pick the
    /// link up.</summary>
    [Fact]
    public void WithTheFlagOffAPressOnThePlugDoesNotPickItUp()
    {
        using var bench = new Bench(looseEnds: false);
        bench.AddLoose(Out(1), bench.ToGrid(Empty));
        bench.Settle();
        bench.Click(Empty);
        Assert.Equal(0, bench.DestroyedCount);
        Assert.Single(bench.LooseLinks);
    }

    // ----- detaching -----

    /// <summary>A link detached with Ctrl from its input end and let go of
    /// on empty canvas is left loose from its output.</summary>
    [Fact]
    public void ALinkDetachedOntoEmptyCanvasIsLeftLoose()
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Settle();
        Vector2 near = bench.PieceAt(1, 0.85f);
        bench.Frame(near, ctrl: true);
        bench.Frame(near, left: true, ctrl: true);
        Assert.Equal((1, 1), (bench.DestroyedCount, bench.LastDestroyed));
        bench.Frame(Empty, left: true, ctrl: true);
        bench.Frame(Empty, left: true);
        bench.Frame(Empty);
        Assert.Equal((Out(1), bench.ToGrid(Empty)), (bench.LastLeftAt, bench.LastLeftEnd));
        Assert.Equal((0, 1), (bench.DroppedCount, bench.LeftLooseCount));
    }

    /// <summary>
    /// With <see cref="ImPatchIO.HoldLinksOnClick"/>, a Ctrl+click on a link
    /// detaches its end and holds it (with loose ends off it goes straight
    /// back, as imnodes' detach does), and a click on a pin plugs it in.
    /// </summary>
    [Fact]
    public void ACtrlClickDetachHoldsTheEnd()
    {
        using var bench = new Bench(hold: true);
        bench.Linked[1] = true;
        bench.Settle();
        Vector2 near = bench.PieceAt(1, 0.85f);
        bench.Frame(near, ctrl: true);
        bench.Frame(near, left: true, ctrl: true);
        bench.Frame(near, ctrl: true);
        Assert.True(bench.Held);
        Assert.Equal(1, bench.DestroyedCount);
        bench.Click(bench.InPin(2));
        Assert.Equal((1, Out(1), In(2)), (bench.CreatedCount, bench.LastCreatedStart, bench.LastCreatedEnd));
    }

    // ----- points, boxes and node drags -----

    /// <summary>A double-click on a loose link's curve adds a bend point to
    /// it, as on a link.</summary>
    [Fact]
    public void ADoubleClickOnALooseLinkAddsAPoint()
    {
        using var bench = new Bench();
        var loose = bench.AddLoose(Out(1), bench.ToGrid(Empty));
        bench.Settle();
        Vector2 on = bench.OnLoose(loose, 0.5f);
        bench.DoubleClick(on);
        var added = Assert.Single(loose.Points);
        Assert.True(Vector2.Distance(bench.ToGrid(on), added) < 3.5f);
        Assert.Equal(0, bench.DestroyedCount);
    }

    /// <summary>The box selector takes a loose link where it touches the
    /// plug alone (its tip, beyond the curve's end), and not when it stops
    /// short.</summary>
    [Theory]
    [InlineData(8f, true)]
    [InlineData(13f, false)]
    public void TheBoxSelectorTakesALooseLinkByItsPlug(float reach, bool taken)
    {
        using var bench = new Bench();
        var loose = bench.AddLoose(Out(1), bench.ToGrid(Empty));
        bench.Settle();
        bench.Box(Empty + new Vector2(16, 6), Empty + new Vector2(reach, -6));
        Assert.Equal(taken, bench.LinkSelected(loose.Id));
    }

    /// <summary>
    /// A node drag carries the free ends and bend points of the loose links
    /// hanging from the nodes it moves, reported as edits (the end's as
    /// <see cref="LinkPointEditKind.EndMoved"/>), whether or not points are
    /// editable; a loose link of a node left where it was stays; with
    /// <see cref="ImPatchIO.LooseLinkEnds"/> off none is carried.
    /// </summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void ANodeDragCarriesItsLooseLinks(bool looseEnds, bool editable)
    {
        using var bench = new Bench(looseEnds: looseEnds, editable: editable);
        Vector2 end = bench.ToGrid(Empty), point = bench.ToGrid(new Vector2(240, 450)), other = bench.ToGrid(Elsewhere);
        var moving = bench.AddLoose(Out(1), end, point);
        var staying = bench.AddLoose(Out(2), other);
        bench.Settle();
        bench.Select(1);
        Vector2 by = new(30, 20);
        bench.Drag(bench.SpacerCentre(1), by);
        Vector2 carried = looseEnds ? by : Vector2.Zero;
        Assert.Equal(end + carried, moving.End);
        Assert.Equal(new[] { point + carried }, moving.Points);
        Assert.Equal(other, staying.End);
        if (looseEnds)
        {
            Assert.Contains(bench.AllEdits, e => e.Kind == LinkPointEditKind.EndMoved && e.LinkId == moving.Id && e.Index == -1);
        }
        else
        {
            Assert.Empty(bench.AllEdits);
        }
    }

    /// <summary>A node drag carries only the loose links of the nodes it
    /// moves, whatever was moved before: a node dragged earlier keeps its
    /// last move (<c>NodeData.TranslatedBy</c>), which must not carry its
    /// loose links again.</summary>
    [Fact]
    public void ANodeDragLeavesTheLooseLinksOfANodeMovedEarlier()
    {
        using var bench = new Bench();
        var first = bench.AddLoose(Out(1), bench.ToGrid(Empty));
        var second = bench.AddLoose(Out(2), bench.ToGrid(Elsewhere));
        bench.Settle();
        Vector2 by = new(30, 20);
        bench.Select(2);
        bench.Drag(bench.SpacerCentre(2), by);
        Assert.Equal(bench.ToGrid(Elsewhere) + by, second.End);
        bench.Settle();
        bench.Select(1);
        bench.Drag(bench.SpacerCentre(1), by);
        Assert.Equal(bench.ToGrid(Empty) + by, first.End);
        Assert.Equal(bench.ToGrid(Elsewhere) + by, second.End);
    }

    /// <summary>With points not editable, a node drag reports no edit to a
    /// link's bend points, even with both its nodes moved: only loose links
    /// are carried (above), their ends being their own.</summary>
    [Fact]
    public void WithPointsNotEditableANodeDragCarriesNoLinksPoints()
    {
        using var bench = new Bench(editable: false);
        bench.Linked[1] = true;
        Vector2 point = bench.ToGrid(new Vector2(240, 450));
        bench.Points[1].Add(point);
        bench.Settle();
        bench.Select(1, 2);
        bench.Drag(bench.SpacerCentre(1), new Vector2(30, 20));
        Assert.Equal(new[] { point }, bench.Points[1]);
        Assert.DoesNotContain(bench.AllEdits, e => e.LinkId == 1);
    }

    /// <summary>A loose link's free end counts in the canvas's content, as
    /// a bend point does: one far off widens what the minimap
    /// shows.</summary>
    [Fact]
    public void AFarFreeEndWidensTheMiniMap()
    {
        using var bench = new Bench { MiniMap = true };
        bench.AddLoose(Out(1), bench.ToGrid(Empty));
        bench.Settle();
        float scaling = bench.MiniMapScaling();
        bench.AddLoose(Out(2), bench.ToGrid(Empty) + new Vector2(3000, 2000));
        bench.Settle();
        Assert.True(bench.MiniMapScaling() < scaling * 0.8f, "the far end is not in the minimap's content");
    }

    // ----- allocation -----

    /// <summary>Warm frames allocate nothing (the library's rule:
    /// docs/frame-and-threads.md#allocation) hovering a plug, picking a loose
    /// link up and leaving it loose elsewhere, holding it by a click and
    /// leaving it loose by another, moving its node, and box selecting it,
    /// the minimap shown.</summary>
    [Fact]
    public void WarmFramesAllocateNothing()
    {
        using var bench = new Bench(hold: true) { MiniMap = true };
        var loose = bench.AddLoose(Out(1), bench.ToGrid(Empty), bench.ToGrid(new Vector2(240, 450)));
        bench.Settle();
        Vector2 spacer = bench.SpacerCentre(1);

        var frames = new List<(Vector2 Mouse, bool Left, Action? Before)>();
        void Add(Vector2 mouse, bool left = false, Action? before = null) => frames.Add((mouse, left, before));

        // Hover the plug; drag it elsewhere and back.
        Add(Empty);
        Add(Empty, left: true);
        Add(Elsewhere, left: true);
        Add(Elsewhere);
        Add(Elsewhere, left: true);
        Add(Empty, left: true);
        Add(Empty);
        // Hold it by a click, leave it loose by another (on its own spot).
        Add(Empty, left: true);
        Add(Empty);
        Add(Elsewhere);
        Add(Empty);
        Add(Empty, left: true);
        Add(Empty);
        // Move node 1, with the loose link, there and back.
        Add(spacer, before: () => bench.Select(1));
        Add(spacer, left: true);
        Add(spacer + new Vector2(30, 20), left: true);
        Add(spacer, left: true);
        Add(spacer);
        // Box over the plug's tip.
        Add(Empty + new Vector2(16, 6));
        Add(Empty + new Vector2(16, 6), left: true);
        Add(Empty + new Vector2(8, -6), left: true);
        Add(Empty + new Vector2(8, -6));
        Add(Rest);

        long warm = 0;
        for (int pass = 0; pass < 5; pass++)
        {
            foreach (var f in frames)
            {
                f.Before?.Invoke();
                long before = GC.GetAllocatedBytesForCurrentThread();
                bench.Frame(f.Mouse, f.Left);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (pass >= 3)
                {
                    warm += bytes;
                }
            }
        }
        Assert.True(bench.LeftLooseCount >= 10);
        Assert.True(bench.DestroyedCount >= 10);
        Assert.Single(bench.LooseLinks);
        Assert.Equal(bench.ToGrid(Empty), loose.End);
        Assert.Equal(0, warm);
    }

    /// <summary>A loose link the bench keeps: grid space.</summary>
    private sealed class Loose
    {
        public int Id;
        public int Start;
        public Vector2 End;
        public readonly List<Vector2> Points = [];
    }

    private sealed class Bench : IDisposable
    {
        private static readonly Vector2 HostPos = new(20, 20), HostSize = new(760, 560);
        private static readonly Vector2 SpacerSize = new(100, 40);

        private readonly ImGuiContextPtr _gui;
        private readonly ImPatchContext _nodes;
        private readonly EditorContext _editor;
        private readonly Vector2[] _pos = new Vector2[4], _size = new Vector2[4], _grid = new Vector2[4];
        private readonly Vector2[] _inMin = new Vector2[4], _inMax = new Vector2[4];
        private readonly Vector2[] _outMin = new Vector2[4], _outMax = new Vector2[4];
        private readonly Vector2[] _spacerMin = new Vector2[4], _spacerMax = new Vector2[4];
        private readonly Stack<Loose> _spare = new();
        private Loose? _carried;
        private int _detached = -1;
        private int _nextId = 101;
        private Vector2 _offset;

        /// <summary>Links 1 and 2, each submitted or not.</summary>
        public readonly bool[] Linked = new bool[3];

        /// <summary>Links 1 and 2's points, grid space.</summary>
        public readonly List<Vector2>[] Points = [[], [], []];

        /// <summary>The loose links, submitted each frame in order.</summary>
        public readonly List<Loose> LooseLinks = [];

        /// <summary>Every edit reported so far (room for the warm frames'
        /// test, so its growing is no allocation of the library's).</summary>
        public readonly List<LinkPointEdit> AllEdits = new(1024);

        public bool MiniMap, LooseEnds, Editable, Capture;

        public readonly List<(Vector2 Pos, uint Col)> Vertices = [];

        /// <summary>The queries, after the last frame's editor ended.</summary>
        public bool Held, Dropped, LeftLoose, LinkHovered, PlugHovered, PointHovered, NodeHovered;

        public int HoveredLink, PlugLink, PointLink, PointIndex;

        /// <summary>How many times each was reported, and the last one's
        /// details.</summary>
        public int DroppedCount, LeftLooseCount, CreatedCount, DestroyedCount;

        public int LastLeftAt, LastCreatedStart, LastCreatedEnd, LastDestroyed;

        public Vector2 LastLeftEnd;

        public Bench(bool looseEnds = true, bool hold = false, bool editable = true)
        {
            _gui = HeadlessImGui.Create(new Vector2(800, 600));
            ImGui.GetIO().ConfigInputTrickleEventQueue = false;
            _nodes = NodeEditor.CreateContext();
            NodeEditor.SetCurrentContext(_nodes);
            _editor = NodeEditor.EditorContextCreate();
            NodeEditor.EditorContextSet(_editor);
            NodeEditor.GetIO().HoldLinksOnClick = hold;
            NodeEditor.GetIO().LinkDetachWithModifierClick = ModifierKey.Ctrl;
            LooseEnds = looseEnds;
            Editable = editable;
            ImPatchStyle style = NodeEditor.GetStyle();
            style.Colors[(int)ImPatchCol.Link] = LinkColour;
            style.Colors[(int)ImPatchCol.LinkHovered] = HoveredColour;
            style.Colors[(int)ImPatchCol.LinkSelected] = SelectedColour;
            style.Colors[(int)ImPatchCol.LinkOutline] = OutlineColour;
            style.Colors[(int)ImPatchCol.MiniMapLink] = MiniMapLinkColour;
            for (int id = 1; id <= 3; id++)
            {
                NodeEditor.SetNodeGridSpacePos(id, new Vector2(40 + 260 * (id - 1), 120));
            }
            Settle();
        }

        public Loose AddLoose(int start, Vector2 end, params Vector2[] points)
        {
            var loose = new Loose { Id = _nextId++, Start = start, End = end };
            loose.Points.AddRange(points);
            LooseLinks.Add(loose);
            return loose;
        }

        public void MakeCurrent()
        {
            ImGui.SetCurrentContext(_gui);
            NodeEditor.SetCurrentContext(_nodes);
            NodeEditor.EditorContextSet(_editor);
        }

        public void Settle()
        {
            Frame(Rest);
            Frame(Rest);
        }

        public void Click(Vector2 at)
        {
            Frame(at);
            Frame(at, left: true);
            Frame(at);
        }

        /// <summary>A double-click, after ImGui's double-click time has
        /// passed since any press.</summary>
        public void DoubleClick(Vector2 at)
        {
            for (int i = 0; i < 24; i++) Frame(at);
            Frame(at, left: true);
            Frame(at);
            Frame(at, left: true);
            Frame(at);
        }

        /// <summary>A press, a drag by <paramref name="by"/> over two frames,
        /// and a release.</summary>
        public void Drag(Vector2 from, Vector2 by)
        {
            Frame(from);
            Frame(from, left: true);
            Frame(from + by * 0.5f, left: true);
            Frame(from + by, left: true);
            Frame(from + by);
        }

        /// <summary>A box selection, begun on empty canvas.</summary>
        public void Box(Vector2 from, Vector2 to)
        {
            Frame(from);
            Assert.False(LinkHovered || NodeHovered || PlugHovered, "the box begins on something");
            Frame(from, left: true);
            Frame(to, left: true);
            Frame(to);
        }

        public void Select(params int[] ids)
        {
            MakeCurrent();
            NodeEditor.ClearNodeSelection();
            NodeEditor.ClearLinkSelection();
            foreach (int id in ids) NodeEditor.SelectNode(id);
        }

        public void Snap(bool on)
        {
            MakeCurrent();
            ImPatchStyle style = NodeEditor.GetStyle();
            style.Flags = on ? style.Flags | ImPatchStyleFlags.GridSnapping : style.Flags & ~ImPatchStyleFlags.GridSnapping;
        }

        public Vector2 ToScreen(Vector2 grid) => grid + _offset;

        public Vector2 ToGrid(Vector2 screen) => screen - _offset;

        public Vector2 OutPin(int id) => new(_pos[id].X + _size[id].X, (_outMin[id].Y + _outMax[id].Y) * 0.5f);

        public Vector2 InPin(int id) => new(_pos[id].X, (_inMin[id].Y + _inMax[id].Y) * 0.5f);

        public Vector2 SpacerCentre(int id) => (_spacerMin[id] + _spacerMax[id]) * 0.5f;

        public float MiniMapScaling() => _editor.MiniMapScaling;

        public Vector2 MiniMapCentre() => (_editor.MiniMapRectScreenSpace.Min + _editor.MiniMapRectScreenSpace.Max) * 0.5f;

        public Vector2 MiniMapSpace(Vector2 screen)
        {
            MakeCurrent();
            return NodeEditor.ScreenSpaceToMiniMapSpace(_editor, screen);
        }

        /// <summary>The screen point at <paramref name="t"/> along link
        /// <paramref name="link"/> (1 or 2) with no points.</summary>
        public Vector2 PieceAt(int link, float t)
        {
            var c = NodeEditor.GetLinkPiece([OutPin(link), InPin(link + 1)], 0, 0.1f);
            return NodeEditor.EvalCubicBezier(t, c.P0, c.P1, c.P2, c.P3);
        }

        /// <summary>The screen point at <paramref name="t"/> along a loose
        /// link from an output with no points.</summary>
        public Vector2 OnLoose(Loose loose, float t)
        {
            int node = loose.Start / 10;
            var c = NodeEditor.GetLinkPiece([OutPin(node), ToScreen(loose.End)], 0, 0.1f);
            return NodeEditor.EvalCubicBezier(t, c.P0, c.P1, c.P2, c.P3);
        }

        public void SelectLink(int id)
        {
            MakeCurrent();
            NodeEditor.SelectLink(id);
        }

        /// <summary>Of the captured vertices of the colour within
        /// <paramref name="within"/> of <paramref name="centre"/>, how far the
        /// farthest lies across the line through it along
        /// <paramref name="along"/>.</summary>
        public float SpreadAcross(uint colour, Vector2 centre, Vector2 along, float within)
        {
            float spread = 0f;
            foreach (var (pos, col) in Vertices)
            {
                if ((col & 0xFFFFFF) != (colour & 0xFFFFFF) || Vector2.Distance(pos, centre) > within) continue;
                Vector2 d = pos - centre;
                spread = MathF.Max(spread, MathF.Abs(d.X * along.Y - d.Y * along.X));
            }
            return spread;
        }

        public bool LinkSelected(int id)
        {
            MakeCurrent();
            return NodeEditor.IsLinkSelected(id);
        }

        public float NearestDrawn(uint colour, Vector2 at)
        {
            float nearest = float.MaxValue;
            foreach (var (pos, col) in Vertices)
            {
                if ((col & 0xFFFFFF) == (colour & 0xFFFFFF)) nearest = MathF.Min(nearest, Vector2.Distance(pos, at));
            }
            return nearest;
        }

        public void Frame(Vector2 mouse, bool left = false, bool right = false, bool ctrl = false, bool escape = false)
        {
            MakeCurrent();
            var io = ImGui.GetIO();
            io.AddMousePosEvent(mouse.X, mouse.Y);
            io.AddMouseButtonEvent(0, left);
            io.AddMouseButtonEvent(1, right);
            io.AddKeyEvent(ImGuiKey.LeftCtrl, ctrl);
            io.AddKeyEvent(ImGuiKey.ModCtrl, ctrl);
            io.AddKeyEvent(ImGuiKey.Escape, escape);
            ImGui.NewFrame();
            NodeEditor.GetIO().LooseLinkEnds = LooseEnds;
            NodeEditor.GetIO().EditableLinkPoints = Editable;
            ImGui.SetNextWindowPos(HostPos);
            ImGui.SetNextWindowSize(HostSize);
            ImGui.Begin("host",
                ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings |
                ImGuiWindowFlags.NoBringToFrontOnFocus);
            NodeEditor.BeginNodeEditor();
            for (int id = 1; id <= 3; id++) DrawNode(id);
            for (int link = 1; link <= 2; link++)
            {
                if (Linked[link]) NodeEditor.Link(link, Out(link), In(link + 1), CollectionsMarshal.AsSpan(Points[link]));
            }
            foreach (var loose in LooseLinks)
            {
                NodeEditor.LooseLink(loose.Id, loose.Start, loose.End, CollectionsMarshal.AsSpan(loose.Points));
            }
            if (MiniMap)
            {
                NodeEditor.MiniMap(0.2f, MiniMapLocation.BottomRight);
            }
            NodeEditor.EndNodeEditor();
            Held = NodeEditor.IsLinkHeld(out _);
            Dropped = NodeEditor.IsLinkDropped(out _);
            LeftLoose = NodeEditor.IsLinkLeftLoose(out int leftAt, out Vector2 leftEnd);
            bool created = NodeEditor.IsLinkCreated(out int createdStart, out int createdEnd);
            bool destroyed = NodeEditor.IsLinkDestroyed(out int destroyedId);
            LinkHovered = NodeEditor.IsLinkHovered(out HoveredLink);
            PlugHovered = NodeEditor.IsLooseEndHovered(out PlugLink);
            PointHovered = NodeEditor.IsLinkPointHovered(out PointLink, out PointIndex);
            NodeHovered = NodeEditor.IsNodeHovered(out _);

            // The app makes the edits to its copies, in order.
            foreach (LinkPointEdit edit in NodeEditor.GetLinkPointEdits())
            {
                AllEdits.Add(edit);
                List<Vector2> points;
                if (edit.LinkId is 1 or 2)
                {
                    points = Points[edit.LinkId];
                }
                else
                {
                    Loose loose = Find(edit.LinkId);
                    if (edit.Kind == LinkPointEditKind.EndMoved)
                    {
                        loose.End = edit.Position;
                        continue;
                    }
                    points = loose.Points;
                }
                switch (edit.Kind)
                {
                    case LinkPointEditKind.Added: points.Insert(edit.Index, edit.Position); break;
                    case LinkPointEditKind.Moved: points[edit.Index] = edit.Position; break;
                    case LinkPointEditKind.Removed: points.RemoveAt(edit.Index); break;
                }
            }
            if (destroyed)
            {
                DestroyedCount++;
                LastDestroyed = destroyedId;
                if (destroyedId is 1 or 2)
                {
                    Linked[destroyedId] = false;
                    _detached = destroyedId;
                }
                else
                {
                    _carried = Find(destroyedId);
                    LooseLinks.Remove(_carried);
                }
            }
            if (created)
            {
                CreatedCount++;
                (LastCreatedStart, LastCreatedEnd) = (createdStart, createdEnd);
                LetGo();
            }
            if (Dropped)
            {
                DroppedCount++;
                LetGo();
            }
            if (LeftLoose)
            {
                LeftLooseCount++;
                (LastLeftAt, LastLeftEnd) = (leftAt, leftEnd);
                Loose loose = _carried ?? (_spare.Count > 0 ? _spare.Pop() : new Loose { Id = _nextId++ });
                if (_carried is null)
                {
                    loose.Points.Clear();
                    if (_detached >= 0) loose.Points.AddRange(Points[_detached]);
                }
                loose.Start = leftAt;
                loose.End = leftEnd;
                LooseLinks.Add(loose);
                _carried = null;
                _detached = -1;
            }
            ImGui.End();
            ImGui.Render();
            for (int id = 1; id <= 3; id++)
            {
                _pos[id] = NodeEditor.GetNodeScreenSpacePos(id);
                _size[id] = NodeEditor.GetNodeDimensions(id);
                _grid[id] = NodeEditor.GetNodeGridSpacePos(id);
            }
            _offset = _pos[1] - _grid[1];
            if (!Capture) return;
            Vertices.Clear();
            var data = ImGui.GetDrawData();
            for (int l = 0; l < data.CmdListsCount; l++)
            {
                ImDrawListPtr list = data.CmdLists[l];
                for (int v = 0; v < list.VtxBuffer.Size; v++)
                {
                    var vert = list.VtxBuffer[v];
                    Vertices.Add((vert.Pos, vert.Col));
                }
            }
        }

        private Loose Find(int id)
        {
            foreach (var loose in LooseLinks)
            {
                if (loose.Id == id) return loose;
            }
            throw new InvalidOperationException($"no loose link {id}");
        }

        /// <summary>A link made or dropped: one picked up is gone.</summary>
        private void LetGo()
        {
            if (_carried is not null) _spare.Push(_carried);
            _carried = null;
            _detached = -1;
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
