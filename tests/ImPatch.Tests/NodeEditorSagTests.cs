using System.Numerics;
using System.Runtime.InteropServices;
using ImPatch;
using Hexa.NET.ImGui;

namespace ImPatch.Tests;

/// <summary>
/// Sag (docs/cable-features.md#sag): a link a little longer than its
/// straight path hangs, each piece between its knots drooping by its own
/// horizontal span (<see cref="ImPatchStyle.LinkSlack"/>). First the curve on
/// its own; then, headless and frame by frame, what is drawn, hovered, box
/// selected, added, branched, labelled and shown on the minimap. The bench is
/// the app: it submits its links each frame, each in its own colour with its
/// own slack (pushed round its <c>Link</c>), sets the style's slack for the
/// link being made, and makes the edits the library reports. Four nodes,
/// each with an input pin, a button and an output pin: nodes 1 and 2 side by
/// side at one height (a link between them runs nearly level, down from an
/// output to an input a row higher), node 3 below node 2, node 4 below
/// between them.
/// </summary>
[Collection(ImGuiContextCollection.Name)]
public sealed class NodeEditorSagTests
{
    /// <summary>Where the mouse waits: on the display, off the host
    /// window.</summary>
    private static readonly Vector2 Rest = new(795, 595);

    /// <summary>Empty canvas, below node 1 and clear of the minimap.</summary>
    private static readonly Vector2 Empty = new(110, 540);

    /// <summary>The colours, unlike anything else drawn: the bench's links,
    /// the link being made (the style's), the style's states, outlines and
    /// the minimap's links.</summary>
    private const uint LinkColour = 0xFF3050D0, OtherColour = 0xFFD0A030, BranchColour = 0xFF50F070, MadeColour = 0xFF20C0A0;

    private const uint HoveredColour = 0xFFC02040, SelectedColour = 0xFF4060E0, OutlineColour = 0xFF8020E0;

    private const uint MiniMapLinkColour = 0xFF10E0E0;

    /// <summary>The slack the scenes hang by: 5 %, the editor's
    /// default.</summary>
    private const float Slack = 0.05f;

    /// <summary>How near a drawn vertex lies to a point the curve passes
    /// through at a vertex of its polyline: a 3 px anti-aliased stroke has
    /// none on its centre line.</summary>
    private const float OnTheCurve = 3.5f;

    private static int In(int node) => node * 10;

    private static int Out(int node) => node * 10 + 2;

    // ----- the curve on its own -----

    private static Vector2 At(NodeEditor.CubicBezier c, float t) => NodeEditor.EvalCurve(c, t);

    /// <summary>The curve's point at the vertex of its drawn polyline nearest
    /// <paramref name="t"/>, where the stroke has vertices about it.</summary>
    private static Vector2 OnPolyline(NodeEditor.CubicBezier c, float t) =>
        At(c, MathF.Round(t * c.NumSegments) / c.NumSegments);

    private static NodeEditor.CubicBezier Piece(Vector2[] knots, int i, Vector2 startWay, float slack) =>
        NodeEditor.GetLinkPiece(knots, i, 0.1f, startWay, slack);

    private static NodeEditor.CubicBezier Level(Vector2 from, Vector2 to, float slack) =>
        NodeEditor.GetCubicBezier(from, to, AttributeType.Output, 0.1f, slack);

    /// <summary>The curve's length, on 4,000 samples.</summary>
    private static float ArcLength(NodeEditor.CubicBezier c)
    {
        float length = 0f;
        Vector2 last = At(c, 0f);
        for (int i = 1; i <= 4000; i++)
        {
            Vector2 next = At(c, i / 4000f);
            length += Vector2.Distance(last, next);
            last = next;
        }
        return length;
    }

    /// <summary>The middle, by length, of a piece of curve, as it hangs: on
    /// 4,000 samples, not on the polyline the library draws.</summary>
    private static Vector2 ArcMiddle(NodeEditor.CubicBezier c)
    {
        const int Samples = 4000;
        var points = new Vector2[Samples + 1];
        var walked = new float[Samples + 1];
        for (int i = 0; i <= Samples; i++)
        {
            points[i] = At(c, i / (float)Samples);
            if (i > 0) walked[i] = walked[i - 1] + Vector2.Distance(points[i - 1], points[i]);
        }
        float half = 0.5f * walked[Samples];
        for (int i = 1; i <= Samples; i++)
        {
            if (walked[i] >= half)
            {
                float t = (half - walked[i - 1]) / (walked[i] - walked[i - 1]);
                return Vector2.Lerp(points[i - 1], points[i], t);
            }
        }
        return points[Samples];
    }

    private static Vector2 Unit(Vector2 v) => v / v.Length();

    /// <summary>The way the curve runs at <paramref name="t"/>, measured over
    /// a short step forwards (or backwards at the end).</summary>
    private static Vector2 WayAt(NodeEditor.CubicBezier c, float t) =>
        t < 1f ? Unit(At(c, t + 1e-3f) - At(c, t)) : Unit(At(c, 1f) - At(c, 1f - 1e-3f));

    private static void AssertSameWay(Vector2 expected, Vector2 actual, string what) =>
        Assert.True(Vector2.Dot(expected, actual) > MathF.Cos(MathF.PI / 180f), $"{what}: runs {actual}, not {expected}");

    /// <summary>The droop is shared along a piece as 16 t²(1 − t)²: none at
    /// either end and no slope there, all of it at the middle, the same
    /// either side.</summary>
    [Fact]
    public void TheDroopIsNoneAtTheEndsWithNoSlopeThereAndAllOfItAtTheMiddle()
    {
        Assert.Equal(0f, NodeEditor.Droop(0f));
        Assert.Equal(0f, NodeEditor.Droop(1f));
        Assert.Equal(1f, NodeEditor.Droop(0.5f));
        Assert.Equal(0.5625f, NodeEditor.Droop(0.25f), 6);
        Assert.Equal(NodeEditor.Droop(0.3f), NodeEditor.Droop(0.7f), 6);
        Assert.True(NodeEditor.Droop(0.001f) / 0.001f < 0.02f, "the droop leaves the start with a slope");
        Assert.True(NodeEditor.Droop(0.999f) / 0.001f < 0.02f, "the droop reaches the end with a slope");
        for (int i = 1; i < 10; i++)
        {
            Assert.True(NodeEditor.Droop(0.05f * (i + 1)) > NodeEditor.Droop(0.05f * i), "the droop does not grow to the middle");
        }
    }

    /// <summary>A piece's sag is its horizontal span times √(105 · slack /
    /// 256): twice the span, twice the sag; none with no slack, less than
    /// none, or not a number.</summary>
    [Fact]
    public void TheSagGrowsWithTheSpanFromTheSlackAndThereIsNoneWithout()
    {
        float sag = NodeEditor.SagFor(200f, 0.05f);
        Assert.Equal(200f * MathF.Sqrt(105f / 256f * 0.05f), sag, 3);
        Assert.Equal(2f * sag, NodeEditor.SagFor(400f, 0.05f), 3);
        Assert.Equal(0f, NodeEditor.SagFor(200f, 0f));
        Assert.Equal(0f, NodeEditor.SagFor(200f, -0.1f));
        Assert.Equal(0f, NodeEditor.SagFor(200f, float.NaN));
    }

    /// <summary>A level link hangs about its slack longer than its straight
    /// path (slack measured as the extra length over the direct path), its
    /// middle lower by its sag; turned round (from its input) it is the same
    /// curve.</summary>
    [Theory]
    [InlineData(0.01f)]
    [InlineData(0.05f)]
    [InlineData(0.1f)]
    public void ALevelLinkHangsAboutItsSlackLongerThanItsStraightPath(float slack)
    {
        Vector2 a = new(100, 200), b = new(400, 200);
        var c = Level(a, b, slack);
        float extra = ArcLength(c) / 300f - 1f;
        Assert.InRange(extra / slack, 0.9f, 1.02f);
        Assert.Equal(NodeEditor.SagFor(300f, slack), c.Sag, 4);
        Assert.Equal(200f + c.Sag, At(c, 0.5f).Y, 3);
        Assert.Equal(250f, At(c, 0.5f).X, 3);

        var turned = NodeEditor.GetCubicBezier(b, a, AttributeType.Input, 0.1f, slack);
        Assert.Equal(c.Sag, turned.Sag);
        Assert.Equal(At(c, 0.5f), At(turned, 0.5f));
    }

    /// <summary>A link running backwards (its input left of its output)
    /// hangs down too: the sag is by the span either way.</summary>
    [Fact]
    public void ALinkRunningBackwardsHangsDownToo()
    {
        var c = Level(new Vector2(400, 200), new Vector2(100, 200), Slack);
        Assert.True(c.Sag > 30f, $"sags {c.Sag}");
        Assert.True(At(c, 0.5f).Y > 230f, $"its middle is at {At(c, 0.5f)}");
    }

    /// <summary>
    /// A piece droops by its horizontal span, not its length: one running
    /// straight down droops not at all, a steep one a little. Drooping by its
    /// length, a steep piece running level into an input dipped below the
    /// jack and hooked back up (as a branch run steeply down to an input did
    /// at 10 %); by its span it never does.
    /// </summary>
    [Fact]
    public void APieceRunningStraightDownDoesNotSagAndASteepOneNeverHooksBelowItsJack()
    {
        Assert.Equal(0f, Level(new Vector2(200, 100), new Vector2(200, 400), 0.2f).Sag);
        Assert.Equal(0f, Piece([new Vector2(200, 100), new Vector2(200, 400)], 0, Vector2.UnitX, 0.2f).Sag);
        Assert.Equal(NodeEditor.SagFor(50f, 0.2f), Level(new Vector2(200, 100), new Vector2(250, 400), 0.2f).Sag, 4);

        Vector2 dot = new(387, 407), jack = new(308, 684);
        var branch = Piece([dot, jack], 0, Vector2.UnitX, 0.1f);
        Assert.True(branch.Sag > 10f, $"sags only {branch.Sag}");
        for (int i = 0; i <= 1000; i++)
        {
            Assert.True(At(branch, i / 1000f).Y <= jack.Y + 0.01f, $"dips below its jack at t = {i / 1000f}");
        }
    }

    /// <summary>With no slack the curve is imnodes', field for field and point
    /// for point.</summary>
    [Fact]
    public void ACurveWithNoSlackIsImnodesCurveExactly()
    {
        Vector2 a = new(100, 200), b = new(420, 330);
        var plain = NodeEditor.GetCubicBezier(a, b, AttributeType.Output, 0.1f);
        var none = NodeEditor.GetCubicBezier(a, b, AttributeType.Output, 0.1f, 0f);
        Assert.Equal(plain, none);
        Assert.Equal(0f, none.Sag);
        for (int i = 0; i <= 64; i++)
        {
            float t = i / 64f;
            Assert.Equal(NodeEditor.EvalCubicBezier(t, plain.P0, plain.P1, plain.P2, plain.P3), NodeEditor.EvalCurve(none, t));
        }
        Vector2[] knots = [a, new(260, 120), b];
        for (int i = 0; i < 2; i++)
        {
            Assert.Equal(NodeEditor.GetLinkPiece(knots, i, 0.1f, Vector2.UnitX), Piece(knots, i, Vector2.UnitX, 0f));
        }
    }

    /// <summary>
    /// A bent, sagging link still leaves its output and reaches its input
    /// level, and runs through each bend point on the bisector, as a tight
    /// one does: the pieces meet smoothly, each drooping between.
    /// </summary>
    [Theory]
    [InlineData(0.05f)]
    [InlineData(0.2f)]
    public void ABentLinkStillLeavesItsPinsLevelAndRunsSmoothlyThroughItsPoints(float slack)
    {
        Vector2[] knots = [new(100, 200), new(260, 320), new(400, 150), new(560, 260)];
        for (int i = 0; i + 1 < knots.Length; i++)
        {
            var c = Piece(knots, i, Vector2.UnitX, slack);
            Assert.True(c.Sag > 5f, $"piece {i} sags only {c.Sag}");
            Vector2 leaves = i == 0 ? Vector2.UnitX : NodeEditor.KnotTangent(knots[i - 1], knots[i], knots[i + 1]);
            Vector2 reaches = i + 2 == knots.Length ? Vector2.UnitX : NodeEditor.KnotTangent(knots[i], knots[i + 1], knots[i + 2]);
            AssertSameWay(leaves, WayAt(c, 0f), $"piece {i} leaving");
            AssertSameWay(reaches, WayAt(c, 1f), $"piece {i} arriving");
            Assert.Equal(knots[i], At(c, 0f));
            Assert.Equal(knots[i + 1], At(c, 1f));
        }
    }

    // ----- drawn -----

    /// <summary>
    /// A sagging link is drawn where it hangs, from its pin, outline and all,
    /// and not where it ran tight.
    /// </summary>
    [Fact]
    public void ASaggingLinkIsDrawnWhereItHangs()
    {
        using var bench = new Bench { Capture = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack, Outline = 1f });
        bench.Settle();
        var c = Level(bench.OutPin(1), bench.InPin(2), Slack);
        Assert.True(c.Sag > 30f, $"the scene sags only {c.Sag:F1} px");

        foreach (float t in new[] { 0.25f, 0.5f, 0.75f })
        {
            Assert.True(bench.NearestDrawn(LinkColour, OnPolyline(c, t)) < OnTheCurve, $"nothing drawn where it hangs at t = {t}");
        }
        Assert.True(bench.NearestDrawn(LinkColour, bench.OutPin(1)) < OnTheCurve, "it is not drawn from its pin");
        Assert.True(bench.NearestDrawn(OutlineColour, OnPolyline(c, 0.5f)) < OnTheCurve + 1f, "its outline does not hang with it");
        var tight = Level(bench.OutPin(1), bench.InPin(2), 0f);
        Assert.True(bench.NearestDrawn(LinkColour, At(tight, 0.5f)) > c.Sag - 5f, "it is drawn where it ran tight");
    }

    /// <summary>Each link takes the slack as it stands at its submission: a
    /// slack pushed round one link hangs that link alone.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachLinkTakesTheSlackAsItStandsWhenSubmitted(bool firstSags)
    {
        using var bench = new Bench { Capture = true };
        bench.Settle();
        Vector2 looseEnd = bench.OutPin(4) + new Vector2(240, 0);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = firstSags ? Slack : 0f });
        bench.Cables.Add(new Cable { Id = 2, Start = Out(4), End = -1, LooseEnd = bench.ToGrid(looseEnd), Colour = OtherColour, Slack = firstSags ? 0f : Slack });
        bench.Settle();

        var first = Level(bench.OutPin(1), bench.InPin(2), Slack);
        var second = Level(bench.OutPin(4), looseEnd, Slack);
        var (sags, tight) = firstSags ? (first, second) : (second, first);
        uint sagColour = firstSags ? LinkColour : OtherColour, tightColour = firstSags ? OtherColour : LinkColour;
        Assert.True(bench.NearestDrawn(sagColour, OnPolyline(sags, 0.5f)) < OnTheCurve, "the sagging link is not drawn hanging");
        var straight = Level(tight.P0, tight.P3, 0f);
        Assert.True(bench.NearestDrawn(tightColour, OnPolyline(straight, 0.5f)) < OnTheCurve, "the tight link is not drawn tight");
        Assert.True(bench.NearestDrawn(tightColour, OnPolyline(tight, 0.5f)) > tight.Sag - 5f, "the tight link hangs");
    }

    /// <summary>A bent link hangs piece by piece through its points, its
    /// outline with it: each piece droops by its own span, and the curve
    /// still passes through the point.</summary>
    [Fact]
    public void ABentLinkHangsPieceByPieceThroughItsPoints()
    {
        using var bench = new Bench { Capture = true };
        bench.Settle();
        Vector2 point = 0.5f * (bench.OutPin(1) + bench.InPin(2)) + new Vector2(0, -20);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack, Outline = 1f, Points = { bench.ToGrid(point) } });
        bench.Settle();

        Vector2[] knots = [bench.OutPin(1), point, bench.InPin(2)];
        Assert.True(bench.NearestDrawn(LinkColour, point) < OnTheCurve, "the curve does not pass through its point");
        for (int i = 0; i < 2; i++)
        {
            var c = Piece(knots, i, Vector2.UnitX, Slack);
            Assert.True(c.Sag > 10f, $"piece {i} sags only {c.Sag}");
            Assert.True(bench.NearestDrawn(LinkColour, OnPolyline(c, 0.5f)) < OnTheCurve, $"piece {i} is not drawn hanging");
            Assert.True(bench.NearestDrawn(OutlineColour, OnPolyline(c, 0.5f)) < OnTheCurve + 1f, $"piece {i}'s outline does not hang with it");
            var tight = Piece(knots, i, Vector2.UnitX, 0f);
            Assert.True(bench.NearestDrawn(LinkColour, OnPolyline(tight, 0.5f)) > 6f, $"piece {i} is drawn tight");
            Assert.True(bench.NearestDrawn(OutlineColour, OnPolyline(tight, 0.5f)) > 6f, $"piece {i}'s outline is drawn tight");
        }
    }

    /// <summary>A loose link hangs to its free end, where its plug still sits
    /// level, the tip beyond it on the way the link runs.</summary>
    [Fact]
    public void ALooseLinkHangsToItsPlugWhichStaysLevelAtItsEnd()
    {
        using var bench = new Bench { Capture = true };
        bench.Settle();
        Vector2 end = bench.OutPin(1) + new Vector2(260, 0);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = -1, LooseEnd = bench.ToGrid(end), Slack = Slack, Outline = 1f });
        bench.Settle();

        var c = Level(bench.OutPin(1), end, Slack);
        Assert.True(bench.NearestDrawn(LinkColour, OnPolyline(c, 0.5f)) < OnTheCurve, "it is not drawn hanging");
        Assert.True(bench.CountIn(LinkColour, end + new Vector2(-6, -4), end + new Vector2(6, 4)) > 0, "no plug at its end");
        // The tip, a plain rectangle (four corners, no fringe): 0.75 to 1.5
        // plug sizes beyond the end, 0.2 of one either side of it.
        float size = bench.Style.LooseEndPlugSize;
        foreach (var corner in new Vector2[] { new(0.75f, -0.2f), new(1.5f, -0.2f), new(1.5f, 0.2f), new(0.75f, 0.2f) })
        {
            Assert.True(bench.NearestDrawn(OutlineColour, end + size * corner) < 0.01f, $"the plug's tip has no corner at {corner} plug sizes from its end");
        }
    }

    /// <summary>
    /// A branch hangs from its dot on the sagging trunk (here a sharp,
    /// lopsided corner, so the way there is far from level): the trunk still
    /// passes through the dot, sagging on its long piece; the branch leaves
    /// the dot on the way the trunk runs there, and sags itself.
    /// </summary>
    [Fact]
    public void ABranchLeavesItsDotOnTheSaggingTrunksWayAndSagsItself()
    {
        using var bench = new Bench { Capture = true };
        bench.Settle();
        Vector2 dot = bench.OutPin(1) + new Vector2(0, 60);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Slack = Slack, Points = { bench.ToGrid(dot) } });
        bench.Cables.Add(new Cable { Id = 2, Start = Out(1), End = In(2), Colour = BranchColour, Slack = Slack, Junction = new LinkJunction(1, 0) });
        bench.Settle();
        Assert.True(bench.Hangs(2));

        Vector2[] trunk = [bench.OutPin(1), dot, bench.InPin(3)];
        Vector2 way = NodeEditor.KnotTangent(trunk[0], dot, trunk[2]);
        Assert.True(MathF.Abs(way.X) > 0.3f && MathF.Abs(way.Y) > 0.3f, $"the corner's way {way} is level or upright");
        Assert.True(bench.NearestDrawn(LinkColour, dot) < OnTheCurve, "the trunk does not pass through its dot");
        var longPiece = Piece(trunk, 1, Vector2.UnitX, Slack);
        Assert.True(longPiece.Sag > 10f);
        Assert.True(bench.NearestDrawn(LinkColour, OnPolyline(longPiece, 0.5f)) < OnTheCurve, "the trunk is not drawn hanging");

        var branch = Piece([dot, bench.InPin(2)], 0, way, Slack);
        var leavingLevel = Piece([dot, bench.InPin(2)], 0, Vector2.UnitX, Slack);
        Assert.True(branch.Sag > 10f);
        Assert.True(Vector2.Distance(OnPolyline(branch, 0.15f), OnPolyline(leavingLevel, 0.15f)) > 4f, "the scene can't tell the ways apart");
        foreach (float t in new[] { 0.15f, 0.5f, 0.85f })
        {
            Assert.True(bench.NearestDrawn(BranchColour, OnPolyline(branch, t)) < OnTheCurve, $"the branch is not drawn hanging from its dot at t = {t}");
        }
    }

    /// <summary>The minimap draws each link as it hangs, scaled: one with no
    /// points, a bent one, and a loose one.</summary>
    [Theory]
    [InlineData("plain")]
    [InlineData("bent")]
    [InlineData("loose")]
    public void TheMiniMapDrawsTheLinkAsItHangs(string kind)
    {
        const float Deep = 0.1f;
        using var bench = new Bench { Capture = true, MiniMap = true };
        bench.Settle();
        Vector2 point = 0.5f * (bench.OutPin(1) + bench.InPin(2)) + new Vector2(0, -20);
        var cable = new Cable { Id = 1, Start = Out(1), End = kind == "loose" ? -1 : In(2), Slack = Deep };
        if (kind == "loose") cable.LooseEnd = bench.ToGrid(bench.InPin(2));
        if (kind == "bent") cable.Points.Add(bench.ToGrid(point));
        bench.Cables.Add(cable);
        bench.Settle();

        Vector2[] knots = kind == "bent" ? [bench.OutPin(1), point, bench.InPin(2)] : [bench.OutPin(1), bench.InPin(2)];
        var hangs = Piece(knots, 0, Vector2.UnitX, Deep);
        var tight = Piece(knots, 0, Vector2.UnitX, 0f);
        Vector2 there = bench.MiniMapSpace(At(hangs, 0.5f)), tightThere = bench.MiniMapSpace(At(tight, 0.5f));
        Assert.True(Vector2.Distance(there, tightThere) > 4f, "the minimap can't tell them apart");
        Assert.True(bench.NearestDrawn(MiniMapLinkColour, there) < 2f, $"the minimap does not draw it hanging ({kind})");
        Assert.True(bench.NearestDrawn(MiniMapLinkColour, tightThere) > 2.5f, $"the minimap draws it tight ({kind})");
    }

    /// <summary>The link being made, dragged or held by a click, hangs by the
    /// style's slack as the editor ends.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLinkBeingMadeHangsByTheStylesSlack(bool held)
    {
        using var bench = new Bench { Capture = true, Hold = held, StyleSlack = Slack };
        bench.Settle();
        Vector2 pin = bench.OutPin(1);
        Vector2 target = new(MathF.Floor(pin.X + 250f), MathF.Floor(pin.Y));
        bench.Frame(pin);
        bench.Frame(pin, left: true);
        if (held)
        {
            bench.Frame(pin);
            Assert.True(bench.Held, "a click did not hold the link");
            bench.Frame(target);
            bench.Frame(target);
        }
        else
        {
            bench.Frame(target, left: true);
            bench.Frame(target, left: true);
        }

        var c = Level(pin, target, Slack);
        Assert.True(c.Sag > 25f);
        Assert.True(bench.NearestDrawn(MadeColour, OnPolyline(c, 0.5f)) < OnTheCurve, "the link being made does not hang");
        Assert.True(bench.NearestDrawn(MadeColour, 0.5f * (pin + target)) > c.Sag - 5f, "the link being made is drawn tight");
    }

    /// <summary>A loose link picked up by its plug is the link being made
    /// through its points, and hangs by the style's slack piece by
    /// piece.</summary>
    [Fact]
    public void ALooseLinkPickedUpHangsThroughItsPointsWhileDragged()
    {
        using var bench = new Bench { Capture = true, StyleSlack = Slack };
        bench.Settle();
        Vector2 pin = bench.OutPin(1);
        Vector2 point = pin + new Vector2(130, 0);
        Vector2 end = new(MathF.Floor(pin.X + 260f), MathF.Floor(pin.Y));
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = -1, LooseEnd = bench.ToGrid(end), Points = { bench.ToGrid(point) } });
        bench.Settle();
        bench.Frame(end);
        bench.Frame(end, left: true);
        Assert.True(bench.Destroyed, "the plug did not pick the link up");
        Vector2 to = end + new Vector2(20, 0);
        bench.Frame(to, left: true);
        bench.Frame(to, left: true);

        Vector2[] knots = [pin, point, to];
        for (int i = 0; i < 2; i++)
        {
            var c = Piece(knots, i, Vector2.UnitX, Slack);
            Assert.True(c.Sag > 10f);
            Assert.True(bench.NearestDrawn(MadeColour, OnPolyline(c, 0.5f)) < OnTheCurve, $"piece {i} of the link being made does not hang");
        }
    }

    // ----- hit-tested -----

    /// <summary>The bench's three links over the level pins: no points, a
    /// point level half way (two level pieces), or loose to where node 2's
    /// input is.</summary>
    private static (Cable Cable, NodeEditor.CubicBezier Hangs, NodeEditor.CubicBezier Tight) LevelScene(Bench bench, string kind)
    {
        bench.Settle();
        Vector2 a = bench.OutPin(1), b = bench.InPin(2), middle = 0.5f * (a + b);
        var cable = new Cable { Id = 1, Start = Out(1), End = kind == "loose" ? -1 : In(2), Slack = Slack };
        if (kind == "loose") cable.LooseEnd = bench.ToGrid(b);
        if (kind == "bent") cable.Points.Add(bench.ToGrid(middle));
        bench.Cables.Add(cable);
        bench.Settle();
        Vector2[] knots = kind == "bent" ? [a, middle, b] : [a, b];
        return (cable, Piece(knots, 0, Vector2.UnitX, Slack), Piece(knots, 0, Vector2.UnitX, 0f));
    }

    /// <summary>A sagging link is hovered where it hangs, not where it ran
    /// tight, more than the hover distance above.</summary>
    [Theory]
    [InlineData("plain")]
    [InlineData("bent")]
    [InlineData("loose")]
    public void ASaggingLinkIsHoveredWhereItHangsNotWhereItRanTight(string kind)
    {
        using var bench = new Bench();
        var (_, hangs, tight) = LevelScene(bench, kind);
        Assert.True(hangs.Sag > bench.Style.LinkHoverDistance + 5f, $"sags only {hangs.Sag}");
        bench.Frame(At(hangs, 0.5f));
        Assert.True(bench.LinkHovered && bench.HoveredLink == 1, $"not hovered where it hangs ({kind})");
        bench.Frame(At(tight, 0.5f));
        Assert.False(bench.LinkHovered, $"hovered where it ran tight ({kind})");
    }

    /// <summary>The box selector takes a sagging link where it hangs: a box
    /// round the bottom of its droop alone, below the straight line between
    /// its knots, takes it; the same box misses it tight.</summary>
    [Theory]
    [InlineData("plain")]
    [InlineData("bent")]
    [InlineData("loose")]
    public void TheBoxSelectorTakesASaggingLinkWhereItHangs(string kind)
    {
        foreach (bool sags in new[] { true, false })
        {
            using var bench = new Bench();
            var (cable, hangs, _) = LevelScene(bench, kind);
            cable.Slack = sags ? Slack : 0f;
            bench.Settle();
            Vector2 bottom = At(hangs, 0.5f);
            bench.Box(bottom + new Vector2(-25, 18), bottom + new Vector2(25, -4));
            Assert.True(bench.LinkSelected(1) == sags, sags ? $"the box round its droop missed it ({kind})" : $"the box took it tight ({kind})");
        }
    }

    /// <summary>A double-click on a sagging link adds a point where it
    /// hangs (where the pointer is), not on the curve it had tight.</summary>
    [Fact]
    public void ADoubleClickAddsAPointWhereTheLinkHangs()
    {
        using var bench = new Bench();
        var (_, hangs, _) = LevelScene(bench, "plain");
        Vector2 bottom = OnPolyline(hangs, 0.5f);
        bench.DoubleClick(bottom);
        LinkPointEdit added = Assert.Single(bench.AllEdits);
        Assert.Equal(LinkPointEditKind.Added, added.Kind);
        Assert.Equal(0, added.Index);
        Vector2 at = bench.ToScreen(added.Position);
        Assert.True(Vector2.Distance(at, bottom) < 1.5f, $"added at {at}, the link hangs through {bottom}");
    }

    /// <summary>An Alt+press on a sagging link begins a branch hanging from a
    /// point added where the link hangs under the pointer.</summary>
    [Fact]
    public void ABranchBegunOnASaggingLinkHangsFromAPointWhereItHangs()
    {
        using var bench = new Bench();
        var (_, hangs, tight) = LevelScene(bench, "plain");
        Vector2 press = OnPolyline(hangs, 0.35f);
        Assert.True(Vector2.Distance(press, OnPolyline(tight, 0.35f)) > 20f);
        bench.Frame(press, alt: true);
        bench.Frame(press, left: true, alt: true);
        Assert.True(bench.Started, "no branch begun");
        bench.Frame(Empty, left: true, alt: true);
        bench.Frame(Empty, alt: true);
        Assert.True(bench.LeftLoose, "the branch was not left loose");
        LinkPointEdit added = Assert.Single(bench.AllEdits);
        Assert.Equal((LinkPointEditKind.Added, 1, 0), (added.Kind, added.LinkId, added.Index));
        Vector2 at = bench.ToScreen(added.Position);
        Assert.True(Vector2.Distance(at, press) < 1.5f, $"the branch's point is at {at}, pressed at {press}");
    }

    // ----- labelled -----

    /// <summary>A link's label sits on the middle of its curve as it hangs:
    /// its lowest point here.</summary>
    [Fact]
    public void ALabelSitsOnTheMiddleOfTheLinkAsItHangs()
    {
        using var bench = new Bench();
        var (cable, hangs, tight) = LevelScene(bench, "plain");
        cable.Label = "16";
        bench.Settle();
        Vector2 expected = ArcMiddle(hangs);
        Vector2 centre = bench.LabelCentre(1);
        Assert.True(Vector2.Distance(centre, expected) < 1.2f, $"label at {centre}, the hanging middle is {expected}");
        Assert.True(Vector2.Distance(centre, ArcMiddle(tight)) > hangs.Sag - 5f, "the label sits where the link ran tight");
    }

    /// <summary>On a sharp, lopsided corner (a straight scene can't tell the
    /// candidate places apart) the label sits half way along the long piece
    /// as it hangs.</summary>
    [Fact]
    public void OnASharpLopsidedCornerTheLabelSitsHalfWayAlongTheLongPieceAsItHangs()
    {
        using var bench = new Bench();
        bench.Settle();
        Vector2 corner = bench.OutPin(1) + new Vector2(0, 60);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Slack = Slack, Label = "16", Points = { bench.ToGrid(corner) } });
        bench.Settle();
        Vector2[] knots = [bench.OutPin(1), corner, bench.InPin(3)];
        Vector2 expected = ArcMiddle(Piece(knots, 1, Vector2.UnitX, Slack));
        Vector2 tight = ArcMiddle(Piece(knots, 1, Vector2.UnitX, 0f));
        Assert.True(Vector2.Distance(expected, tight) > 8f, "the scene can't tell them apart");
        Vector2 centre = bench.LabelCentre(1);
        Assert.True(Vector2.Distance(centre, expected) < 1.2f, $"label at {centre}, the long piece's hanging middle is {expected}");
    }

    // ----- no slack, and the cost -----

    /// <summary>No slack, a slack below zero and one that is no number all
    /// draw the same, vertex for vertex: the curve imnodes draws.</summary>
    [Fact]
    public void NoSlackLessThanNoneOrNoNumberDrawsAlike()
    {
        List<(Vector2, uint)>? first = null;
        foreach (float slack in new[] { 0f, -0.5f, float.NaN })
        {
            using var bench = new Bench { Capture = true, MiniMap = true, StyleSlack = slack };
            Scene(bench, slack);
            bench.Frame(bench.OutPin(1));
            bench.Frame(bench.OutPin(1), left: true);
            bench.Frame(Empty, left: true);
            if (first is null) first = [.. bench.Vertices];
            else Assert.Equal(first, bench.Vertices);
        }
    }

    /// <summary>Everything the bench can draw, sagging by
    /// <paramref name="slack"/>: a labelled link with no points, a bent one,
    /// a branch from its point, and a loose one.</summary>
    private static Vector2 Scene(Bench bench, float slack)
    {
        bench.Settle();
        Vector2 dot = Vector2.Lerp(bench.OutPin(1), bench.InPin(3), 0.4f) + new Vector2(0, 40);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = slack, Label = "16", Outline = 1f });
        bench.Cables.Add(new Cable { Id = 2, Start = Out(1), End = In(3), Slack = slack, Points = { bench.ToGrid(dot) } });
        bench.Cables.Add(new Cable { Id = 3, Start = Out(1), End = In(4), Slack = slack, Colour = BranchColour, Junction = new LinkJunction(2, 0) });
        bench.Cables.Add(new Cable { Id = 4, Start = Out(3), End = -1, Slack = slack, LooseEnd = bench.ToGrid(bench.OutPin(3) + new Vector2(80, 60)) });
        bench.Settle();
        return dot;
    }

    /// <summary>Warm frames allocate nothing with every link sagging, the
    /// minimap shown, a label drawn, a link hovered where it hangs, a dot
    /// hovered and a link being dragged.</summary>
    [Fact]
    public void WarmFramesAllocateNothingWhileLinksSag()
    {
        using var bench = new Bench { MiniMap = true, StyleSlack = Slack };
        Vector2 dot = Scene(bench, Slack);
        Vector2 onLink = bench.LabelCentre(1) + new Vector2(30, 0);
        Assert.True(bench.Hangs(3));

        long warm = 0;
        for (int pass = 0; pass < 5; pass++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            bench.Frame(onLink);
            bench.Frame(dot);
            bench.Frame(Rest);
            bench.Frame(bench.OutPin(4));
            bench.Frame(bench.OutPin(4), left: true);
            bench.Frame(Empty + new Vector2(40, 0), left: true);
            bench.Frame(Empty + new Vector2(40, 0));
            bench.Frame(Empty + new Vector2(40, 0), escape: true);
            bench.Frame(Rest);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (pass >= 3) warm += bytes;
        }
        Assert.Equal(0, warm);
    }

    // ----- the bench -----

    /// <summary>A link the bench keeps: grid space; <see cref="End"/> -1 for
    /// a loose one.</summary>
    private sealed class Cable
    {
        public int Id, Start, End = -1;
        public Vector2 LooseEnd;
        public uint Colour = LinkColour;
        public float Outline, Slack;
        public string? Label;
        public LinkJunction? Junction;
        public List<Vector2> Points { get; } = new(4);
    }

    private sealed class Bench : IDisposable
    {
        private static readonly Vector2 HostPos = new(20, 20), HostSize = new(760, 560);
        private static readonly Vector2 SpacerSize = new(60, 30);
        private static readonly Vector2[] NodeGrid = [default, new(40, 100), new(440, 100), new(440, 330), new(220, 390)];

        private readonly ImGuiContextPtr _gui;
        private readonly ImPatchContext _nodes;
        private readonly EditorContext _editor;
        private readonly Vector2[] _pos = new Vector2[5], _size = new Vector2[5], _grid = new Vector2[5];
        private readonly Vector2[] _inMin = new Vector2[5], _inMax = new Vector2[5];
        private readonly Vector2[] _outMin = new Vector2[5], _outMax = new Vector2[5];
        private Vector2 _offset;

        /// <summary>The links, submitted each frame in order (room to spare,
        /// so a warm frame's bookkeeping allocates nothing).</summary>
        public readonly List<Cable> Cables = new(16);

        /// <summary>Every edit reported so far.</summary>
        public readonly List<LinkPointEdit> AllEdits = new(1024);

        public readonly List<(Vector2 Pos, uint Col)> Vertices = [];

        public bool MiniMap, Capture, Hold;

        /// <summary>The style's slack as the editor ends: the link being
        /// made's.</summary>
        public float StyleSlack;

        /// <summary>The queries, after the last frame's editor ended.</summary>
        public bool LinkHovered, Started, Held, LeftLoose, Destroyed;

        public int HoveredLink;

        public Bench()
        {
            _gui = HeadlessImGui.Create(new Vector2(800, 600));
            ImGui.GetIO().ConfigInputTrickleEventQueue = false;
            _nodes = NodeEditor.CreateContext();
            NodeEditor.SetCurrentContext(_nodes);
            _editor = NodeEditor.EditorContextCreate();
            NodeEditor.EditorContextSet(_editor);
            NodeEditor.GetIO().LinkDetachWithModifierClick = ModifierKey.Ctrl;
            ImPatchStyle style = NodeEditor.GetStyle();
            style.Colors[(int)ImPatchCol.Link] = MadeColour;
            style.Colors[(int)ImPatchCol.LinkHovered] = HoveredColour;
            style.Colors[(int)ImPatchCol.LinkSelected] = SelectedColour;
            style.Colors[(int)ImPatchCol.LinkOutline] = OutlineColour;
            style.Colors[(int)ImPatchCol.LinkOutlineHovered] = OutlineColour;
            style.Colors[(int)ImPatchCol.LinkOutlineSelected] = OutlineColour;
            style.Colors[(int)ImPatchCol.MiniMapLink] = MiniMapLinkColour;
            for (int id = 1; id <= 4; id++)
            {
                NodeEditor.SetNodeGridSpacePos(id, NodeGrid[id]);
            }
            Settle();
        }

        public ImPatchStyle Style
        {
            get
            {
                MakeCurrent();
                return NodeEditor.GetStyle();
            }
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

        /// <summary>A box selection, begun on empty canvas.</summary>
        public void Box(Vector2 from, Vector2 to)
        {
            Frame(from);
            Assert.False(LinkHovered, "the box begins on a link");
            Frame(from, left: true);
            Frame(to, left: true);
            Frame(to);
        }

        public bool LinkSelected(int id)
        {
            MakeCurrent();
            return NodeEditor.IsLinkSelected(id);
        }

        public bool Hangs(int id) => _editor.Links.Pool[_editor.Links.IdToIndex(id)].TrunkIdx != -1;

        public Vector2 ToScreen(Vector2 grid) => grid + _offset;

        public Vector2 ToGrid(Vector2 screen) => screen - _offset;

        public Vector2 OutPin(int id) => new(_pos[id].X + _size[id].X, (_outMin[id].Y + _outMax[id].Y) * 0.5f);

        public Vector2 InPin(int id) => new(_pos[id].X, (_inMin[id].Y + _inMax[id].Y) * 0.5f);

        public Vector2 MiniMapSpace(Vector2 screen)
        {
            MakeCurrent();
            return NodeEditor.ScreenSpaceToMiniMapSpace(_editor, screen);
        }

        public Vector2 LabelCentre(int id)
        {
            MakeCurrent();
            Assert.True(NodeEditor.TryGetLinkLabelRect(id, out Vector2 min, out Vector2 max), $"link {id} has no label drawn");
            return 0.5f * (min + max);
        }

        public int CountIn(uint colour, Vector2 min, Vector2 max)
        {
            int count = 0;
            foreach (var (pos, col) in Vertices)
            {
                if ((col & 0xFFFFFF) == (colour & 0xFFFFFF) && pos.X >= min.X && pos.Y >= min.Y && pos.X <= max.X && pos.Y <= max.Y) count++;
            }
            return count;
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

        public void Frame(Vector2 mouse, bool left = false, bool alt = false, bool escape = false)
        {
            MakeCurrent();
            var io = ImGui.GetIO();
            io.AddMousePosEvent(mouse.X, mouse.Y);
            io.AddMouseButtonEvent(0, left);
            io.AddKeyEvent(ImGuiKey.LeftAlt, alt);
            io.AddKeyEvent(ImGuiKey.ModAlt, alt);
            io.AddKeyEvent(ImGuiKey.Escape, escape);
            ImGui.NewFrame();
            ImPatchIO nodesIo = NodeEditor.GetIO();
            nodesIo.LooseLinkEnds = true;
            nodesIo.EditableLinkPoints = true;
            nodesIo.HoldLinksOnClick = Hold;
            nodesIo.LinkBranchModifier = ModifierKey.Alt;
            NodeEditor.GetStyle().LinkSlack = StyleSlack;
            ImGui.SetNextWindowPos(HostPos);
            ImGui.SetNextWindowSize(HostSize);
            ImGui.Begin("host",
                ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings |
                ImGuiWindowFlags.NoBringToFrontOnFocus);
            NodeEditor.BeginNodeEditor();
            for (int id = 1; id <= 4; id++) DrawNode(id);
            foreach (Cable cable in Cables)
            {
                Submit(cable);
            }
            if (MiniMap)
            {
                NodeEditor.MiniMap(0.2f, MiniMapLocation.BottomRight);
            }
            NodeEditor.EndNodeEditor();
            LinkHovered = NodeEditor.IsLinkHovered(out HoveredLink);
            Started = NodeEditor.IsLinkStarted(out _);
            Held = NodeEditor.IsLinkHeld(out _);
            LeftLoose = NodeEditor.IsLinkLeftLoose(out _, out _);
            Destroyed = NodeEditor.IsLinkDestroyed(out int destroyedId);
            foreach (LinkPointEdit edit in NodeEditor.GetLinkPointEdits())
            {
                AllEdits.Add(edit);
                Cable? cable = Find(edit.LinkId);
                if (cable is null) continue;
                switch (edit.Kind)
                {
                    case LinkPointEditKind.Added: cable.Points.Insert(edit.Index, edit.Position); break;
                    case LinkPointEditKind.Moved: cable.Points[edit.Index] = edit.Position; break;
                    case LinkPointEditKind.Removed: cable.Points.RemoveAt(edit.Index); break;
                    case LinkPointEditKind.EndMoved: cable.LooseEnd = edit.Position; break;
                }
            }
            if (Destroyed && Find(destroyedId) is Cable gone) Cables.Remove(gone);
            ImGui.End();
            ImGui.Render();
            for (int id = 1; id <= 4; id++)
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

        private Cable? Find(int id)
        {
            foreach (Cable cable in Cables)
            {
                if (cable.Id == id) return cable;
            }
            return null;
        }

        private static void Submit(Cable cable)
        {
            NodeEditor.PushColorStyle(ImPatchCol.Link, cable.Colour);
            NodeEditor.PushStyleVar(ImPatchStyleVar.LinkOutlineThickness, cable.Outline);
            NodeEditor.PushStyleVar(ImPatchStyleVar.LinkSlack, cable.Slack);
            if (cable.Label is not null) NodeEditor.SetNextLinkLabel(cable.Label);
            ReadOnlySpan<Vector2> points = CollectionsMarshal.AsSpan(cable.Points);
            if (cable.End != -1)
            {
                if (cable.Junction is { } junction)
                    NodeEditor.Link(cable.Id, cable.Start, cable.End, points, junction);
                else
                    NodeEditor.Link(cable.Id, cable.Start, cable.End, points);
            }
            else
            {
                NodeEditor.LooseLink(cable.Id, cable.Start, cable.LooseEnd, points);
            }
            NodeEditor.PopStyleVar(2);
            NodeEditor.PopColorStyle();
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
