using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using ImPatch;
using Hexa.NET.ImGui;

namespace ImPatch.Tests;

/// <summary>
/// Swing (docs/cable-features.md#swing): with <see cref="ImPatchIO.SwingingLinks"/>
/// on, a link that hangs (by its slack) is a rope between its knots, left
/// behind when they move, swinging back and resting on the curve it hangs in
/// still. Headless and frame by frame: what swings and what doesn't, how it
/// settles (exactly onto the still curve), that the same frames give the same
/// picture whatever ImGui's frame time, the knots that never swing (pins,
/// bend points, a branch's dot, a loose plug), hover, the box, a double-click,
/// a branch, a label and the minimap on a swinging link, the link being made,
/// the swing handed on as a link is made, pulled off or picked up, new links
/// and changed ones at rest, the view's moves carried, a frame ImGui skips
/// (no move) and a shake, the cost, and no allocation once warm. The bench
/// is the app, as <c>NodeEditorSagTests</c>' is, with the same four nodes;
/// it moves nodes between frames, and adds the links the library reports
/// made or left loose.
/// </summary>
[Collection(ImGuiContextCollection.Name)]
public sealed class NodeEditorSwingTests
{
    /// <summary>Where the mouse waits: on the display, off the host
    /// window.</summary>
    private static readonly Vector2 Rest = new(795, 595);

    /// <summary>Empty canvas, below node 1 and clear of the minimap.</summary>
    private static readonly Vector2 Empty = new(110, 540);

    private const uint LinkColour = 0xFF3050D0, OtherColour = 0xFFD0A030, BranchColour = 0xFF50F070, MadeColour = 0xFF20C0A0;

    private const uint HoveredColour = 0xFFC02040, SelectedColour = 0xFF4060E0, OutlineColour = 0xFF8020E0;

    private const uint MiniMapLinkColour = 0xFF10E0E0;

    /// <summary>The slack the scenes hang by: 5 %, the editor's
    /// default.</summary>
    private const float Slack = 0.05f;

    /// <summary>How near a drawn vertex lies to a point the curve passes
    /// through at a vertex of its polyline (a 3 px stroke has no vertex on
    /// its centre line).</summary>
    private const float OnTheCurve = 3.5f;

    /// <summary>Frames enough for any swing in these scenes to die down
    /// (about ten seconds at the default step).</summary>
    private const int Long = 600;

    private static int In(int node) => node * 10;

    private static int Out(int node) => node * 10 + 2;

    private static Vector2 At(NodeEditor.CubicBezier c, float t) => NodeEditor.EvalCurve(c, t);

    /// <summary>The curve's point at the vertex of its drawn polyline nearest
    /// <paramref name="t"/>.</summary>
    private static Vector2 OnPolyline(NodeEditor.CubicBezier c, float t) =>
        At(c, MathF.Round(t * c.NumSegments) / c.NumSegments);

    private static NodeEditor.CubicBezier Piece(Vector2[] knots, int i, Vector2 startWay, float slack) =>
        NodeEditor.GetLinkPiece(knots, i, 0.1f, startWay, slack);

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

    /// <summary>The middle, by length, of a piece of curve: on 4,000
    /// samples.</summary>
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

    /// <summary>The place on the curve <paramref name="distance"/> px in a
    /// straight line from its end at <paramref name="end"/> (0 or 1).</summary>
    private static Vector2 AwayFrom(NodeEditor.CubicBezier c, float end, float distance)
    {
        Vector2 from = At(c, end);
        for (int i = 1; i <= 2000; i++)
        {
            float t = end == 0f ? i / 2000f : 1f - i / 2000f;
            Vector2 p = At(c, t);
            if (Vector2.Distance(p, from) >= distance) return p;
        }
        return At(c, 1f - end);
    }

    /// <summary>The middle, by length, of a piece as drawn: along the
    /// polyline through its drawn vertices (t = i / segments).</summary>
    private static Vector2 DrawnMiddle(NodeEditor.CubicBezier c)
    {
        int n = c.NumSegments;
        float length = 0f;
        for (int i = 1; i <= n; i++) length += Vector2.Distance(At(c, (i - 1) / (float)n), At(c, i / (float)n));
        float half = 0.5f * length, walked = 0f;
        for (int i = 1; i <= n; i++)
        {
            Vector2 a = At(c, (i - 1) / (float)n), b = At(c, i / (float)n);
            float step = Vector2.Distance(a, b);
            if (walked + step >= half) return Vector2.Lerp(a, b, (half - walked) / step);
            walked += step;
        }
        return At(c, 1f);
    }

    /// <summary>How near the curve comes to <paramref name="p"/>, on 2,000
    /// samples.</summary>
    private static float DistanceTo(NodeEditor.CubicBezier c, Vector2 p)
    {
        float nearest = float.MaxValue;
        for (int i = 0; i <= 2000; i++)
        {
            nearest = MathF.Min(nearest, Vector2.Distance(At(c, i / 2000f), p));
        }
        return nearest;
    }

    // ----- what swings -----

    /// <summary>Swing is off by default (as every wire feature of the
    /// library is), and with it off a moved node's link hangs still, drawn
    /// on its curve the very next frame. The default step is 1/60 s.</summary>
    [Fact]
    public void OffByDefaultAMovedNodesLinkHangsStill()
    {
        var io = new ImPatchIO();
        var style = new ImPatchStyle();
        Assert.False(io.SwingingLinks);
        Assert.Equal(1f / 60f, io.LinkSwingStep);
        Assert.Equal(0.8f, style.LinkSwingPeriod);
        Assert.Equal(0.3f, style.LinkSwingFade);

        using var bench = new Bench { Capture = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
        bench.Settle();
        bench.MoveNode(2, new Vector2(0, 90));
        bench.Frame(Rest);
        bench.Frame(Rest);
        Assert.Equal(0f, bench.SwingOf(1));
        var hangs = Piece([bench.OutPin(1), bench.InPin(2)], 0, Vector2.UnitX, Slack);
        Assert.True(bench.NearestDrawn(LinkColour, OnPolyline(hangs, 0.5f)) < OnTheCurve, "it is not drawn where it hangs");
    }

    /// <summary>
    /// A link at rest draws exactly as one that hangs still, vertex for
    /// vertex: before anything moves, and again once a swing set off by a
    /// moved node has died down. So a settled rope lies exactly on the curve
    /// its slack hangs it in, plain, bent, branched, loose, labelled and on
    /// the minimap.
    /// </summary>
    [Fact]
    public void ItRestsExactlyOnTheCurveItHangsInStill()
    {
        using var swings = new Bench { Capture = true, MiniMap = true, Swing = true, StyleSlack = Slack };
        using var still = new Bench { Capture = true, MiniMap = true, StyleSlack = Slack };
        Scene(swings, Slack);
        Scene(still, Slack);
        Assert.Equal(still.Vertices, swings.Vertices);

        swings.MoveNode(2, new Vector2(-40, 70));
        still.MoveNode(2, new Vector2(-40, 70));
        swings.Frame(Rest);
        still.Frame(Rest);
        Assert.True(swings.SwingOf(1) > 5f, $"the moved node's link swings only {swings.SwingOf(1)} px");
        Assert.NotEqual(still.Vertices, swings.Vertices);

        int frames = 0;
        while (swings.AnySwinging(1, 2, 3, 4))
        {
            Assert.True(++frames < Long, "the links never came to rest");
            swings.Frame(Rest);
        }
        still.Frame(Rest);
        swings.Frame(Rest);
        Assert.Equal(still.Vertices, swings.Vertices);
    }

    /// <summary>
    /// A moved node sets its link swinging: left behind at first, then swung
    /// past the curve and back (its middle's offset along the move changes
    /// sign), dying down over a second or two of frames, and at rest within
    /// <see cref="Long"/> frames.
    /// </summary>
    [Fact]
    public void AMovedNodeSetsItsLinkSwingingToAndFroUntilItDiesDown()
    {
        using var bench = new Bench { Swing = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
        bench.Settle();
        Vector2 move = new(70, 0);
        bench.MoveNode(2, move);

        float most = 0f;
        int visible = 0, signs = 0, lastSign = 0, settledAt = -1;
        for (int frame = 0; frame < Long; frame++)
        {
            bench.Frame(Rest);
            float swing = bench.SwingOf(1);
            most = MathF.Max(most, swing);
            if (swing > 0.5f) visible++;
            if (swing == 0f)
            {
                settledAt = frame;
                break;
            }
            float along = Vector2.Dot(bench.Rope(1).Offsets[8], move);
            int sign = MathF.Sign(along);
            if (sign != 0 && sign != lastSign)
            {
                signs++;
                lastSign = sign;
            }
        }
        Assert.True(most > 15f, $"it swung only {most} px");
        Assert.True(signs >= 3, $"its middle crossed the curve {signs - 1} times: it lags, but doesn't swing");
        Assert.True(visible > 40, $"it swung visibly for {visible} frames only");
        Assert.True(settledAt > 0, "it never came to rest");
        Assert.Equal(0f, bench.SwingOf(1));
    }

    /// <summary>A taut link (no slack, or one that is no number) has nothing
    /// to swing: a moved node leaves it drawn as imnodes draws it.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(float.NaN)]
    public void ATautLinkDoesNotSwing(float slack)
    {
        using var bench = new Bench { Capture = true, Swing = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = slack });
        bench.Settle();
        bench.MoveNode(2, new Vector2(0, 90));
        bench.Frame(Rest);
        bench.Frame(Rest);
        Assert.Equal(0f, bench.SwingOf(1));
        var tight = Piece([bench.OutPin(1), bench.InPin(2)], 0, Vector2.UnitX, 0f);
        Assert.True(bench.NearestDrawn(LinkColour, OnPolyline(tight, 0.5f)) < OnTheCurve, "it is not drawn tight");
    }

    // ----- the same picture every time -----

    /// <summary>The same frames give the same picture, vertex for vertex,
    /// frame after frame of a swing.</summary>
    [Fact]
    public void TheSameFramesGiveTheSamePictureEveryTime()
    {
        using var first = new Bench { Capture = true, MiniMap = true, Swing = true, StyleSlack = Slack };
        using var second = new Bench { Capture = true, MiniMap = true, Swing = true, StyleSlack = Slack };
        Scene(first, Slack);
        Scene(second, Slack);
        for (int frame = 0; frame < 40; frame++)
        {
            if (frame % 10 == 0)
            {
                first.MoveNode(2, new Vector2(25, -15));
                second.MoveNode(2, new Vector2(25, -15));
            }
            first.Frame(Rest);
            second.Frame(Rest);
            Assert.Equal(first.Vertices, second.Vertices);
        }
        Assert.True(first.SwingOf(1) > 0f, "nothing swung");
    }

    /// <summary>The ropes step by the IO's step, never by ImGui's measured
    /// frame time: frames that take a seventh of a second draw what frames
    /// of a sixtieth do.</summary>
    [Fact]
    public void ImGuisFrameTimeDoesNotPaceTheSwing()
    {
        using var sixtieth = new Bench { Capture = true, Swing = true, StyleSlack = Slack };
        using var seventh = new Bench { Capture = true, Swing = true, StyleSlack = Slack, DeltaTime = 1f / 7f };
        Scene(sixtieth, Slack);
        Scene(seventh, Slack);
        sixtieth.MoveNode(2, new Vector2(60, 30));
        seventh.MoveNode(2, new Vector2(60, 30));
        for (int frame = 0; frame < 30; frame++)
        {
            sixtieth.Frame(Rest);
            seventh.Frame(Rest);
            Assert.Equal(sixtieth.Vertices, seventh.Vertices);
        }
        Assert.True(sixtieth.SwingOf(1) > 0f, "nothing swung");
    }

    /// <summary>The IO's step paces the swing: no step holds every swing
    /// still (a moved node's link rests on its new curve at once, and one
    /// swinging keeps its place frame after frame), and a step twice as long
    /// settles a swing in about half the frames.</summary>
    [Fact]
    public void TheStepPacesTheSwing()
    {
        using (var held = new Bench { Swing = true, SwingStep = 0f })
        {
            held.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
            held.Settle();
            held.MoveNode(2, new Vector2(70, 0));
            held.Frame(Rest);
            Assert.Equal(0f, held.SwingOf(1));
        }

        using (var frozen = new Bench { Swing = true })
        {
            frozen.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
            frozen.Settle();
            frozen.MoveNode(2, new Vector2(70, 0));
            for (int i = 0; i < 6; i++) frozen.Frame(Rest);
            frozen.SwingStep = 0f;
            frozen.Frame(Rest);
            Vector2[] before = frozen.Rope(1).Offsets[..NodeEditor.RopePointsPerPiece];
            for (int i = 0; i < 20; i++) frozen.Frame(Rest);
            Assert.True(frozen.SwingOf(1) > 5f, "the held swing died down");
            Assert.Equal(before, frozen.Rope(1).Offsets[..NodeEditor.RopePointsPerPiece]);
        }

        int FramesToRest(float step)
        {
            using var bench = new Bench { Swing = true, SwingStep = step };
            bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
            bench.Settle();
            bench.MoveNode(2, new Vector2(70, 0));
            for (int frame = 1; frame <= Long; frame++)
            {
                bench.Frame(Rest);
                if (bench.SwingOf(1) == 0f) return frame;
            }
            return Long;
        }
        int sixtieth = FramesToRest(1f / 60f), thirtieth = FramesToRest(1f / 30f);
        Assert.True(sixtieth > 60 && sixtieth < Long, $"at 1/60 s it rested after {sixtieth} frames");
        Assert.InRange(thirtieth / (float)sixtieth, 0.35f, 0.65f);
    }

    // ----- knots that never swing -----

    /// <summary>A bent link swings piece by piece and never leaves its point
    /// or its pins: every frame of the swing the curve passes through all
    /// three, and the piece whose far knot moved swings most.</summary>
    [Fact]
    public void ABentLinkSwingsPieceByPieceAndNeverLeavesItsPointOrPins()
    {
        using var bench = new Bench { Capture = true, Swing = true };
        bench.Settle();
        Vector2 point = 0.5f * (bench.OutPin(1) + bench.InPin(2)) + new Vector2(0, -20);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack, Points = { bench.ToGrid(point) } });
        bench.Settle();
        bench.MoveNode(2, new Vector2(40, 80));

        float nearReach = 0f, farReach = 0f;
        for (int frame = 0; frame < 30; frame++)
        {
            bench.Frame(Rest);
            Assert.True(bench.NearestDrawn(LinkColour, point) < OnTheCurve, $"frame {frame}: the curve left its point");
            Assert.True(bench.NearestDrawn(LinkColour, bench.OutPin(1)) < OnTheCurve, $"frame {frame}: the curve left its output");
            Assert.True(bench.NearestDrawn(LinkColour, bench.InPin(2)) < OnTheCurve, $"frame {frame}: the curve left its input");
            nearReach = MathF.Max(nearReach, bench.Rope(1).Reach[0]);
            farReach = MathF.Max(farReach, bench.Rope(1).Reach[1]);
        }
        Assert.True(farReach > 10f, $"the moved piece swung only {farReach} px");
        Assert.True(farReach > 2f * nearReach, $"the still piece swung {nearReach} px, the moved one {farReach}");
    }

    /// <summary>
    /// A branch hangs from a moving point on its trunk: with the trunk's
    /// point dragged (a sharp, lopsided corner, as a straight scene can't
    /// tell the candidate places apart), trunk and branch both swing, and
    /// every frame both pass through the dot, which stays on the point.
    /// </summary>
    [Fact]
    public void ABranchSwingsFromAMovingPointOnItsTrunkAndBothKeepToTheDot()
    {
        using var bench = new Bench { Capture = true, Swing = true };
        bench.Settle();
        Vector2 dot = bench.OutPin(1) + new Vector2(0, 60);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Slack = Slack, Points = { bench.ToGrid(dot) } });
        bench.Cables.Add(new Cable { Id = 2, Start = Out(1), End = In(2), Colour = BranchColour, Slack = Slack, Junction = new LinkJunction(1, 0) });
        bench.Settle();
        Assert.True(bench.Hangs(2));

        // A press on the point drags it.
        bench.Frame(dot);
        bench.Frame(dot, left: true);
        float trunkMost = 0f, branchMost = 0f;
        for (int frame = 1; frame <= 24; frame++)
        {
            Vector2 at = dot + new Vector2(6 * frame, 4 * frame);
            Vector2 drawnDot = bench.ToScreen(bench.Cables[0].Points[0]); // as submitted this frame
            bench.Frame(at, left: frame < 24);
            if (frame > 2)
            {
                // The trunk (selected by the press on its point, whose marker
                // covers the dot) ends both its pieces on the dot, and is
                // drawn where it swings just clear of the marker.
                var into = bench.DrawnPiece(1, 0);
                var outOf = bench.DrawnPiece(1, 1);
                Assert.True(Vector2.Distance(At(into, 1f), drawnDot) < 0.01f && Vector2.Distance(At(outOf, 0f), drawnDot) < 0.01f, $"frame {frame}: the trunk's pieces do not meet on the dot");
                foreach (Vector2 near in new[] { AwayFrom(into, 1f, 7f), AwayFrom(outOf, 0f, 7f) })
                {
                    Assert.True(bench.NearestDrawn(SelectedColour, near) < OnTheCurve, $"frame {frame}: the trunk is not drawn where it swings by the dot");
                }
                Assert.True(bench.NearestDrawn(BranchColour, drawnDot) < OnTheCurve, $"frame {frame}: the branch left its dot");
            }
            trunkMost = MathF.Max(trunkMost, bench.SwingOf(1));
            branchMost = MathF.Max(branchMost, bench.SwingOf(2));
        }
        Assert.True(Vector2.Distance(bench.ToScreen(bench.Cables[0].Points[0]), dot) > 100f, "the point was not dragged");
        Assert.True(trunkMost > 5f, $"the trunk swung only {trunkMost} px");
        Assert.True(branchMost > 5f, $"the branch swung only {branchMost} px");
    }

    /// <summary>A loose link swings between its pin and its free end, whose
    /// plug stays put: a moved start node sets it swinging, and every frame
    /// the plug is at the end and the curve reaches it.</summary>
    [Fact]
    public void ALooseLinkSwingsBetweenItsPinAndItsPlugWhichStaysPut()
    {
        using var bench = new Bench { Capture = true, Swing = true };
        bench.Settle();
        Vector2 end = bench.OutPin(1) + new Vector2(260, 40);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = -1, LooseEnd = bench.ToGrid(end), Slack = Slack });
        bench.Settle();
        bench.MoveNode(1, new Vector2(-30, 60));
        float most = 0f;
        for (int frame = 0; frame < 20; frame++)
        {
            bench.Frame(Rest);
            Assert.True(bench.CountIn(LinkColour, end + new Vector2(-6, -4), end + new Vector2(6, 4)) > 0, $"frame {frame}: no plug at the end");
            most = MathF.Max(most, bench.SwingOf(1));
        }
        Assert.True(most > 5f, $"it swung only {most} px");
    }

    // ----- its feel, and what wakes it -----

    /// <summary>
    /// It swings in about its period (<see cref="ImPatchStyle.LinkSwingPeriod"/>,
    /// 0.8 s; a little less, as its spacing stiffens it): with node 2 moved
    /// down, its middle swings across the still curve and back in about 40
    /// frames of 1/60 s, and with the period doubled in nearly twice as many.
    /// (A sideways move mostly sets the rope's length ringing, which its
    /// spacing passes pace, not the period.)
    /// </summary>
    [Fact]
    public void ItSwingsToAndFroInAboutItsPeriod()
    {
        int normal = FullSwingFrames(0.8f), slow = FullSwingFrames(1.6f);
        Assert.InRange(normal, 30, 52);
        Assert.InRange(slow / (float)normal, 1.5f, 2.2f);
    }

    /// <summary>The frames from the middle's first crossing of the still
    /// curve to its third (one full swing), with node 2 moved down; -1 if it
    /// rests first.</summary>
    private static int FullSwingFrames(float period)
    {
        using var bench = new Bench { Swing = true };
        bench.Style.LinkSwingPeriod = period;
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
        bench.Settle();
        Vector2 move = new(0, 110);
        bench.MoveNode(2, move);
        int lastSign = 0, crossings = 0, first = -1;
        for (int frame = 0; frame < Long; frame++)
        {
            bench.Frame(Rest);
            if (bench.SwingOf(1) == 0f) break;
            int sign = MathF.Sign(Vector2.Dot(bench.Rope(1).Offsets[8], move));
            if (sign == 0 || sign == lastSign) continue;
            if (lastSign != 0)
            {
                crossings++;
                if (crossings == 1) first = frame;
                if (crossings == 3) return frame - first;
            }
            lastSign = sign;
        }
        return -1;
    }

    /// <summary>It comes to rest only once it has all but stopped: the frame
    /// before it rests, it swings by a fraction of a pixel.</summary>
    [Fact]
    public void ItRestsOnlyOnceItHasAllButStopped()
    {
        using var bench = new Bench { Swing = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
        bench.Settle();
        bench.MoveNode(2, new Vector2(70, 0));
        float last = 0f;
        for (int frame = 0; frame < Long; frame++)
        {
            bench.Frame(Rest);
            float swing = bench.SwingOf(1);
            if (swing == 0f) break;
            last = swing;
        }
        Assert.Equal(0f, bench.SwingOf(1));
        Assert.InRange(last, 1e-6f, 0.2f);
    }

    /// <summary>
    /// Every link comes to rest, wherever its ends are: 216 loose links in a
    /// fan all round their pins, near and far, at four slacks and bent,
    /// shaken at a 144 Hz, a 60 Hz and a 20 Hz step. A link that doubles back (its input
    /// to the left of its output) can have its rope fold a little beside the
    /// curve, its spacing holding it there against its spring: stopped, a
    /// few pixels off, it swung for good, and an app that redraws while a
    /// link swings never stopped drawing.
    /// </summary>
    [Theory]
    [InlineData(0.05f, false)]
    [InlineData(0.11f, false)]
    [InlineData(0.11f, true)]
    [InlineData(0.15f, false)]
    [InlineData(0.25f, true)]
    public void EveryLinkComesToRestWhereverItsEndsAre(float slack, bool bent)
    {
        foreach (int stepsPerSecond in new[] { 144, 60, 20 })
        {
            using Bench bench = ShakenFan(slack, bent, stepsPerSecond);
            for (int frame = 0; frame < 8 * stepsPerSecond; frame++) bench.Frame(Rest);
            Cable[] stuck = [.. bench.Cables.Where(c => bench.SwingOf(c.Id) > 0f)];
            Assert.True(stuck.Length == 0,
                $"{stuck.Length} of {bench.Cables.Count} links still swing after 8 s at {stepsPerSecond} steps a second, the first {(stuck.Length > 0 ? $"{bench.SwingOf(stuck[0].Id)} px off, moving {Fastest(bench.Rope(stuck[0].Id))} px a step" : "")}");
        }
    }

    /// <summary>However far from the grid's origin a link lies, it comes to
    /// rest. There a float is so coarse that a slow rope's damping is lost to
    /// rounding, and it swung on for good.</summary>
    [Theory]
    [InlineData(3_000)]
    [InlineData(30_000)]
    [InlineData(1_000_000)]
    public void EveryLinkComesToRestHoweverFarOut(int away)
    {
        foreach (int stepsPerSecond in new[] { 144, 60 })
        {
            using Bench bench = ShakenFan(0.11f, bent: false, stepsPerSecond, new Vector2(away, 0.7f * away));
            for (int frame = 0; frame < 10 * stepsPerSecond; frame++) bench.Frame(Rest);
            int swinging = bench.Cables.Count(c => bench.SwingOf(c.Id) > 0f);
            Assert.True(swinging == 0, $"{swinging} of {bench.Cables.Count} links still swing after 10 s at {stepsPerSecond} steps a second, up to {bench.Cables.Max(c => bench.SwingOf(c.Id))} px off");
        }
    }

    /// <summary>A link left folded beside its curve is eased home: nearer
    /// every frame, by less than a pixel at a time, so nothing is seen to
    /// jump, and it then rests.</summary>
    [Fact]
    public void AFoldedLinkIsEasedHomeWithNoJump()
    {
        using Bench bench = ShakenFan(0.11f, bent: false, 60);
        int id = UntilOneIsEasedHome(bench);
        float off = bench.SwingOf(id), from = off;
        Assert.True(off > 0.2f, $"it was only {off} px off");
        for (int frame = 0; off > 0f; frame++)
        {
            Assert.True(frame < 60, $"it is still {off} px off after a second");
            bench.Frame(Rest);
            float next = bench.SwingOf(id);
            Assert.InRange(off - next, 1e-4f, 0.8f);
            off = next;
        }
        Assert.True(from < 5f, $"a link was eased home from {from} px off");
    }

    /// <summary>
    /// A link swinging freely is never cut short: at any period, and damped
    /// so heavily that it only creeps back, no more than half a pixel or so
    /// is left to ease home.
    /// </summary>
    [Theory]
    [InlineData(0.8f, 0.3f, 60)]
    [InlineData(0.8f, 0.3f, 144)]
    [InlineData(3f, 1.5f, 60)]
    [InlineData(8f, 4f, 60)]
    [InlineData(8f, 0.3f, 60)]
    public void AFreeSwingIsNotCutShort(float period, float fade, int stepsPerSecond)
    {
        using var bench = new Bench { Swing = true, SwingStep = 1f / stepsPerSecond, StyleSlack = Slack };
        bench.Style.LinkSwingPeriod = period;
        bench.Style.LinkSwingFade = fade;
        Scene(bench, Slack);
        bench.MoveNode(2, new Vector2(-10, 80));
        bench.MoveNode(3, new Vector2(20, -60));
        bench.Frame(Rest);
        Assert.True(bench.SwingOf(1) > 10f, $"it swings only {bench.SwingOf(1)} px");
        float before = 0f;
        for (int frame = 0; bench.AnySwinging(1, 2, 3, 4); frame++)
        {
            Assert.True(frame < 25 * period * stepsPerSecond, "the links never came to rest");
            for (int id = 1; id <= 4; id++)
            {
                if (bench.Rope(id).Homing) before = MathF.Max(before, bench.SwingOf(id));
            }
            bench.Frame(Rest);
        }
        Assert.True(before < 0.6f, $"a free swing was eased home from {before} px");
    }

    /// <summary>Its node moved, a link being eased home swings again as any
    /// other does.</summary>
    [Fact]
    public void ALinkBeingEasedHomeSwingsAgainWhenItsNodeMoves()
    {
        using Bench bench = ShakenFan(0.11f, bent: false, 60);
        int id = UntilOneIsEasedHome(bench);
        bench.MoveNode(2, new Vector2(0, 60));
        bench.Frame(Rest);
        LinkRope rope = bench.Rope(id);
        Assert.False(rope.Homing);
        int frames = 0, signs = 0, last = 0;
        for (; bench.SwingOf(id) > 0f && frames < Long; frames++)
        {
            int sign = MathF.Sign(rope.Offsets[8].Y);
            if (sign != 0 && sign != last) signs++;
            if (sign != 0) last = sign;
            bench.Frame(Rest);
        }
        Assert.True(signs >= 3, $"its middle crossed its curve {signs - 1} times in {frames} frames: it doesn't swing");
        Assert.InRange(frames, 40, Long - 1);
    }

    /// <summary>Frames until a link is being eased home from where it is
    /// folded: which.</summary>
    private static int UntilOneIsEasedHome(Bench bench)
    {
        for (int frame = 0; frame < Long; frame++)
        {
            foreach (Cable cable in bench.Cables)
            {
                if (bench.Rope(cable.Id).Homing && bench.SwingOf(cable.Id) > 0.2f) return cable.Id;
            }
            bench.Frame(Rest);
        }
        throw new InvalidOperationException("no link was eased home");
    }

    private static Bench ShakenFan(float slack, bool bent, int stepsPerSecond, Vector2 away = default)
    {
        var bench = new Bench { Swing = true, SwingStep = 1f / stepsPerSecond };
        bench.MoveNode(2, away);
        bench.Pan(-away);
        bench.Settle();
        Vector2 pin = bench.ToGrid(bench.OutPin(2));
        for (int x = -8; x <= 9; x++)
        {
            for (int y = -6; y <= 5; y++)
            {
                var end = new Vector2(x * 47 + 3, y * 53 + 5);
                var cable = new Cable { Id = 1000 + bench.Cables.Count, Start = Out(2), LooseEnd = pin + end, Slack = slack };
                if (bent) cable.Points.Add(pin + 0.4f * end + new Vector2(30, -20));
                bench.Cables.Add(cable);
            }
        }
        bench.Settle();
        bench.ShakeNext = true;
        bench.Frame(Rest);
        Assert.True(bench.Cables.Count(c => bench.SwingOf(c.Id) > 1f) > 150, "the shake set too few links swinging to tell");
        return bench;
    }

    /// <summary>The furthest any of a rope's points moved in its last
    /// step.</summary>
    private static float Fastest(LinkRope rope)
    {
        float fastest = 0f;
        for (int k = 0; k < rope.Pieces * NodeEditor.RopePointsPerPiece; k++)
            fastest = MathF.Max(fastest, Vector2.DistanceSquared(rope.Positions[k], rope.Previous[k]));
        return MathF.Sqrt(fastest);
    }

    /// <summary>A link at rest wakes at a small move of its node (2 px),
    /// swinging a little, and at a change of its slack, swinging as it drops
    /// to its new hang; either way it settles again.</summary>
    [Theory]
    [InlineData("move")]
    [InlineData("slack")]
    public void ASmallMoveOrASlackChangeWakesALinkAtRest(string change)
    {
        using var bench = new Bench { Swing = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
        bench.Settle();
        if (change == "move") bench.MoveNode(2, new Vector2(0, 2));
        else bench.Cables[0].Slack = 2f * Slack;
        bench.Frame(Rest);
        float swing = bench.SwingOf(1);
        Assert.True(swing > 0f, $"a {change} left it at rest");
        if (change == "move") Assert.True(swing < 3f, $"a 2 px move swung it {swing} px");
        for (int frame = 0; frame < Long && bench.SwingOf(1) > 0f; frame++) bench.Frame(Rest);
        Assert.Equal(0f, bench.SwingOf(1));
    }

    /// <summary>A step changed mid-swing carries each point's last move
    /// over, rescaled to the new step: halved, the next move is about half
    /// the last (unscaled it would be the whole of it, and the swing twice as
    /// fast).</summary>
    [Theory]
    [InlineData(8)]
    [InlineData(12)]
    public void AStepChangedMidSwingCarriesTheSwingOverRescaled(int frames)
    {
        using var bench = new Bench { Swing = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
        bench.Settle();
        bench.MoveNode(2, new Vector2(0, 110));
        for (int i = 0; i < frames; i++) bench.Frame(Rest);
        Vector2 a = bench.Rope(1).Positions[8];
        bench.Frame(Rest);
        Vector2 b = bench.Rope(1).Positions[8];
        bench.SwingStep = 1f / 120f;
        bench.Frame(Rest);
        Vector2 c = bench.Rope(1).Positions[8];
        float before = Vector2.Distance(a, b), after = Vector2.Distance(b, c);
        Assert.True(before > 2f, $"it moved only {before} px a step");
        Assert.InRange(after / before, 0.35f, 0.8f);
    }

    /// <summary>A step longer than a twentieth of a second (a hitch, a window
    /// dragged) is taken as a twentieth.</summary>
    [Fact]
    public void AStepOverATwentiethOfASecondIsTakenAsATwentieth()
    {
        Vector2[] twentieth = OffsetsAfter(1f / 20f), second = OffsetsAfter(1f);
        Assert.True(twentieth.Max(o => o.Length()) > 5f, "too small a swing to tell");
        Assert.Equal(twentieth, second);

        static Vector2[] OffsetsAfter(float step)
        {
            using var bench = new Bench { Swing = true, SwingStep = step };
            bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
            bench.Settle();
            bench.MoveNode(2, new Vector2(0, 110));
            for (int i = 0; i < 6; i++) bench.Frame(Rest);
            return bench.Rope(1).Offsets[..NodeEditor.RopePointsPerPiece];
        }
    }

    /// <summary>The rope keeps about its length as it swings, its spacing
    /// along the curve held: with node 2 moved well down, the drawn piece is
    /// never a fifth longer, nor a tenth shorter, than the curve it hangs in
    /// still (springs alone would stretch it further).</summary>
    [Fact]
    public void TheRopeKeepsAboutItsLengthAsItSwings()
    {
        using var bench = new Bench { Swing = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
        bench.Settle();
        bench.MoveNode(2, new Vector2(0, 110));
        float shortest = float.MaxValue, longest = 0f;
        for (int frame = 0; frame < 120 && (frame == 0 || bench.SwingOf(1) > 0f); frame++)
        {
            bench.Frame(Rest);
            if (bench.SwingOf(1) == 0f) break;
            float ratio = ArcLength(bench.DrawnPiece(1, 0)) / ArcLength(bench.StillPiece(1, 0));
            shortest = MathF.Min(shortest, ratio);
            longest = MathF.Max(longest, ratio);
        }
        Assert.True(longest > 1f, "it never swung");
        Assert.True(longest < 1.2f && shortest > 0.9f, $"its length ran from {shortest} to {longest} of its length still");
    }

    /// <summary>A link with more pieces than a rope first has room for (six
    /// points, seven pieces) swings, its rope grown, every knot pinned.</summary>
    [Fact]
    public void ALinkWithManyPointsSwingsItsRopeGrown()
    {
        using var bench = new Bench { Swing = true };
        bench.Settle();
        Vector2 a = bench.OutPin(1), b = bench.InPin(2);
        var cable = new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack };
        for (int k = 1; k <= 6; k++) cable.Points.Add(bench.ToGrid(Vector2.Lerp(a, b, k / 7f) + new Vector2(0, k % 2 == 0 ? 20 : -20)));
        bench.Cables.Add(cable);
        bench.Settle();
        bench.MoveNode(2, new Vector2(0, 90));
        for (int i = 0; i < 3; i++) bench.Frame(Rest);
        LinkRope rope = bench.Rope(1);
        Assert.Equal(7, rope.Pieces);
        Assert.True(rope.Reach[6] > 1f, $"the last piece swings only {rope.Reach[6]} px");
        Assert.Equal(bench.ToScreen(cable.Points[5]), At(bench.DrawnPiece(1, 6), 0f));
    }

    // ----- found where it is drawn -----

    /// <summary>
    /// A link held mid-swing (the step set to 0, so it keeps its place): its
    /// curve as drawn, its curve as it hangs still, and the middle of each.
    /// The node it hangs to moved down a long way a few frames ago, so the
    /// swinging middle is well above the still one.
    /// </summary>
    private static (NodeEditor.CubicBezier Drawn, NodeEditor.CubicBezier Still) HeldMidSwing(Bench bench, string kind, int frames = 5)
    {
        bench.Settle();
        Vector2 a = bench.OutPin(1), b = bench.InPin(2), middle = 0.5f * (a + b);
        var cable = new Cable { Id = 1, Start = Out(1), End = kind == "loose" ? -1 : In(2), Slack = Slack };
        if (kind == "loose") cable.LooseEnd = bench.ToGrid(b - new Vector2(40, 0)); // its plug on empty canvas, clear of node 2's pin
        if (kind == "bent") cable.Points.Add(bench.ToGrid(middle));
        bench.Cables.Add(cable);
        bench.Settle();
        if (kind == "loose")
        {
            bench.MoveNode(1, new Vector2(0, 110));
        }
        else
        {
            bench.MoveNode(2, new Vector2(0, 110));
        }
        for (int i = 0; i < frames; i++) bench.Frame(Rest);
        bench.SwingStep = 0f;
        bench.Frame(Rest);
        Assert.True(bench.SwingOf(1) > 0f, "nothing swings");
        int piece = kind == "bent" ? 1 : 0;
        return (bench.DrawnPiece(1, piece), bench.StillPiece(1, piece));
    }

    /// <summary>A swinging link is hovered where it is drawn, not where it
    /// hangs still, well over the hover distance away.</summary>
    [Theory]
    [InlineData("plain")]
    [InlineData("bent")]
    [InlineData("loose")]
    public void ASwingingLinkIsHoveredWhereItIsDrawn(string kind)
    {
        using var bench = new Bench { Swing = true };
        var (drawn, still) = HeldMidSwing(bench, kind);
        Vector2 there = At(drawn, 0.5f), stillThere = At(still, 0.5f);
        float hover = bench.Style.LinkHoverDistance;
        Assert.True(DistanceTo(drawn, stillThere) > hover + 3f, $"the swing is too small to tell ({kind})");
        bench.Frame(there);
        Assert.True(bench.LinkHovered && bench.HoveredLink == 1, $"not hovered where it is drawn ({kind})");
        bench.Frame(stillThere);
        Assert.False(bench.LinkHovered, $"hovered where it hangs still ({kind})");
    }

    /// <summary>The box selector takes a swinging link where it is drawn: a
    /// small box round its swinging middle, clear of the curve it hangs in
    /// still, takes it; once every link is settled
    /// (<see cref="NodeEditor.SettleLinks"/>) the same box misses it.</summary>
    [Theory]
    [InlineData("plain")]
    [InlineData("bent")]
    [InlineData("loose")]
    public void TheBoxSelectorTakesASwingingLinkWhereItIsDrawn(string kind)
    {
        using var bench = new Bench { Swing = true };
        var (drawn, still) = HeldMidSwing(bench, kind);
        Vector2 there = At(drawn, 0.5f);
        Vector2 from = there + new Vector2(-20, -16), to = there + new Vector2(20, 6);
        Assert.True(DistanceTo(still, there) > 30f, $"the swing is too small to tell ({kind})");
        bench.Box(from, to);
        Assert.True(bench.LinkSelected(1), $"the box round its swinging middle missed it ({kind})");

        bench.SettleNext = true;
        bench.Frame(Rest);
        Assert.Equal(0f, bench.SwingOf(1));
        bench.Box(from, to);
        Assert.False(bench.LinkSelected(1), $"the box took it where it no longer swings ({kind})");
    }

    /// <summary>A double-click on a swinging link adds a point where it is
    /// drawn, under the pointer; the link, its knots changed, then rests on
    /// its curve through the new point.</summary>
    [Fact]
    public void ADoubleClickAddsAPointWhereTheLinkIsDrawnAndItRestsThroughIt()
    {
        using var bench = new Bench { Swing = true };
        var (drawn, _) = HeldMidSwing(bench, "plain");
        Vector2 there = OnPolyline(drawn, 0.5f);
        bench.DoubleClick(there);
        LinkPointEdit added = Assert.Single(bench.AllEdits);
        Assert.Equal(LinkPointEditKind.Added, added.Kind);
        Vector2 at = bench.ToScreen(added.Position);
        Assert.True(Vector2.Distance(at, there) < 1.5f, $"added at {at}, the link is drawn through {there}");
        bench.Frame(Rest);
        Assert.Equal(0f, bench.SwingOf(1));
    }

    /// <summary>An Alt+press on a swinging link begins a branch from a point
    /// where the link is drawn under the pointer.</summary>
    [Fact]
    public void ABranchBegunOnASwingingLinkHangsFromAPointWhereItIsDrawn()
    {
        using var bench = new Bench { Swing = true };
        var (drawn, _) = HeldMidSwing(bench, "plain");
        Vector2 press = OnPolyline(drawn, 0.4f);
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

    /// <summary>A label sits on the middle of its link as the link
    /// swings.</summary>
    [Fact]
    public void ALabelSitsOnTheMiddleOfTheLinkAsItSwings()
    {
        using var bench = new Bench { Swing = true };
        bench.Settle();
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack, Label = "16" });
        bench.Settle();
        bench.MoveNode(2, new Vector2(0, 110));
        for (int i = 0; i < 5; i++) bench.Frame(Rest);
        var drawn = bench.DrawnPiece(1, 0);
        var still = bench.StillPiece(1, 0);
        Vector2 expected = DrawnMiddle(drawn);
        Assert.True(Vector2.Distance(expected, DrawnMiddle(still)) > 10f, "the swing is too small to tell");
        Vector2 centre = bench.LabelCentre(1);
        Assert.True(Vector2.Distance(centre, expected) < 1.2f, $"label at {centre}, the swinging middle is {expected}");
    }

    /// <summary>
    /// A swinging link's label stays on the piece that is longest at rest,
    /// even while the swing makes another piece the longer: it never hops
    /// from piece to piece. Here the short first piece, its far knot moved,
    /// swings long, and the label stays on the second.
    /// </summary>
    [Fact]
    public void ASwingingLabelKeepsToThePieceLongestAtRest()
    {
        using var bench = new Bench { Swing = true };
        bench.Settle();
        Vector2 point = Vector2.Lerp(bench.OutPin(1), bench.InPin(2), 0.44f);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack, Label = "16", Points = { bench.ToGrid(point) } });
        bench.Settle();
        bench.MoveNode(1, new Vector2(0, 60));
        bool swungLonger = false;
        var log = new System.Text.StringBuilder();
        for (int frame = 0; frame < 30 && !swungLonger; frame++)
        {
            bench.Frame(Rest);
            float first = ArcLength(bench.DrawnPiece(1, 0)), second = ArcLength(bench.DrawnPiece(1, 1));
            float firstStill = ArcLength(bench.StillPiece(1, 0)), secondStill = ArcLength(bench.StillPiece(1, 1));
            log.Append($" [{first:F0}/{second:F0} still {firstStill:F0}/{secondStill:F0}]");
            if (first > second + 2f && firstStill < secondStill)
            {
                swungLonger = true;
                Vector2 expected = DrawnMiddle(bench.DrawnPiece(1, 1));
                Vector2 centre = bench.LabelCentre(1);
                Assert.True(Vector2.Distance(centre, expected) < 1.2f, $"label at {centre}, the piece longest at rest has its middle at {expected}");
            }
        }
        Assert.True(swungLonger, "the scene never swung the first piece longer than the second:" + log);
    }

    /// <summary>The minimap draws a swinging link where it swings, scaled:
    /// one with no points, a bent one, and a loose one.</summary>
    [Theory]
    [InlineData("plain")]
    [InlineData("bent")]
    [InlineData("loose")]
    public void TheMiniMapDrawsTheLinkAsItSwings(string kind)
    {
        using var bench = new Bench { Capture = true, MiniMap = true, Swing = true };
        var (drawn, still) = HeldMidSwing(bench, kind);
        Vector2 there = bench.MiniMapSpace(At(drawn, 0.5f)), stillThere = bench.MiniMapSpace(At(still, 0.5f));
        Assert.True(Vector2.Distance(there, stillThere) > 4f, $"the minimap can't tell them apart ({kind})");
        float toDrawn = bench.NearestDrawn(MiniMapLinkColour, there), toStill = bench.NearestDrawn(MiniMapLinkColour, stillThere);
        Assert.True(toDrawn < 2.5f, $"the minimap does not draw it swinging ({kind}): nearest {toDrawn} px to {there}, {toStill} px to {stillThere}");
        Assert.True(toStill > 3.5f, $"the minimap draws it still ({kind}): nearest {toStill} px");
    }

    /// <summary>
    /// A link moved wholesale (both its nodes, and its point, dragged down
    /// together, as a selection is) is left swinging well clear of the box
    /// round its curve's control points: it is hovered, and taken by the box
    /// selector, where it is drawn.
    /// </summary>
    [Theory]
    [InlineData("plain")]
    [InlineData("bent")]
    public void ALinkMovedWholesaleIsFoundWhereItSwingsClearOfItsCurve(string kind)
    {
        using var bench = new Bench { Swing = true };
        bench.Settle();
        var cable = new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack };
        if (kind == "bent") cable.Points.Add(bench.ToGrid(0.5f * (bench.OutPin(1) + bench.InPin(2)) + new Vector2(0, 30)));
        bench.Cables.Add(cable);
        bench.Settle();
        Vector2 down = new(0, 250);
        bench.MoveNode(1, down);
        bench.MoveNode(2, down);
        if (kind == "bent") cable.Points[0] += down;
        for (int i = 0; i < 5; i++) bench.Frame(Rest);
        bench.SwingStep = 0f;
        bench.Frame(Rest);
        Vector2 there = At(bench.DrawnPiece(1, 0), 0.5f);
        float top = MathF.Min(bench.OutPin(1).Y, kind == "bent" ? bench.ToScreen(cable.Points[0]).Y : bench.InPin(2).Y);
        Assert.True(top - there.Y > 40f, $"it swings only {top - there.Y} px above its knots ({kind})");
        bench.Frame(there);
        Assert.True(bench.LinkHovered && bench.HoveredLink == 1, $"not hovered where it is drawn ({kind})");
        bench.Box(there + new Vector2(-20, -16), there + new Vector2(20, 6));
        Assert.True(bench.LinkSelected(1), $"the box round where it is drawn missed it ({kind})");
    }

    /// <summary>A swinging link is drawn where it swings, not where it hangs
    /// still: one with no points, and one running straight down from its
    /// output (which doesn't sag at all) moved sideways.</summary>
    [Theory]
    [InlineData("plain")]
    [InlineData("straight down")]
    public void ASwingingLinkIsDrawnWhereItSwings(string kind)
    {
        using var bench = new Bench { Capture = true, Swing = true };
        NodeEditor.CubicBezier drawn, still;
        if (kind == "plain")
        {
            (drawn, still) = HeldMidSwing(bench, "plain");
        }
        else
        {
            bench.Settle();
            bench.MoveNode(2, new Vector2(bench.OutPin(1).X - bench.InPin(2).X, bench.OutPin(1).Y + 200f - bench.InPin(2).Y));
            bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
            bench.Settle();
            Vector2 sideways = new(90, 0);
            bench.MoveNode(1, sideways);
            bench.MoveNode(2, sideways);
            for (int i = 0; i < 5; i++) bench.Frame(Rest);
            bench.SwingStep = 0f;
            bench.Frame(Rest);
            drawn = bench.DrawnPiece(1, 0);
            still = bench.StillPiece(1, 0);
            Assert.Equal(0f, still.Sag);
        }
        Vector2 there = At(drawn, 0.5f), stillThere = At(still, 0.5f);
        Assert.True(Vector2.Distance(there, stillThere) > 10f, $"the swing is too small to tell ({kind})");
        Assert.True(bench.NearestDrawn(LinkColour, there) < OnTheCurve, $"not drawn where it swings ({kind})");
        Assert.True(bench.NearestDrawn(LinkColour, stillThere) > OnTheCurve + 3f, $"drawn where it hangs still ({kind})");
    }

    // ----- the link being made, and swings handed on -----

    /// <summary>The link being made, dragged or held, swings behind the
    /// mouse, and is drawn where it swings.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLinkBeingMadeSwingsBehindTheMouse(bool held)
    {
        using var bench = new Bench { Capture = true, Hold = held, Swing = true, StyleSlack = Slack };
        bench.Settle();
        Vector2 pin = bench.OutPin(1);
        Vector2 target = new(MathF.Floor(pin.X + 250f), MathF.Floor(pin.Y + 80f));
        bench.Frame(pin);
        bench.Frame(pin, left: true);
        if (held)
        {
            bench.Frame(pin);
            Assert.True(bench.Held, "a click did not hold the link");
        }
        Assert.Equal(0f, bench.MadeSwing);
        bench.Frame(target, left: !held);
        bench.Frame(target, left: !held);
        Assert.True(bench.MadeSwing > 5f, $"the link being made swings only {bench.MadeSwing} px");

        var still = Piece([pin, target], 0, Vector2.UnitX, Slack);
        Assert.True(bench.NearestDrawn(MadeColour, OnPolyline(still, 0.5f)) > 4f, "the link being made is drawn still");
    }

    /// <summary>
    /// A link made by a drag swinging behind the mouse goes on swinging as
    /// the link it becomes (the app submits it from the next frame), and so
    /// does one left loose, one dragged from an input (made output first,
    /// its ends the other way round from the link being made), and one held
    /// by a click and made by a press on a pin; a link new to the editor
    /// otherwise starts at rest.
    /// </summary>
    [Theory]
    [InlineData("dragged")]
    [InlineData("loose")]
    [InlineData("dragged from an input")]
    [InlineData("held")]
    public void AMadeLinkGoesOnSwingingAsTheLinkItBecomes(string kind)
    {
        bool held = kind == "held", fromInput = kind == "dragged from an input", loose = kind == "loose";
        using var bench = new Bench { Swing = true, StyleSlack = Slack, AddMade = true, Hold = held };
        bench.Settle();
        Vector2 pin = fromInput ? bench.InPin(3) : bench.OutPin(1);
        Vector2 to = loose ? Empty : fromInput ? bench.OutPin(1) : bench.InPin(3);
        bench.Frame(pin);
        bench.Frame(pin, left: true);
        if (held)
        {
            bench.Frame(pin);
            Assert.True(bench.Held, "a click did not hold the link");
        }
        bench.Frame(to + new Vector2(0, -90), left: !held);
        bench.Frame(to, left: !held);
        bench.Frame(to, left: held); // a drag's release, or a held link's press
        Assert.True(loose ? bench.LeftLoose : bench.Created, $"not {(loose ? "left loose" : "made")} ({kind})");
        Cable made = bench.Cables[^1];
        bench.Frame(Rest);
        Assert.True(bench.SwingOf(made.Id) > 1f, $"the made link swings only {bench.SwingOf(made.Id)} px ({kind})");
    }

    /// <summary>A link pulled off its pin (Ctrl+press) mid-swing goes on
    /// swinging as the link being made; so does a loose link picked up by its
    /// plug.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALinkPulledOffOrPickedUpGoesOnSwinging(bool loose)
    {
        using var bench = new Bench { Swing = true, StyleSlack = Slack };
        var (drawn, _) = HeldMidSwing(bench, loose ? "loose" : "plain");
        Vector2 press = loose ? bench.ToScreen(bench.Cables[0].LooseEnd) : OnPolyline(drawn, 0.8f);
        bench.Frame(press, ctrl: !loose);
        bench.Frame(press, left: true, ctrl: !loose);
        Assert.True(bench.Destroyed, "nothing was pulled off or picked up");
        bench.Frame(press, left: true);
        Assert.True(bench.MadeSwing > 1f, $"the link being made swings only {bench.MadeSwing} px");
    }

    /// <summary>A link being made afresh starts at rest, even straight after
    /// one that swung was let go of on empty canvas and not taken up by the
    /// app.</summary>
    [Fact]
    public void ALinkBeingMadeAfreshStartsAtRest()
    {
        using var bench = new Bench { Swing = true, StyleSlack = Slack };
        bench.Settle();
        Vector2 pin = bench.OutPin(1);
        bench.Frame(pin);
        bench.Frame(pin, left: true);
        bench.Frame(Empty + new Vector2(0, -90), left: true);
        bench.Frame(Empty, left: true);
        Assert.True(bench.MadeSwing > 1f, $"the first link being made swings only {bench.MadeSwing} px");
        bench.Frame(Empty);
        Assert.True(bench.LeftLoose, "the first link was not left loose");
        bench.Frame(Rest);
        bench.Frame(Rest);
        Vector2 other = bench.OutPin(4);
        bench.Frame(other);
        bench.Frame(other, left: true);
        Assert.Equal(0f, bench.MadeSwing);
        bench.Frame(other, left: true);
        Assert.Equal(0f, bench.MadeSwing);
    }

    // ----- at rest -----

    /// <summary>A link new to the editor starts at rest, even beside a moving
    /// node, and so does every link turned on after its knots moved while
    /// swing was off.</summary>
    [Fact]
    public void NewLinksAndLinksTurnedOnStartAtRest()
    {
        using var bench = new Bench { Swing = true };
        bench.Settle();
        bench.MoveNode(2, new Vector2(30, 30));
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
        bench.Frame(Rest);
        Assert.Equal(0f, bench.SwingOf(1));
        bench.Frame(Rest);
        Assert.Equal(0f, bench.SwingOf(1));

        bench.Swing = false;
        bench.Frame(Rest);
        bench.MoveNode(2, new Vector2(60, 60));
        bench.Frame(Rest);
        bench.Swing = true;
        bench.Frame(Rest);
        bench.Frame(Rest);
        Assert.Equal(0f, bench.SwingOf(1));
    }

    /// <summary><see cref="NodeEditor.SettleLinks"/> rests every swing at
    /// once.</summary>
    [Fact]
    public void SettleLinksRestsEverySwingAtOnce()
    {
        using var bench = new Bench { Swing = true };
        Scene(bench, Slack);
        bench.MoveNode(2, new Vector2(60, 60));
        bench.MoveNode(1, new Vector2(-30, 30));
        bench.Frame(Rest);
        bench.Frame(Rest);
        Assert.True(bench.AnySwinging(1, 2, 3, 4));
        bench.SettleNext = true;
        bench.Frame(Rest);
        Assert.False(bench.AnySwinging(1, 2, 3, 4));
    }

    /// <summary>A link whose ends change (the app's id now names another
    /// link), or whose knots change in number (a point added), starts again
    /// at rest.</summary>
    [Theory]
    [InlineData("ends")]
    [InlineData("point")]
    public void ALinkWhoseEndsOrKnotsChangeStartsAgainAtRest(string change)
    {
        using var bench = new Bench { Swing = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
        bench.Settle();
        bench.MoveNode(2, new Vector2(60, 60));
        bench.Frame(Rest);
        bench.Frame(Rest);
        Assert.True(bench.SwingOf(1) > 1f);
        if (change == "ends") bench.Cables[0].End = In(3);
        else bench.Cables[0].Points.Add(bench.ToGrid(0.5f * (bench.OutPin(1) + bench.InPin(2))));
        bench.Frame(Rest);
        Assert.Equal(0f, bench.SwingOf(1));
    }

    /// <summary>A link taken away, and another added with the same pins under
    /// a new id (in the slot the first left), starts at rest: it doesn't take
    /// up the first one's swing.</summary>
    [Fact]
    public void ALinkAddedInPlaceOfAnotherStartsAtRest()
    {
        using var bench = new Bench { Swing = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
        bench.Settle();
        bench.MoveNode(2, new Vector2(0, 90));
        bench.Frame(Rest);
        bench.Frame(Rest);
        Assert.True(bench.SwingOf(1) > 1f);
        bench.Cables.Clear();
        bench.Frame(Rest);
        bench.Cables.Add(new Cable { Id = 7, Start = Out(1), End = In(2), Slack = Slack });
        bench.Frame(Rest);
        Assert.Equal(0f, bench.SwingOf(7));
    }

    /// <summary>A branch moved to another trunk, hanging from a point in the
    /// same place, starts again at rest.</summary>
    [Fact]
    public void ABranchMovedToAnotherTrunkStartsAgainAtRest()
    {
        using var bench = new Bench { Swing = true };
        bench.Settle();
        Vector2 point = Vector2.Lerp(bench.OutPin(1), bench.InPin(2), 0.4f) + new Vector2(0, 40);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack, Points = { bench.ToGrid(point) } });
        bench.Cables.Add(new Cable { Id = 2, Start = Out(1), End = In(3), Slack = Slack, Points = { bench.ToGrid(point) } });
        bench.Cables.Add(new Cable { Id = 3, Start = Out(1), End = In(4), Slack = Slack, Colour = BranchColour, Junction = new LinkJunction(1, 0) });
        bench.Settle();
        Assert.True(bench.Hangs(3));
        bench.MoveNode(4, new Vector2(40, 80));
        bench.Frame(Rest);
        bench.Frame(Rest);
        Assert.True(bench.SwingOf(3) > 1f, $"the branch swings only {bench.SwingOf(3)} px");
        bench.Cables[2].Junction = new LinkJunction(2, 0);
        bench.Frame(Rest);
        Assert.True(bench.Hangs(3));
        Assert.Equal(0f, bench.SwingOf(3));
    }

    // ----- the view -----

    /// <summary>
    /// A zoom the app makes by scaling its nodes' positions, carried
    /// (<see cref="NodeEditor.CarryLinkSwing"/>), sets nothing swinging; the
    /// same move uncarried does. A link already swinging, carried, keeps
    /// swinging, its swing scaled with it.
    /// </summary>
    [Fact]
    public void AZoomCarriedByTheAppSetsNothingSwingingAndKeepsASwingScaled()
    {
        foreach (bool carry in new[] { true, false })
        {
            using var bench = new Bench { Swing = true };
            bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
            bench.Cables.Add(new Cable { Id = 2, Start = Out(4), End = In(3), Slack = Slack, Colour = OtherColour });
            bench.Settle();
            bench.ScaleNodes(1.5f);
            bench.CarryNext = carry;
            bench.Frame(Rest);
            Assert.True((bench.SwingOf(1) == 0f) == carry, carry ? "a carried zoom swung the link" : "an uncarried move swung nothing");
            if (carry)
            {
                // The carry was for that frame only.
                bench.MoveNode(2, new Vector2(0, 60));
                bench.Frame(Rest);
                Assert.True(bench.SwingOf(1) > 0f, "a move after a carried zoom swung nothing");
            }
        }

        using var swinging = new Bench { Swing = true, SwingStep = 0f };
        swinging.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
        swinging.Settle();
        swinging.SwingStep = 1f / 60f;
        swinging.MoveNode(2, new Vector2(0, 80));
        for (int i = 0; i < 4; i++) swinging.Frame(Rest);
        swinging.SwingStep = 0f;
        swinging.Frame(Rest);
        float before = swinging.SwingOf(1);
        swinging.ScaleNodes(1.5f);
        swinging.CarryNext = true;
        swinging.Frame(Rest);
        float after = swinging.SwingOf(1);
        Assert.True(before > 5f, $"it swung only {before} px");
        Assert.InRange(after / before, 1.3f, 1.7f);
    }

    /// <summary>A pan moves the view, not the links: nothing swings.</summary>
    [Fact]
    public void APanSetsNothingSwinging()
    {
        using var bench = new Bench { Swing = true };
        Scene(bench, Slack);
        bench.Pan(new Vector2(-120, 70));
        bench.Frame(Rest);
        bench.Frame(Rest);
        Assert.False(bench.AnySwinging(1, 2, 3, 4));
    }

    // ----- a frame ImGui skips, and a shake -----

    /// <summary>The node padding the bench's nodes take: the style's
    /// default.</summary>
    private static Vector2 Padding => new ImPatchStyle().NodePadding;

    /// <summary>
    /// A frame ImGui skips (a display of no size, as a backend gives for a
    /// minimised window) measures every node as an empty box (its height its
    /// padding alone; ImGui's leftover extents can stretch its width), its
    /// pins drawn in to its top. That is no move: links at rest stay at rest
    /// through it and after it, plain, bent, branched and loose.
    /// </summary>
    [Fact]
    public void AFrameImGuiSkipsMovesNothingAndTheLinksStayAtRest()
    {
        using var bench = new Bench { Swing = true };
        Scene(bench, Slack);
        bench.Display = Vector2.Zero;
        bench.Frame(Rest);
        Assert.Equal(2f * Padding.Y, bench.Dimensions(1).Y);
        Assert.False(bench.AnySwinging(1, 2, 3, 4), "the skipped frame swung a link");
        bench.Display = new Vector2(800, 600);
        for (int i = 0; i < 4; i++)
        {
            bench.Frame(Rest);
            Assert.False(bench.AnySwinging(1, 2, 3, 4), $"a link swings {i + 1} frames after the skipped one");
        }
        Assert.True(bench.Dimensions(1).Y > 2f * Padding.Y, "the node never measured its content again");
    }

    /// <summary>A link swinging holds still through a frame ImGui skips, and
    /// swings on from there.</summary>
    [Fact]
    public void ASwingingLinkHoldsStillThroughAFrameImGuiSkips()
    {
        using var bench = new Bench { Swing = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
        bench.Settle();
        bench.MoveNode(2, new Vector2(0, 80));
        for (int i = 0; i < 3; i++) bench.Frame(Rest);
        Vector2[] before = (Vector2[])bench.Rope(1).Positions.Clone();
        float swing = bench.SwingOf(1);
        Assert.True(swing > 5f, $"it swings only {swing} px");
        bench.Display = Vector2.Zero;
        bench.Frame(Rest);
        Assert.Equal(before, bench.Rope(1).Positions);
        Assert.Equal(swing, bench.SwingOf(1));
        bench.Display = new Vector2(800, 600);
        bench.Frame(Rest);
        Assert.NotEqual(before, bench.Rope(1).Positions);
        Assert.True(bench.SwingOf(1) > 0f, "it stopped swinging");
    }

    /// <summary>
    /// <see cref="NodeEditor.ShakeLinks"/> sets every link that hangs
    /// swinging at once, as though its nodes had shrunk to their corners a
    /// moment ago: plain, bent, branched and loose alike (the branch least,
    /// as its dot stays put and its pin moves only up its node), while a taut
    /// link stays still. They swing visibly, then settle exactly as before.
    /// </summary>
    [Fact]
    public void ShakeLinksSetsEveryHangingLinkSwingingUntilItSettles()
    {
        using var shaken = new Bench { Capture = true, Swing = true };
        using var still = new Bench { Capture = true, Swing = true };
        foreach (Bench bench in new[] { shaken, still })
        {
            Scene(bench, Slack);
            bench.Cables.Add(new Cable { Id = 5, Start = Out(4), End = In(3), Slack = 0f, Colour = OtherColour });
            bench.Settle();
        }
        shaken.ShakeNext = true;
        shaken.Frame(Rest);
        still.Frame(Rest);
        for (int id = 1; id <= 4; id++)
        {
            float least = id == 3 ? 2f : 10f;
            Assert.True(shaken.SwingOf(id) > least, $"link {id} swings only {shaken.SwingOf(id)} px");
        }
        Assert.Equal(0f, shaken.SwingOf(5));
        Assert.NotEqual(still.Vertices, shaken.Vertices);

        int frames = 0;
        while (shaken.AnySwinging(1, 2, 3, 4))
        {
            Assert.True(++frames < Long, "the links never came to rest");
            shaken.Frame(Rest);
        }
        Assert.True(frames > 30, $"they settled after {frames} frames: no flail to speak of");
        shaken.Frame(Rest);
        still.Frame(Rest);
        Assert.Equal(still.Vertices, shaken.Vertices);
    }

    /// <summary>A shake, or a settle, asked for on a frame ImGui skips waits
    /// for the next frame laid out.</summary>
    [Fact]
    public void AShakeOrSettleAskedForOnAFrameImGuiSkipsWaitsForTheNext()
    {
        using var bench = new Bench { Swing = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
        bench.Settle();
        bench.Display = Vector2.Zero;
        bench.ShakeNext = true;
        bench.Frame(Rest);
        Assert.Equal(0f, bench.SwingOf(1));
        bench.Display = new Vector2(800, 600);
        bench.Frame(Rest);
        Assert.True(bench.SwingOf(1) > 5f, $"the shake waited, and swings only {bench.SwingOf(1)} px");

        bench.Display = Vector2.Zero;
        bench.SettleNext = true;
        bench.Frame(Rest);
        Assert.True(bench.SwingOf(1) > 0f, "a skipped frame settled the link");
        bench.Display = new Vector2(800, 600);
        bench.Frame(Rest);
        Assert.Equal(0f, bench.SwingOf(1));
    }

    /// <summary>A settle, or a carry, asked for in the same frame outweighs a
    /// shake: nothing swings. With swing off, a shake does nothing.</summary>
    [Theory]
    [InlineData("settle")]
    [InlineData("carry")]
    [InlineData("off")]
    public void ASettleACarryOrSwingOffOutweighsAShake(string with)
    {
        using var bench = new Bench { Swing = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Slack = Slack });
        bench.Settle();
        bench.ShakeNext = true;
        bench.SettleNext = with == "settle";
        bench.CarryNext = with == "carry";
        bench.Swing = with != "off";
        bench.Frame(Rest);
        bench.Swing = true;
        bench.Frame(Rest);
        Assert.Equal(0f, bench.SwingOf(1));
    }

    // ----- the cost -----

    /// <summary>
    /// The budget: a step of 500 swinging links of two pieces each (16,000
    /// rope points) takes under 8 ms here, half a frame at 60 Hz (median of
    /// 40 steps; measured about 3.6 ms in this Debug build, 2.7 ms in
    /// Release: some 5 µs a link), and links at rest cost much less than
    /// swinging ones, a comparison of their knots each (measured 0.07 ms for
    /// the 500). Each is timed in five windows of 40 steps, and the quietest
    /// window's median counts, so a busy machine (another heavy process, a
    /// slow clock) has to slow all five to fail it. Before each swinging
    /// window the node moves again, so every link swings all through it.
    /// </summary>
    [Fact]
    public void SwingingLinksStayWithinTheBudgetAndRestingOnesCostLittle()
    {
        const int Links = 500;
        const int Windows = 5;
        using var bench = new Bench { Swing = true };
        bench.Settle();
        Vector2 point = 0.5f * (bench.OutPin(1) + bench.InPin(2)) + new Vector2(0, -30);
        for (int id = 1; id <= Links; id++)
        {
            bench.Cables.Add(new Cable { Id = id, Start = Out(1), End = In(2), Slack = Slack, Points = { bench.ToGrid(point) } });
        }
        bench.Settle();

        double swinging = double.MaxValue;
        for (int window = 0; window < Windows; window++)
        {
            // There and back, so the node stays near where it began.
            float way = window % 2 == 0 ? 80f : -80f;
            bench.MoveNode(2, new Vector2(way, way));
            bench.Frame(Rest);
            bench.Frame(Rest);
            for (int id = 1; id <= Links; id++) Assert.True(bench.SwingOf(id) > 0f, $"link {id} doesn't swing (window {window})");

            swinging = Math.Min(swinging, bench.MedianStepMilliseconds(40));
            for (int id = 1; id <= Links; id++) Assert.True(bench.SwingOf(id) > 0f, $"link {id} came to rest while timed (window {window})");
        }

        bench.SettleNext = true;
        bench.Frame(Rest);
        Assert.False(bench.SwingOf(1) > 0f, "the links didn't settle");
        double resting = double.MaxValue;
        for (int window = 0; window < Windows; window++) resting = Math.Min(resting, bench.MedianStepMilliseconds(40));

        Assert.True(swinging < 8.0, $"a step of {Links} swinging links took {swinging:F3} ms, the quietest of {Windows} windows");
        Assert.True(resting < 0.5 * swinging, $"resting links took {resting:F3} ms, swinging ones {swinging:F3} ms (the quietest of {Windows} windows each)");
    }

    /// <summary>Everything the bench can draw, hanging by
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

    /// <summary>Warm frames allocate nothing with every link swinging (its
    /// node moved to and fro each pass), the minimap shown, a label drawn, a
    /// link hovered, a link dragged swinging behind the mouse, a zoom
    /// carried, a shake and a frame ImGui skips.</summary>
    [Fact]
    public void WarmFramesAllocateNothingWhileLinksSwing()
    {
        using var bench = new Bench { MiniMap = true, Swing = true, StyleSlack = Slack };
        Vector2 dot = Scene(bench, Slack);
        Vector2 onLink = bench.LabelCentre(1) + new Vector2(30, 0);
        Assert.True(bench.Hangs(3));

        long warm = 0;
        for (int pass = 0; pass < 5; pass++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            bench.MoveNode(2, new Vector2(0, pass % 2 == 0 ? 40 : -40));
            bench.MoveNode(3, new Vector2(pass % 2 == 0 ? 30 : -30, 0));
            bench.Frame(Rest);
            bench.Frame(onLink);
            bench.Frame(dot);
            bench.Frame(bench.OutPin(4));
            bench.Frame(bench.OutPin(4), left: true);
            bench.Frame(Empty + new Vector2(140, 0), left: true);
            bench.Frame(Empty + new Vector2(40, 0), left: true);
            bench.Frame(Empty + new Vector2(40, 0), escape: true);
            bench.CarryNext = true;
            bench.Frame(Rest);
            bench.ShakeNext = true;
            bench.Frame(Rest);
            bench.Display = Vector2.Zero;
            bench.Frame(Rest);
            bench.Display = new Vector2(800, 600);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            if (pass >= 3) warm += bytes;
        }
        Assert.True(bench.AnySwinging(1, 2, 3, 4), "nothing swings");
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
        private int _nextId = 100;

        /// <summary>The links, submitted each frame in order (room to spare,
        /// so a warm frame's bookkeeping allocates nothing).</summary>
        public readonly List<Cable> Cables = new(1024);

        /// <summary>Every edit reported so far.</summary>
        public readonly List<LinkPointEdit> AllEdits = new(1024);

        public readonly List<(Vector2 Pos, uint Col)> Vertices = [];

        public bool MiniMap, Capture, Hold, Swing, AddMade;

        /// <summary>The IO's step for the next frames.</summary>
        public float SwingStep = 1f / 60f;

        /// <summary>ImGui's frame time for each frame.</summary>
        public float DeltaTime = 1f / 60f;

        /// <summary>Carry the swing (<see cref="NodeEditor.CarryLinkSwing"/>),
        /// settle every link (<see cref="NodeEditor.SettleLinks"/>) or shake
        /// them (<see cref="NodeEditor.ShakeLinks"/>) in the next frame
        /// only.</summary>
        public bool CarryNext, SettleNext, ShakeNext;

        /// <summary>ImGui's display size for each frame: zero, as a backend
        /// gives for a minimised window, has ImGui skip the canvas.</summary>
        public Vector2 Display = new(800, 600);

        /// <summary>The style's slack as the editor ends: the link being
        /// made's.</summary>
        public float StyleSlack;

        /// <summary>The queries, after the last frame's editor ended.</summary>
        public bool LinkHovered, Started, Held, LeftLoose, Destroyed, Created;

        public int HoveredLink;

        /// <summary>The link being made's swing as last drawn.</summary>
        public float MadeSwing;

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

        /// <summary>Moves a node by <paramref name="by"/>, as an app would
        /// between frames.</summary>
        public void MoveNode(int id, Vector2 by)
        {
            MakeCurrent();
            NodeEditor.SetNodeGridSpacePos(id, NodeEditor.GetNodeGridSpacePos(id) + by);
        }

        /// <summary>Scales every node's position and every link's points and
        /// free end about the grid's origin, as an app that zooms by moving
        /// its nodes does.</summary>
        public void ScaleNodes(float by)
        {
            MakeCurrent();
            for (int id = 1; id <= 4; id++) NodeEditor.SetNodeGridSpacePos(id, NodeEditor.GetNodeGridSpacePos(id) * by);
            foreach (Cable cable in Cables)
            {
                cable.LooseEnd *= by;
                for (int k = 0; k < cable.Points.Count; k++) cable.Points[k] *= by;
            }
        }

        public void Pan(Vector2 by)
        {
            MakeCurrent();
            NodeEditor.EditorContextResetPanning(NodeEditor.EditorContextGetPanning() + by);
        }

        public float SwingOf(int id)
        {
            MakeCurrent();
            return NodeEditor.GetLinkSwing(id);
        }

        public bool AnySwinging(params int[] ids)
        {
            foreach (int id in ids)
            {
                if (SwingOf(id) > 0f) return true;
            }
            return false;
        }

        private LinkData Link(int id) => _editor.Links.Pool[_editor.Links.IdToIndex(id)];

        public LinkRope Rope(int id) => Link(id).Rope;

        /// <summary>A piece of a link as last drawn: through the knots its rope
        /// last stepped through, swinging (the link must be swinging).</summary>
        public NodeEditor.CubicBezier DrawnPiece(int id, int piece)
        {
            LinkRope rope = Rope(id);
            Assert.True(rope.Swinging, $"link {id} doesn't swing");
            return NodeEditor.GetLinkPiece(ScreenKnots(rope), piece, 0.1f, rope.Way, NodeEditor.HangOf(Link(id)));
        }

        /// <summary>The same piece as it hangs still.</summary>
        public NodeEditor.CubicBezier StillPiece(int id, int piece)
        {
            LinkRope rope = Rope(id);
            Assert.True(rope.Known, $"link {id}'s rope has no knots");
            return NodeEditor.GetLinkPiece(ScreenKnots(rope), piece, 0.1f, rope.Way, rope.Slack);
        }

        private Vector2[] ScreenKnots(LinkRope rope)
        {
            var knots = new Vector2[rope.Pieces + 1];
            for (int i = 0; i < knots.Length; i++) knots[i] = ToScreen(rope.Knots[i]);
            return knots;
        }

        /// <summary>The median time of <paramref name="steps"/> steps of
        /// every link's rope, in milliseconds, the nodes still.</summary>
        public double MedianStepMilliseconds(int steps)
        {
            MakeCurrent();
            var times = new double[steps];
            for (int i = 0; i < steps; i++)
            {
                long start = Stopwatch.GetTimestamp();
                NodeEditor.StepLinkSwing(_editor);
                times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            Array.Sort(times);
            return times[steps / 2];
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

        public bool Hangs(int id) => Link(id).TrunkIdx != -1;

        /// <summary>A node's size as the last frame measured it.</summary>
        public Vector2 Dimensions(int id) => _size[id];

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

        public void Frame(Vector2 mouse, bool left = false, bool alt = false, bool escape = false, bool ctrl = false)
        {
            MakeCurrent();
            var io = ImGui.GetIO();
            io.DeltaTime = DeltaTime;
            io.DisplaySize = Display;
            io.AddMousePosEvent(mouse.X, mouse.Y);
            io.AddMouseButtonEvent(0, left);
            io.AddKeyEvent(ImGuiKey.LeftAlt, alt);
            io.AddKeyEvent(ImGuiKey.ModAlt, alt);
            io.AddKeyEvent(ImGuiKey.LeftCtrl, ctrl);
            io.AddKeyEvent(ImGuiKey.ModCtrl, ctrl);
            io.AddKeyEvent(ImGuiKey.Escape, escape);
            ImGui.NewFrame();
            ImPatchIO nodesIo = NodeEditor.GetIO();
            nodesIo.LooseLinkEnds = true;
            nodesIo.EditableLinkPoints = true;
            nodesIo.HoldLinksOnClick = Hold;
            nodesIo.LinkBranchModifier = ModifierKey.Alt;
            nodesIo.SwingingLinks = Swing;
            nodesIo.LinkSwingStep = SwingStep;
            NodeEditor.GetStyle().LinkSlack = StyleSlack;
            ImGui.SetNextWindowPos(HostPos);
            ImGui.SetNextWindowSize(HostSize);
            ImGui.Begin("host",
                ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings |
                ImGuiWindowFlags.NoBringToFrontOnFocus);
            NodeEditor.BeginNodeEditor();
            if (CarryNext) NodeEditor.CarryLinkSwing();
            if (SettleNext) NodeEditor.SettleLinks();
            if (ShakeNext) NodeEditor.ShakeLinks();
            CarryNext = SettleNext = ShakeNext = false;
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
            LeftLoose = NodeEditor.IsLinkLeftLoose(out int looseStart, out Vector2 looseEnd);
            Destroyed = NodeEditor.IsLinkDestroyed(out int destroyedId);
            Created = NodeEditor.IsLinkCreated(out int createdStart, out int createdEnd);
            MadeSwing = NodeEditor.GetSwingOfLinkBeingMade();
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
            if (AddMade && Created) Cables.Add(new Cable { Id = _nextId++, Start = createdStart, End = createdEnd, Slack = StyleSlack });
            if (AddMade && LeftLoose) Cables.Add(new Cable { Id = _nextId++, Start = looseStart, End = -1, LooseEnd = looseEnd, Slack = StyleSlack });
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
