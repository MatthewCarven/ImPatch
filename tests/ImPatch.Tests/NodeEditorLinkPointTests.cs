using System.Numerics;
using System.Runtime.InteropServices;
using ImPatch;
using Hexa.NET.ImGui;

namespace ImPatch.Tests;

/// <summary>
/// Bend points on links (plan step W4, editor-design §8), headless, frame by
/// frame. The bench is the app: it keeps each link's points in grid space,
/// passes them with <see cref="NodeEditor.Link(int, int, int, ReadOnlySpan{Vector2})"/>
/// and makes the edits <see cref="NodeEditor.GetLinkPointEdits"/> reports, as
/// the editor does. Three nodes in a row, each with an input pin, a button,
/// an empty area and an output pin; link 1 joins node 1's output to node 2's
/// input and link 2 node 2's to node 3's, each when submitted. Points are put
/// below the nodes, on empty canvas, so the curve bends well away from where a
/// link with no points runs.
/// </summary>
[Collection(ImGuiContextCollection.Name)]
public sealed class NodeEditorLinkPointTests
{
    /// <summary>Where the mouse waits: on the display, off the host
    /// window.</summary>
    private static readonly Vector2 Rest = new(795, 595);

    /// <summary>The link colours, unlike anything else drawn.</summary>
    private const uint LinkColour = 0xFF20C0A0, HoveredColour = 0xFFC02040, SelectedColour = 0xFF4060E0;

    private const uint MiniMapLinkColour = 0xFF10E0E0;

    private static int In(int node) => node * 10;

    private static int Out(int node) => node * 10 + 2;

    private static float Distance(Vector2 a, Vector2 b) => Vector2.Distance(a, b);

    // ----- the curve -----

    /// <summary>A link with two knots, its pins, is one piece: imnodes' own
    /// curve, whichever way it runs.</summary>
    [Theory]
    [InlineData(100, 100, 300, 180)]
    [InlineData(300, 180, 100, 100)]
    [InlineData(50, 400, 52, 60)]
    public void TwoKnotsMakeImnodesCurve(float ax, float ay, float bx, float by)
    {
        Vector2 a = new(ax, ay), b = new(bx, by);
        var piece = NodeEditor.GetLinkPiece([a, b], 0, 0.1f);
        var imnodes = NodeEditor.GetCubicBezier(a, b, AttributeType.Output, 0.1f);
        Assert.Equal((imnodes.P0, imnodes.P1, imnodes.P2, imnodes.P3, imnodes.NumSegments),
            (piece.P0, piece.P1, piece.P2, piece.P3, piece.NumSegments));
    }

    /// <summary>
    /// Through bend points the pieces meet smoothly: each leaves a point the
    /// way the one before arrived. The curve is level at the pins, and each
    /// piece's handles are a quarter of its straight length, as imnodes'.
    /// </summary>
    [Fact]
    public void ThePiecesMeetSmoothlyAndAreLevelAtThePins()
    {
        Vector2[] knots = [new(100, 100), new(160, 300), new(400, 250), new(300, 80)];
        var pieces = new NodeEditor.CubicBezier[3];
        for (int i = 0; i < 3; i++)
        {
            pieces[i] = NodeEditor.GetLinkPiece(knots, i, 0.1f);
            Assert.Equal(knots[i], pieces[i].P0);
            Assert.Equal(knots[i + 1], pieces[i].P3);
            float quarter = 0.25f * Distance(knots[i], knots[i + 1]);
            Assert.Equal(quarter, Distance(pieces[i].P0, pieces[i].P1), 3);
            Assert.Equal(quarter, Distance(pieces[i].P3, pieces[i].P2), 3);
        }

        Assert.Equal(0f, pieces[0].P1.Y - pieces[0].P0.Y);
        Assert.True(pieces[0].P1.X > pieces[0].P0.X);
        Assert.Equal(0f, pieces[2].P3.Y - pieces[2].P2.Y);
        Assert.True(pieces[2].P3.X > pieces[2].P2.X);

        for (int i = 0; i < 2; i++)
        {
            Vector2 arriving = Vector2.Normalize(pieces[i].P3 - pieces[i].P2);
            Vector2 leaving = Vector2.Normalize(pieces[i + 1].P1 - pieces[i + 1].P0);
            Assert.Equal(1f, Vector2.Dot(arriving, leaving), 4);
        }

        // At a point the curve runs halfway between the directions to the
        // knots either side.
        Vector2 expected = Vector2.Normalize(
            Vector2.Normalize(knots[1] - knots[0]) + Vector2.Normalize(knots[2] - knots[1]));
        Assert.Equal(1f, Vector2.Dot(expected, Vector2.Normalize(pieces[1].P1 - pieces[1].P0)), 4);
    }

    /// <summary>Where a link doubles back on itself at a point, the curve
    /// runs through the point along the line between its neighbours; where
    /// those coincide too, level.</summary>
    [Fact]
    public void ALinkThatDoublesBackRunsAlongItsNeighboursLine()
    {
        Assert.Equal(new Vector2(1, 0), NodeEditor.KnotTangent(new(0, 0), new(10, 0), new(5, 0)));
        Assert.Equal(new Vector2(0, -1), NodeEditor.KnotTangent(new(0, 10), new(0, 20), new(0, 4)));
        Assert.Equal(new Vector2(1, 0), NodeEditor.KnotTangent(new(3, 7), new(10, 7), new(3, 7)));
        Vector2 bend = NodeEditor.KnotTangent(new(0, 0), new(10, 0), new(10, 10));
        Assert.Equal(MathF.Sqrt(0.5f), bend.X, 5);
        Assert.Equal(MathF.Sqrt(0.5f), bend.Y, 5);
    }

    // ----- drawing -----

    /// <summary>
    /// A link with no points draws exactly as before, hovered, selected or
    /// neither, whichever overload submits it and whether or not points are
    /// editable.
    /// </summary>
    [Fact]
    public void ALinkWithNoPointsDrawsAsBefore()
    {
        using var bench = new Bench(editable: false);
        bench.Linked[1] = true;
        bench.Settle();
        bench.Capture = true;
        Vector2 middle = bench.Middle(1);

        List<(Vector2, uint)> Frame(Vector2 mouse, bool oldOverload, bool editable)
        {
            bench.OldOverload = oldOverload;
            bench.Editable = editable;
            bench.Frame(mouse);
            bench.Frame(mouse);
            return [.. bench.Vertices];
        }

        foreach (Vector2 mouse in new[] { Rest, middle })
        {
            var before = Frame(mouse, oldOverload: true, editable: false);
            Assert.Equal(before, Frame(mouse, oldOverload: false, editable: false));
            Assert.Equal(before, Frame(mouse, oldOverload: false, editable: true));
        }

        bench.Click(middle);
        Assert.True(bench.LinkSelected(1));
        var selected = Frame(Rest, oldOverload: true, editable: false);
        Assert.Equal(selected, Frame(Rest, oldOverload: false, editable: true));
    }

    [Fact]
    public void TheCurvePassesThroughItsPoints()
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Settle();
        bench.Capture = true;
        Vector2 low = bench.ScreenAt(bench.Middle(1).X, 400);
        bench.Frame(Rest);
        Assert.True(bench.NearestDrawn(LinkColour, low) > 100, "a link with no points runs nowhere near");

        bench.Points[1].Add(bench.ToGrid(low));
        bench.Frame(Rest);
        Assert.True(bench.NearestDrawn(LinkColour, low) < 3.5f);
        var (_, _, maxY) = bench.Drawn(LinkColour);
        Assert.InRange(maxY, low.Y + 1f, low.Y + 5f);

        // Through two points, in order.
        Vector2 right = bench.ScreenAt(bench.Middle(1).X + 50, 330);
        bench.Points[1].Add(bench.ToGrid(right));
        bench.Frame(Rest);
        Assert.True(bench.NearestDrawn(LinkColour, low) < 3.5f);
        Assert.True(bench.NearestDrawn(LinkColour, right) < 3.5f);
    }

    /// <summary>
    /// <see cref="NodeEditor.GetLinkCurvePoint"/>, the public way to find a
    /// point on a link (plan step W10), is the curve the library draws: each
    /// piece from its knot to the next, the same points as the pieces the
    /// library builds, drooped by a slack as they are; a drawn link runs
    /// through them and the mouse there hovers it. Bad knots or pieces throw.
    /// </summary>
    [Fact]
    public void GetLinkCurvePointIsTheDrawnCurve()
    {
        Vector2[] knots = [new(100, 100), new(160, 300), new(400, 250), new(300, 80)];
        for (int piece = 0; piece < 3; piece++)
        {
            Assert.Equal(knots[piece], NodeEditor.GetLinkCurvePoint(knots, piece, 0f));
            Assert.Equal(knots[piece + 1], NodeEditor.GetLinkCurvePoint(knots, piece, 1f));
            var still = NodeEditor.GetLinkPiece(knots, piece, 0.1f);
            var hanging = NodeEditor.GetLinkPiece(knots, piece, 0.1f, new Vector2(1, 0), 0.3f);
            foreach (float t in new[] { 0.25f, 0.5f, 0.8f })
            {
                Assert.Equal(NodeEditor.EvalCubicBezier(t, still.P0, still.P1, still.P2, still.P3),
                    NodeEditor.GetLinkCurvePoint(knots, piece, t));
                Assert.Equal(NodeEditor.EvalCurve(hanging, t), NodeEditor.GetLinkCurvePoint(knots, piece, t, 0.3f));
            }
        }
        Assert.True(NodeEditor.GetLinkCurvePoint(knots, 1, 0.5f, 0.3f).Y > NodeEditor.GetLinkCurvePoint(knots, 1, 0.5f).Y + 10,
            "a slack droops it");
        Assert.Throws<ArgumentException>(() => NodeEditor.GetLinkCurvePoint([new(0, 0)], 0, 0.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => NodeEditor.GetLinkCurvePoint(knots, -1, 0.5f));
        Assert.Throws<ArgumentOutOfRangeException>(() => NodeEditor.GetLinkCurvePoint(knots, 3, 0.5f));

        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Points[1].Add(bench.ToGrid(bench.ScreenAt(bench.Middle(1).X, 400)));
        bench.Settle();
        bench.Capture = true;
        bench.Frame(Rest);
        Vector2[] drawn = bench.Knots(1);
        for (int piece = 0; piece < 2; piece++)
        {
            // ImGui draws each piece as a polyline joined at t = i / n, its
            // outer vertices there half the 3 px line plus a 1 px fringe
            // across from the curve (a little more where the joint turns);
            // 6 px across, no vertex comes that near.
            int n = NodeEditor.GetLinkPiece(drawn, piece, 0.1f).NumSegments;
            Assert.True(n >= 8, $"piece {piece} has {n} segments");
            foreach (int i in new[] { 1, n / 3, n / 2, n - 1 })
            {
                float t = i / (float)n;
                Vector2 at = NodeEditor.GetLinkCurvePoint(drawn, piece, t);
                Vector2 along = Vector2.Normalize(
                    NodeEditor.GetLinkCurvePoint(drawn, piece, t + 0.01f) - NodeEditor.GetLinkCurvePoint(drawn, piece, t - 0.01f));
                Vector2 off = at + 6f * new Vector2(-along.Y, along.X);
                Assert.True(bench.NearestDrawn(LinkColour, at) < 3f, $"piece {piece} at {t}: {bench.NearestDrawn(LinkColour, at)}");
                Assert.True(bench.NearestDrawn(LinkColour, off) > 3f, $"piece {piece} at {t}, 6 px off: {bench.NearestDrawn(LinkColour, off)}");
            }
        }
        bench.Frame(NodeEditor.GetLinkCurvePoint(drawn, 1, 0.5f));
        Assert.True(bench.LinkHovered);
        Assert.Equal(1, bench.HoveredLink);
    }

    /// <summary>
    /// With points editable a link's points are drawn while it is hovered or
    /// selected, the hovered point larger; otherwise only its curve is. With
    /// points not editable, never.
    /// </summary>
    [Fact]
    public void PointsShowWhileTheLinkIsHoveredOrSelected()
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Settle();
        Vector2 low = bench.ScreenAt(bench.Middle(1).X, 400);
        bench.Points[1].Add(bench.ToGrid(low));
        bench.Settle();
        bench.Capture = true;
        Vector2 along = bench.Tangent(1, 0);
        Vector2 onPiece = bench.PieceAt(1, 0, 0.5f);
        Assert.True(Distance(onPiece, low) > 12);

        float Spread(Vector2 mouse, uint colour, bool editable)
        {
            bench.Editable = editable;
            bench.Frame(mouse);
            bench.Frame(mouse);
            return bench.SpreadAcross(colour, low, along, within: 7f);
        }

        // Away: the curve alone, whether or not points are editable.
        Assert.InRange(Spread(Rest, LinkColour, editable: true), 1f, 3.9f);
        Assert.Equal(bench.Drawn(LinkColour).Count, CountWith(editable: false));

        // Hovered along its curve: the point, at its radius.
        Assert.InRange(Spread(onPiece, HoveredColour, editable: false), 1f, 3.9f);
        Assert.InRange(Spread(onPiece, HoveredColour, editable: true), 4.1f, 5.4f);

        // Hovered at the point: larger.
        Assert.InRange(Spread(low, HoveredColour, editable: true), 5.6f, 7f);
        Assert.InRange(Spread(low, HoveredColour, editable: false), 1f, 3.9f);

        // Selected, the mouse away.
        bench.Editable = true;
        bench.Click(onPiece);
        Assert.True(bench.LinkSelected(1));
        Assert.InRange(Spread(Rest, SelectedColour, editable: true), 4.1f, 5.4f);
        Assert.InRange(Spread(Rest, SelectedColour, editable: false), 1f, 3.9f);

        int CountWith(bool editable)
        {
            bench.Editable = editable;
            bench.Frame(Rest);
            bench.Editable = true;
            return bench.Drawn(LinkColour).Count;
        }
    }

    /// <summary>The minimap draws a link through its points (the points
    /// themselves not), and counts them in what it shows.</summary>
    [Fact]
    public void TheMiniMapBendsThroughThePointsAndShowsThem()
    {
        using var bench = new Bench();
        bench.MiniMap = true;
        bench.Linked[1] = true;
        bench.Settle();
        float scaling = bench.MiniMapScaling();

        Vector2 far = bench.ScreenAt(bench.Middle(1).X + 900, 300);
        bench.Points[1].Add(bench.ToGrid(far));
        bench.Capture = true;
        bench.Frame(Rest);
        bench.Frame(Rest);
        Assert.True(bench.MiniMapScaling() < scaling * 0.8f, "the far point is not in the minimap's content");
        Assert.True(bench.NearestDrawn(MiniMapLinkColour, bench.MiniMapSpace(far)) < 2.5f);
    }

    // ----- hovering -----

    [Fact]
    public void TheMouseNearAnyPieceHoversTheLinkAndNotWhereItNoLongerRuns()
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Settle();
        Vector2 middle = bench.Middle(1);
        bench.Frame(middle);
        Assert.True(bench.LinkHovered);

        bench.Points[1].Add(bench.ToGrid(bench.ScreenAt(middle.X, 400)));
        bench.Settle();
        bench.Frame(middle);
        Assert.False(bench.LinkHovered);

        foreach (Vector2 at in new[] { bench.PieceAt(1, 0, 0.5f), bench.PieceAt(1, 1, 0.5f), bench.PieceAt(1, 1, 0.8f) })
        {
            bench.Frame(at + new Vector2(0, 4));
            Assert.True(bench.LinkHovered);
            Assert.Equal(1, bench.HoveredLink);
            Assert.False(bench.PointHovered);
        }
    }

    [Fact]
    public void TheMouseOnAPointHoversItAndItsLink()
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Linked[2] = true;
        bench.Settle();
        Vector2 a = bench.ScreenAt(bench.Middle(1).X, 380), b = bench.ScreenAt(bench.Middle(2).X, 420);
        bench.Points[1].Add(bench.ToGrid(a));
        bench.Points[2].Add(bench.ToGrid(bench.ScreenAt(b.X - 60, 360)));
        bench.Points[2].Add(bench.ToGrid(b));
        bench.Settle();

        bench.Frame(a + new Vector2(5, -5));
        Assert.True(bench.PointHovered);
        Assert.Equal((1, 0), (bench.PointLink, bench.PointIndex));
        Assert.True(bench.LinkHovered);
        Assert.Equal(1, bench.HoveredLink);

        bench.Frame(b + new Vector2(-6, 0));
        Assert.Equal((true, 2, 1), (bench.PointHovered, bench.PointLink, bench.PointIndex));
        Assert.Equal(2, bench.HoveredLink);

        // Beyond the hover radius, off the curve: nothing.
        bench.Frame(b + new Vector2(0, 30));
        Assert.False(bench.PointHovered);
        Assert.False(bench.LinkHovered);

        // Not editable: the curve is hovered there, but no point.
        bench.Editable = false;
        bench.Frame(a);
        Assert.False(bench.PointHovered);
        Assert.True(bench.LinkHovered);
    }

    /// <summary>Of two points within reach, the nearer takes the
    /// mouse.</summary>
    [Fact]
    public void TheNearerOfTwoPointsTakesTheMouse()
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Settle();
        Vector2 a = bench.ScreenAt(bench.Middle(1).X, 400), b = a + new Vector2(10, 0);
        bench.Points[1].Add(bench.ToGrid(a));
        bench.Points[1].Add(bench.ToGrid(b));
        bench.Settle();
        bench.Frame(a + new Vector2(7, 0));
        Assert.Equal((true, 1), (bench.PointHovered, bench.PointIndex));
        bench.Frame(a + new Vector2(3, 0));
        Assert.Equal((true, 0), (bench.PointHovered, bench.PointIndex));
    }

    /// <summary>A node over a point takes the mouse there, and a pin within
    /// reach takes it before a point.</summary>
    [Fact]
    public void ANodeOrAPinTakesTheMouseBeforeAPoint()
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Settle();
        Vector2 onNode = bench.SpacerCentre(2), byPin = bench.OutPin(3) + new Vector2(-3, 0);
        bench.Points[1].Add(bench.ToGrid(onNode));
        bench.Points[1].Add(bench.ToGrid(byPin));
        bench.Settle();

        bench.Frame(onNode);
        Assert.False(bench.PointHovered);
        Assert.False(bench.LinkHovered);
        Assert.True(bench.NodeHovered);

        bench.Frame(bench.OutPin(3));
        Assert.True(bench.PinHovered);
        Assert.False(bench.PointHovered);
        Assert.False(bench.LinkHovered);
    }

    // ----- adding, dragging and removing -----

    [Fact]
    public void ADoubleClickOnALinkAddsAPointWhereTheCurveRunsAndDragsIt()
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Settle();
        Vector2 middle = bench.Middle(1), at = middle + new Vector2(0, 3);

        // One click selects the link and adds nothing.
        bench.Click(at);
        Assert.True(bench.LinkSelected(1));
        Assert.Empty(bench.Points[1]);

        bench.Frame(at, left: true);
        var added = Assert.Single(bench.Edits);
        Assert.Equal((LinkPointEditKind.Added, 1, 0), (added.Kind, added.LinkId, added.Index));
        Assert.True(Distance(bench.ToScreen(added.Position), middle) < 2.5f, "not added where the curve runs");
        Assert.True(bench.LinkSelected(1));

        // Held, it is dragged.
        foreach (Vector2 by in new Vector2[] { new(0, 20), new(15, 60) })
        {
            bench.Frame(at + by, left: true);
            var moved = Assert.Single(bench.Edits);
            Assert.Equal((LinkPointEditKind.Moved, 1, 0), (moved.Kind, moved.LinkId, moved.Index));
            Assert.Equal(added.Position + by, moved.Position);
        }
        bench.Frame(at + new Vector2(15, 60));
        Assert.Empty(bench.Edits);
        bench.Frame(at + new Vector2(40, 90));
        Assert.Empty(bench.Edits);
        Assert.Equal(new[] {added.Position + new Vector2(15, 60) }, bench.Points[1]);
        Assert.False(bench.Selected(1) || bench.Selected(2));
    }

    /// <summary>A point added to a link that has points goes between the
    /// knots of the piece it lands on.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    public void APointIsAddedBetweenTheKnotsOfItsPiece(int piece, int index)
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Settle();
        Vector2 a = bench.ScreenAt(bench.Middle(1).X - 30, 400), b = bench.ScreenAt(bench.Middle(1).X + 50, 420);
        bench.Points[1].AddRange([bench.ToGrid(a), bench.ToGrid(b)]);
        bench.Settle();
        Vector2 at = bench.PieceAt(1, piece, 0.5f);
        bench.DoubleClick(at);
        Assert.Equal(3, bench.Points[1].Count);
        Assert.True(Distance(bench.ToScreen(bench.Points[1][index]), at) < 2.5f);
        Assert.Equal(bench.ToGrid(a), bench.Points[1][index <= 0 ? 1 : 0]);
        Assert.Equal(bench.ToGrid(b), bench.Points[1][index <= 1 ? 2 : 1]);
    }

    [Fact]
    public void APressOnAPointDragsItByTheMouseAndSelectsTheLink()
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Linked[2] = true;
        bench.Settle();
        Vector2 a = bench.ScreenAt(bench.Middle(1).X, 400);
        Vector2 grid = bench.ToGrid(a);
        bench.Points[1].Add(grid);
        bench.Points[1].Add(bench.ToGrid(a + new Vector2(60, -40)));
        bench.Settle();
        Vector2 node = bench.Pos(2), grab = a + new Vector2(4, 3);

        bench.Frame(grab);
        bench.Frame(grab, left: true);
        Assert.Empty(bench.Edits);
        Assert.True(bench.LinkSelected(1));

        bench.Frame(grab + new Vector2(30, -20), left: true);
        var moved = Assert.Single(bench.Edits);
        Assert.Equal((LinkPointEditKind.Moved, 1, 0, grid + new Vector2(30, -20)),
            (moved.Kind, moved.LinkId, moved.Index, moved.Position));
        bench.Frame(grab + new Vector2(30, -20), left: true);
        Assert.Empty(bench.Edits);
        bench.Frame(grab + new Vector2(-10, 25), left: true);
        bench.Frame(grab + new Vector2(-10, 25));
        bench.Frame(Rest);
        Assert.Empty(bench.Edits);
        Assert.Equal(grid + new Vector2(-10, 25), bench.Points[1][0]);
        Assert.Equal(node, bench.Pos(2));
        Assert.False(bench.Selected(1) || bench.Selected(2) || bench.Selected(3));
        Assert.False(bench.LinkSelected(2));
    }

    [Fact]
    public void ADoubleClickOnAPointRemovesIt()
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Settle();
        Vector2 a = bench.ScreenAt(bench.Middle(1).X, 400), b = a + new Vector2(70, -50);
        bench.Points[1].AddRange([bench.ToGrid(a), bench.ToGrid(b)]);
        bench.Settle();

        bench.Click(b);
        Assert.Equal(2, bench.Points[1].Count);
        bench.Frame(b, left: true);
        var removed = Assert.Single(bench.Edits);
        Assert.Equal((LinkPointEditKind.Removed, 1, 1, bench.ToGrid(b)),
            (removed.Kind, removed.LinkId, removed.Index, removed.Position));
        Assert.Equal(new[] {bench.ToGrid(a) }, bench.Points[1]);
        Assert.True(bench.LinkSelected(1));

        // Nothing more till the button is up: no drag, no box.
        bench.Frame(b + new Vector2(-40, 40), left: true);
        bench.Frame(b + new Vector2(-80, 60), left: true);
        bench.Frame(b + new Vector2(-80, 60));
        Assert.Empty(bench.Edits);
        Assert.Equal(new[] {bench.ToGrid(a) }, bench.Points[1]);
        Assert.True(bench.LinkSelected(1));
    }

    /// <summary>With grid snapping on, a press alone leaves a point where it
    /// is; once the mouse moves, the point snaps to the grid.</summary>
    [Fact]
    public void WithGridSnappingADraggedPointSnapsOnceMoved()
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Settle();
        Vector2 a = bench.ScreenAt(bench.Middle(1).X + 0.5f, 401.3f);
        bench.Points[1].Add(bench.ToGrid(a));
        bench.Settle();
        bench.Snap(true);
        float spacing = NodeEditor.GetStyle().GridSpacing;

        bench.Frame(a);
        bench.Frame(a, left: true);
        bench.Frame(a + new Vector2(1, 1), left: true);
        Assert.Empty(bench.Edits);

        bench.Frame(a + new Vector2(13, 9), left: true);
        var moved = Assert.Single(bench.Edits);
        Assert.Equal(0f, moved.Position.X % spacing);
        Assert.Equal(0f, moved.Position.Y % spacing);
        Assert.True(Distance(moved.Position, bench.ToGrid(a + new Vector2(13, 9))) <= spacing);
        bench.Frame(a + new Vector2(13, 9));
    }

    /// <summary>If the app takes a dragged point away (its link deleted, or
    /// the point), the drag ends and the press does nothing more.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APointTheAppTakesAwayEndsItsDrag(bool wholeLink)
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Settle();
        Vector2 a = bench.ScreenAt(bench.Middle(1).X, 400);
        bench.Points[1].Add(bench.ToGrid(a));
        bench.Settle();
        bench.Frame(a);
        bench.Frame(a, left: true);
        bench.Frame(a + new Vector2(10, 0), left: true);
        Assert.Single(bench.Edits);

        bench.Points[1].Clear();
        if (wholeLink) bench.Linked[1] = false;
        bench.Frame(a + new Vector2(20, 0), left: true);
        Assert.Empty(bench.Edits);
        bench.Frame(a + new Vector2(30, 30), left: true);
        bench.Frame(a + new Vector2(30, 30));
        Assert.Empty(bench.Edits);
        Assert.Empty(bench.Points[1]);
        Assert.False(bench.Selected(1) || bench.Selected(2));
    }

    /// <summary>With points not editable, imnodes' default, a double-click
    /// on a link selects it, a press where a point is selects its link, and
    /// a node drag carries no points: nothing reports an edit.</summary>
    [Fact]
    public void WithPointsNotEditableNothingEditsThem()
    {
        using var bench = new Bench(editable: false);
        bench.Linked[1] = true;
        bench.Settle();
        bench.DoubleClick(bench.Middle(1));
        Assert.True(bench.LinkSelected(1));
        Assert.Empty(bench.Points[1]);

        Vector2 a = bench.ScreenAt(bench.Middle(1).X, 400);
        bench.Points[1].Add(bench.ToGrid(a));
        bench.Settle();
        bench.Frame(a);
        bench.Frame(a, left: true);
        bench.Frame(a + new Vector2(20, 20), left: true);
        bench.Frame(a + new Vector2(20, 20));
        Assert.Equal(new[] {bench.ToGrid(a) }, bench.Points[1]);
        Assert.True(bench.LinkSelected(1));

        bench.Select(1, 2);
        bench.Drag(bench.SpacerCentre(2), new Vector2(30, 20));
        Assert.Equal(new[] {bench.ToGrid(a) }, bench.Points[1]);
        Assert.Equal(0, bench.EditsSeen);
    }

    // ----- group moves -----

    /// <summary>
    /// A node drag carries the points of every link whose two nodes it moves,
    /// by as far as they go; a link with a node left behind keeps its points
    /// where they are.
    /// </summary>
    [Fact]
    public void ANodeDragCarriesThePointsOfLinksWhoseTwoNodesItMoves()
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Linked[2] = true;
        bench.Settle();
        Vector2 p1 = bench.ToGrid(bench.ScreenAt(bench.Middle(1).X, 400));
        Vector2 q1 = bench.ToGrid(bench.ScreenAt(bench.Middle(1).X + 40, 350));
        Vector2 p2 = bench.ToGrid(bench.ScreenAt(bench.Middle(2).X, 420));
        bench.Points[1].AddRange([p1, q1]);
        bench.Points[2].Add(p2);
        bench.Settle();
        Vector2 node1 = bench.GridPos(1), node2 = bench.GridPos(2);

        bench.Select(1, 2);
        Vector2 grab = bench.SpacerCentre(2);
        bench.Frame(grab);
        bench.Frame(grab, left: true);
        foreach (Vector2 by in new Vector2[] { new(10, 5), new(25, -10), new(40, 30) })
        {
            bench.Frame(grab + by, left: true);
            Vector2 moved = bench.GridPos(2) - node2;
            Assert.Equal(bench.GridPos(1) - node1, moved);
            Assert.Equal(p1 + moved, bench.Points[1][0]);
            Assert.Equal(q1 + moved, bench.Points[1][1]);
            Assert.Equal(p2, bench.Points[2][0]);
        }
        bench.Frame(grab + new Vector2(40, 30));
        Assert.Equal(new Vector2(40, 30), bench.GridPos(2) - node2);

        // One node dragged alone: its links keep their points.
        Vector2 before1 = bench.Points[1][0];
        bench.Click(Rest - new Vector2(30, 30));
        bench.Drag(bench.SpacerCentre(1), new Vector2(-20, 15));
        Assert.True(bench.Selected(1));
        Assert.False(bench.Selected(2));
        Assert.Equal(before1, bench.Points[1][0]);
        Assert.Equal(p2, bench.Points[2][0]);
    }

    // ----- box selection -----

    [Fact]
    public void ABoxSelectsALinkByAnyPieceAndNotWhereItNoLongerRuns()
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Settle();
        Vector2 middle = bench.Middle(1);
        bench.Points[1].Add(bench.ToGrid(bench.ScreenAt(middle.X, 400)));
        bench.Settle();

        // Where a link with no points would run: not selected.
        bench.Box(middle + new Vector2(-14, -14), middle + new Vector2(14, 14));
        Assert.False(bench.LinkSelected(1));

        // Across a piece, between its knots.
        Vector2 on = bench.PieceAt(1, 0, 0.5f);
        bench.Box(on + new Vector2(-40, -3), on + new Vector2(40, 3));
        Assert.True(bench.LinkSelected(1));
        bench.Click(Rest - new Vector2(30, 30));
        Assert.False(bench.LinkSelected(1));

        // Around the point alone.
        Vector2 point = bench.ToScreen(bench.Points[1][0]);
        bench.Box(point + new Vector2(60, 40), point + new Vector2(-6, -6));
        Assert.True(bench.LinkSelected(1));
    }

    // ----- detaching, held links, the modifier -----

    /// <summary>
    /// A link detached keeps its points on the wire dragged from it, which
    /// passes through them to the mouse until it is let go of; a link
    /// begun from a pin afterwards has none.
    /// </summary>
    [Fact]
    public void ADetachedLinksWireKeepsItsPoints()
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Settle();
        Vector2 a = bench.ScreenAt(bench.Middle(1).X, 400);
        bench.Points[1].Add(bench.ToGrid(a));
        bench.Settle();
        bench.Capture = true;

        Vector2 nearEnd = bench.PieceAt(1, 1, 0.9f);
        bench.Frame(nearEnd, ctrl: true);
        bench.Frame(nearEnd, left: true, ctrl: true);
        Assert.True(bench.Destroyed);
        Assert.Empty(bench.Edits);
        bench.Linked[1] = false;
        bench.Points[1].Clear();

        foreach (Vector2 mouse in new[] { bench.ScreenAt(420, 470), bench.ScreenAt(600, 300) })
        {
            bench.Frame(mouse, left: true);
            Assert.True(bench.NearestDrawn(LinkColour, a) < 3.5f, "the dragged wire does not pass through the point");
            Assert.True(bench.NearestDrawn(LinkColour, mouse) < 3.5f);
        }
        bench.Frame(bench.ScreenAt(600, 300));
        Assert.True(bench.Dropped);

        Vector2 pin = bench.OutPin(1);
        bench.Frame(pin);
        bench.Frame(pin, left: true);
        bench.Frame(bench.ScreenAt(600, 300), left: true);
        Assert.True(bench.NearestDrawn(LinkColour, a) > 50);
        bench.Frame(bench.ScreenAt(600, 300));
    }

    /// <summary>A press on a point with the detach modifier held detaches the
    /// link, as on its curve, and edits no point.</summary>
    [Fact]
    public void APressOnAPointWithTheModifierDetachesTheLink()
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Settle();
        Vector2 a = bench.ScreenAt(bench.Middle(1).X, 400);
        bench.Points[1].Add(bench.ToGrid(a));
        bench.Settle();
        bench.Frame(a, ctrl: true);
        Assert.True(bench.PointHovered);
        bench.Frame(a, left: true, ctrl: true);
        Assert.True(bench.Destroyed);
        bench.Frame(a + new Vector2(20, 0), left: true, ctrl: true);
        Assert.Empty(bench.Edits);
        bench.Frame(a + new Vector2(20, 0));
        Assert.True(bench.Dropped);
        Assert.Equal(0, bench.EditsSeen);
    }

    /// <summary>With a link held (plan step W3), a press on another link's
    /// point lets the held link go and does nothing else: no drag, no
    /// selection, no removal on a second press.</summary>
    [Fact]
    public void APressOnAPointWithALinkHeldLetsItGoAndLeavesThePoint()
    {
        using var bench = new Bench(hold: true);
        bench.Linked[2] = true;
        bench.Settle();
        Vector2 a = bench.ScreenAt(bench.Middle(2).X, 420);
        bench.Points[2].Add(bench.ToGrid(a));
        bench.Settle();

        bench.Click(bench.OutPin(1));
        Assert.True(bench.Held);
        bench.Frame(a);
        Assert.True(bench.PointHovered);
        bench.Frame(a, left: true);
        Assert.True(bench.Dropped);
        Assert.False(bench.Held);
        bench.Frame(a + new Vector2(20, 20), left: true);
        bench.Frame(a + new Vector2(20, 20));
        bench.Frame(a);
        Assert.Equal(0, bench.EditsSeen);
        Assert.False(bench.LinkSelected(2));
        Assert.Equal(new[] {bench.ToGrid(a) }, bench.Points[2]);
    }

    /// <summary>A point dragged off the canvas pans the view, as a node does,
    /// and goes on following the mouse.</summary>
    [Fact]
    public void APointDraggedOffTheCanvasPansTheView()
    {
        using var bench = new Bench();
        bench.Linked[1] = true;
        bench.Settle();
        Vector2 a = bench.ScreenAt(bench.Middle(1).X, 400);
        bench.Points[1].Add(bench.ToGrid(a));
        bench.Settle();
        Vector2 panning = bench.Panning();

        bench.Frame(a);
        bench.Frame(a, left: true);
        Vector2 outside = new(790, 400);
        bench.Frame(outside, left: true);
        bench.Frame(outside, left: true);
        Assert.NotEqual(panning, bench.Panning());
        Vector2 point = bench.Points[1][0];
        bench.Frame(outside, left: true);
        Assert.Single(bench.Edits);
        Assert.NotEqual(point, bench.Points[1][0]);
        bench.Frame(outside);
    }

    // ----- allocation -----

    /// <summary>Warm frames allocate nothing (the plan's rule for the
    /// library) adding, dragging and removing points, moving nodes that
    /// carry them, box selecting and detaching links with points, the
    /// minimap shown.</summary>
    [Fact]
    public void WarmFramesAllocateNothing()
    {
        using var bench = new Bench();
        bench.MiniMap = true;
        bench.Linked[1] = true;
        bench.Linked[2] = true;
        bench.Settle();
        Vector2 a = bench.ScreenAt(bench.Middle(1).X, 400);
        bench.Points[1].Add(bench.ToGrid(a));
        bench.Points[2].Add(bench.ToGrid(bench.ScreenAt(bench.Middle(2).X, 420)));
        bench.Settle();
        Vector2 on = bench.PieceAt(1, 1, 0.5f), spacer = bench.SpacerCentre(2), empty = bench.ScreenAt(450, 480);

        var frames = new List<(Vector2 Mouse, bool Left, bool Ctrl, Action? Before)>();
        void Add(Vector2 mouse, bool left = false, bool ctrl = false, Action? before = null) =>
            frames.Add((mouse, left, ctrl, before));
        void Idle(Vector2 at)
        {
            for (int i = 0; i < 24; i++) Add(at);
        }

        // Hover and drag the point there and back.
        Idle(a);
        Add(a, left: true);
        Add(a + new Vector2(20, 10), left: true);
        Add(a, left: true);
        Add(a);
        // Add a point by a double-click, then remove it the same way.
        Idle(on);
        Add(on, left: true);
        Add(on);
        Add(on, left: true);
        Add(on);
        Idle(on);
        Add(on, left: true);
        Add(on);
        Add(on, left: true);
        Add(on);
        // Move nodes 1 and 2, with link 1's point, there and back.
        Idle(spacer);
        Add(spacer, before: () => bench.Select(1, 2));
        Add(spacer, left: true);
        Add(spacer + new Vector2(30, 20), left: true);
        Add(spacer, left: true);
        Add(spacer);
        // Box over the point.
        Add(empty);
        Add(empty, left: true);
        Add(a - new Vector2(10, 10), left: true);
        Add(a - new Vector2(10, 10));
        // Detach link 1 through its point and let it go.
        Idle(on);
        Add(on, ctrl: true);
        Add(on, left: true, ctrl: true);
        Add(empty, left: true);
        Add(empty);
        Add(Rest);

        long warm = 0;
        for (int pass = 0; pass < 5; pass++)
        {
            foreach (var f in frames)
            {
                f.Before?.Invoke();
                long before = GC.GetAllocatedBytesForCurrentThread();
                bench.Frame(f.Mouse, f.Left, ctrl: f.Ctrl);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (pass >= 3)
                {
                    warm += bytes;
                }
            }
        }
        Assert.True(bench.EditsSeen > 0);
        Assert.Equal(0, warm);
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
        private readonly List<LinkPointEdit> _edits = [];
        private Vector2 _offset;

        /// <summary>Links 1 and 2, each submitted or not.</summary>
        public readonly bool[] Linked = new bool[3];

        /// <summary>Each link's points, grid space, from the output end: the
        /// app's copy, which <see cref="Frame"/> passes and edits.</summary>
        public readonly List<Vector2>[] Points = [[], [], []];

        /// <summary>The last frame's edits, as reported.</summary>
        public List<LinkPointEdit> Edits => _edits;

        /// <summary>How many edits every frame so far reported.</summary>
        public int EditsSeen;

        public bool MiniMap;

        /// <summary>Whether points are editable (<see cref="ImPatchIO.EditableLinkPoints"/>).</summary>
        public bool Editable;

        /// <summary>Whether links go in through imnodes' three-argument
        /// <see cref="NodeEditor.Link(int, int, int)"/>, with no points.</summary>
        public bool OldOverload;

        /// <summary>Whether <see cref="Frame"/> keeps the frame's vertices.</summary>
        public bool Capture;

        public readonly List<(Vector2 Pos, uint Col)> Vertices = [];

        /// <summary>The queries, after the last frame's editor ended.</summary>
        public bool Held, Dropped, Destroyed, LinkHovered, PointHovered, NodeHovered, PinHovered;

        public int HoveredLink, PointLink, PointIndex;

        public Bench(bool editable = true, bool hold = false)
        {
            _gui = HeadlessImGui.Create(new Vector2(800, 600));
            ImGui.GetIO().ConfigInputTrickleEventQueue = false;
            _nodes = NodeEditor.CreateContext();
            NodeEditor.SetCurrentContext(_nodes);
            _editor = NodeEditor.EditorContextCreate();
            NodeEditor.EditorContextSet(_editor);
            NodeEditor.GetIO().HoldLinksOnClick = hold;
            NodeEditor.GetIO().LinkDetachWithModifierClick = ModifierKey.Ctrl;
            Editable = editable;
            ImPatchStyle style = NodeEditor.GetStyle();
            style.Colors[(int)ImPatchCol.Link] = LinkColour;
            style.Colors[(int)ImPatchCol.LinkHovered] = HoveredColour;
            style.Colors[(int)ImPatchCol.LinkSelected] = SelectedColour;
            style.Colors[(int)ImPatchCol.MiniMapLink] = MiniMapLinkColour;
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

        /// <summary>A double-click: after ImGui's double-click time has
        /// passed since any press, two clicks, the second press held for
        /// a frame.</summary>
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

        /// <summary>A box selection from <paramref name="from"/> to
        /// <paramref name="to"/>, begun on empty canvas.</summary>
        public void Box(Vector2 from, Vector2 to)
        {
            Frame(from);
            Assert.False(LinkHovered || NodeHovered || PinHovered, "the box begins on something");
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

        public Vector2 Pos(int id) => _pos[id];

        public Vector2 GridPos(int id) => _grid[id];

        public Vector2 ToScreen(Vector2 grid) => grid + _offset;

        public Vector2 ToGrid(Vector2 screen) => screen - _offset;

        /// <summary>A place on the screen, given as screen coordinates.</summary>
        public Vector2 ScreenAt(float x, float y) => new(x, y);

        public Vector2 OutPin(int id) => new(_pos[id].X + _size[id].X, (_outMin[id].Y + _outMax[id].Y) * 0.5f);

        public Vector2 InPin(int id) => new(_pos[id].X, (_inMin[id].Y + _inMax[id].Y) * 0.5f);

        public Vector2 SpacerCentre(int id) => (_spacerMin[id] + _spacerMax[id]) * 0.5f;

        /// <summary>Halfway along link <paramref name="link"/> with no points,
        /// from node <paramref name="link"/>'s output to the next node's
        /// input.</summary>
        public Vector2 Middle(int link) => (OutPin(link) + InPin(link + 1)) * 0.5f;

        public Vector2[] Knots(int link)
        {
            var knots = new Vector2[Points[link].Count + 2];
            knots[0] = OutPin(link);
            for (int i = 0; i < Points[link].Count; i++) knots[i + 1] = ToScreen(Points[link][i]);
            knots[^1] = InPin(link + 1);
            return knots;
        }

        /// <summary>The screen point at <paramref name="t"/> along piece
        /// <paramref name="piece"/> of the link's curve.</summary>
        public Vector2 PieceAt(int link, int piece, float t)
        {
            var c = NodeEditor.GetLinkPiece(Knots(link), piece, 0.1f);
            return NodeEditor.EvalCubicBezier(t, c.P0, c.P1, c.P2, c.P3);
        }

        /// <summary>The way the curve runs through the link's point
        /// <paramref name="point"/>.</summary>
        public Vector2 Tangent(int link, int point)
        {
            Vector2[] knots = Knots(link);
            return NodeEditor.KnotTangent(knots[point], knots[point + 1], knots[point + 2]);
        }

        public Vector2 Panning()
        {
            MakeCurrent();
            return NodeEditor.EditorContextGetPanning();
        }

        public float MiniMapScaling() => _editor.MiniMapScaling;

        public Vector2 MiniMapSpace(Vector2 screen)
        {
            MakeCurrent();
            return NodeEditor.ScreenSpaceToMiniMapSpace(_editor, screen);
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
            foreach (var (pos, col) in Vertices)
            {
                if (!Same(col, colour)) continue;
                count++;
                maxX = MathF.Max(maxX, pos.X);
                maxY = MathF.Max(maxY, pos.Y);
            }
            return (count, maxX, maxY);
        }

        /// <summary>How near a captured vertex of the colour comes to
        /// <paramref name="at"/>.</summary>
        public float NearestDrawn(uint colour, Vector2 at)
        {
            float nearest = float.MaxValue;
            foreach (var (pos, col) in Vertices)
            {
                if (Same(col, colour)) nearest = MathF.Min(nearest, Distance(pos, at));
            }
            return nearest;
        }

        /// <summary>Of the captured vertices of the colour within
        /// <paramref name="within"/> of <paramref name="centre"/>, how far the
        /// farthest lies across the line through it along
        /// <paramref name="along"/>: half the curve's width there, or a
        /// point's radius where one is drawn.</summary>
        public float SpreadAcross(uint colour, Vector2 centre, Vector2 along, float within)
        {
            float spread = 0f;
            foreach (var (pos, col) in Vertices)
            {
                if (!Same(col, colour) || Distance(pos, centre) > within) continue;
                Vector2 d = pos - centre;
                spread = MathF.Max(spread, MathF.Abs(d.X * along.Y - d.Y * along.X));
            }
            return spread;
        }

        private static bool Same(uint a, uint b) => (a & 0x00FFFFFFu) == (b & 0x00FFFFFFu);

        public void Frame(Vector2 mouse, bool left = false, bool right = false, bool ctrl = false)
        {
            MakeCurrent();
            var io = ImGui.GetIO();
            io.AddMousePosEvent(mouse.X, mouse.Y);
            io.AddMouseButtonEvent(0, left);
            io.AddMouseButtonEvent(1, right);
            io.AddKeyEvent(ImGuiKey.LeftCtrl, ctrl);
            io.AddKeyEvent(ImGuiKey.ModCtrl, ctrl);
            ImGui.NewFrame();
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
                if (!Linked[link]) continue;
                if (OldOverload) NodeEditor.Link(link, Out(link), In(link + 1));
                else NodeEditor.Link(link, Out(link), In(link + 1), CollectionsMarshal.AsSpan(Points[link]));
            }
            if (MiniMap)
            {
                NodeEditor.MiniMap(0.2f, MiniMapLocation.BottomRight);
            }
            NodeEditor.EndNodeEditor();
            Held = NodeEditor.IsLinkHeld(out _);
            Dropped = NodeEditor.IsLinkDropped(out _);
            Destroyed = NodeEditor.IsLinkDestroyed(out _);
            LinkHovered = NodeEditor.IsLinkHovered(out HoveredLink);
            PointHovered = NodeEditor.IsLinkPointHovered(out PointLink, out PointIndex);
            NodeHovered = NodeEditor.IsNodeHovered(out _);
            PinHovered = NodeEditor.IsPinHovered(out _);

            // The app makes the edits to its copy, in order.
            _edits.Clear();
            foreach (LinkPointEdit edit in NodeEditor.GetLinkPointEdits())
            {
                _edits.Add(edit);
                EditsSeen++;
                List<Vector2> points = Points[edit.LinkId];
                switch (edit.Kind)
                {
                    case LinkPointEditKind.Added: points.Insert(edit.Index, edit.Position); break;
                    case LinkPointEditKind.Moved: points[edit.Index] = edit.Position; break;
                    case LinkPointEditKind.Removed: points.RemoveAt(edit.Index); break;
                }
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
