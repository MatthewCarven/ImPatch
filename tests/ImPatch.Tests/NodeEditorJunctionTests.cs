using System.Numerics;
using System.Runtime.InteropServices;
using CSharpSynthRack.Nodes;
using CSharpSynthRack.Tests.App;
using Hexa.NET.ImGui;

namespace CSharpSynthRack.Tests.Nodes;

/// <summary>
/// Junctions: branching links (plan step W6, editor-design §8), headless,
/// frame by frame. The bench is the app: it keeps its links (each two
/// attributes, or one and a free end, bend points and a junction, in grid
/// space), submits them each frame in its own colour, and acts on what the
/// library reports as the editor does: point edits are made to its copies
/// (an added point moves the junctions above it on that link up one, a
/// removed one drops its own and moves the rest down), a link made or left
/// loose becomes a link, a branch if <see cref="NodeEditor.IsLinkBranching"/>
/// says so, and a link detached or picked up is taken away (its branches
/// hung from the link being made until it is made again from the same
/// output). Four nodes, each with an input pin, a button, an empty area and
/// an output pin: node 1 on the left, nodes 2 and 3 to its right, high and
/// low, node 4 below between them.
/// </summary>
[Collection(ImGuiContextCollection.Name)]
public sealed class NodeEditorJunctionTests
{
    /// <summary>Where the mouse waits: on the display, off the host
    /// window.</summary>
    private static readonly Vector2 Rest = new(795, 595);

    /// <summary>Empty canvas, below node 1 and clear of the minimap.</summary>
    private static readonly Vector2 Empty = new(110, 520);

    /// <summary>The colours, unlike anything else drawn: the link being made
    /// (the style's), the trunks and branches the bench submits (its own),
    /// and the style's states.</summary>
    private const uint MadeColour = 0xFF20C0A0, TrunkColour = 0xFF3050D0, BranchColour = 0xFFD0A030, TwigColour = 0xFF50F070;

    private const uint HoveredColour = 0xFFC02040, SelectedColour = 0xFF4060E0;

    private const uint OutlineColour = 0xFF8020E0, MiniMapLinkColour = 0xFF10E0E0;

    /// <summary>How near a drawn vertex lies to a point the curve passes
    /// through: a 3 px anti-aliased stroke has none on its centre line
    /// (W4's note).</summary>
    private const float OnTheCurve = 3.5f;

    private static int In(int node) => node * 10;

    private static int Out(int node) => node * 10 + 2;

    /// <summary>The standard scene: link 1 (the trunk) from node 1 to node 3,
    /// bent through one point halfway along the straight line between its
    /// pins, and link 2 (a branch) from node 1 to node 2, hanging from that
    /// point.</summary>
    private static (Cable Trunk, Cable Branch) Standard(Bench bench, bool branchFirst = false)
    {
        Cable trunk = new() { Id = 1, Start = Out(1), End = In(3), Colour = TrunkColour };
        trunk.Points.Add(bench.Middle(Out(1), In(3)));
        Cable branch = new() { Id = 2, Start = Out(1), End = In(2), Colour = BranchColour, Junction = new LinkJunction(1, 0) };
        if (branchFirst)
        {
            bench.Cables.Add(branch);
            bench.Cables.Add(trunk);
        }
        else
        {
            bench.Cables.Add(trunk);
            bench.Cables.Add(branch);
        }
        bench.Settle();
        return (trunk, branch);
    }

    /// <summary>A trunk (link 1, node 1 to node 3) through one point 60 px
    /// straight below node 1's output pin: a sharp, lopsided corner, where
    /// the way the trunk runs through the point is neither level, nor along
    /// the trunk's chord, nor along its way out of the point.</summary>
    private static Cable Lopsided(Bench bench)
    {
        Cable trunk = new() { Id = 1, Start = Out(1), End = In(3), Colour = TrunkColour };
        trunk.Points.Add(bench.ToGrid(bench.OutPin(1) + new Vector2(0, 60)));
        bench.Cables.Add(trunk);
        bench.Settle();
        return trunk;
    }

    /// <summary>The standard scene with a branch of the branch: link 2 bent
    /// through a point up and to the right of its dot, and link 3 (node 1 to
    /// node 4) hanging from that point.</summary>
    private static (Cable Trunk, Cable Branch, Cable Twig) Chain(Bench bench)
    {
        var (trunk, branch) = Standard(bench);
        branch.Points.Add(trunk.Points[0] + new Vector2(40, -80));
        Cable twig = new() { Id = 3, Start = Out(1), End = In(4), Colour = TwigColour, Junction = new LinkJunction(2, 0) };
        bench.Cables.Add(twig);
        bench.Settle();
        return (trunk, branch, twig);
    }

    /// <summary>How far apart two curves from <paramref name="start"/> to
    /// <paramref name="end"/> come, leaving on two ways.</summary>
    private static float Apart(Vector2 start, Vector2 way, Vector2 other, Vector2 end)
    {
        float most = 0f;
        for (float t = 0.05f; t < 0.7f; t += 0.05f)
        {
            most = MathF.Max(most, Vector2.Distance(Bench.OnCurve(start, way, end, t), Bench.OnCurve(start, other, end, t)));
        }
        return most;
    }

    // ----- drawing -----

    /// <summary>
    /// A branch is drawn from its dot, the trunk's bend point, not from its
    /// output pin: it leaves on the way the trunk runs through the point
    /// (here along the trunk's straight line), not level, and runs to its
    /// input pin as a link's curve does.
    /// </summary>
    [Fact]
    public void ABranchIsDrawnFromItsDotOnTheWayItsTrunkRuns()
    {
        using var bench = new Bench { Capture = true };
        var (trunk, _) = Standard(bench);
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        Vector2 way = bench.WayAt(trunk, 0);
        Assert.True(way.Y > 0.3f, "the scene's trunk should run steeply there");

        foreach (float t in new[] { 0f, 0.1f, 0.25f, 0.5f, 0.75f, 1f })
        {
            Vector2 expected = Bench.OnCurve(dot, way, bench.InPin(2), t);
            Assert.True(bench.NearestDrawn(BranchColour, expected) < OnTheCurve, $"nothing drawn at t = {t}");
        }
        float apart = 0f;
        for (float t = 0.05f; t < 0.7f; t += 0.05f)
        {
            apart = MathF.Max(apart, bench.NearestDrawn(BranchColour, Bench.OnCurve(dot, Vector2.UnitX, bench.InPin(2), t)));
        }
        Assert.True(apart > 6f, $"the branch leaves its dot level ({apart:F1} px from that curve at most)");
        Assert.True(bench.NearestDrawn(BranchColour, bench.OutPin(1)) > 30f, "the branch still reaches its output pin");
    }

    /// <summary>A dot is drawn where a branch hangs, over the trunk, in the
    /// trunk's colour and <see cref="NodesStyle.JunctionDotRadius"/> across;
    /// the same point with no branch on it has none.</summary>
    [Fact]
    public void ADotIsDrawnWhereABranchHangs()
    {
        using var bench = new Bench { Capture = true };
        var (trunk, branch) = Standard(bench);
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        Vector2 way = bench.WayAt(trunk, 0);
        float spread = bench.SpreadAcross(TrunkColour, dot, way, 9f);
        Assert.InRange(spread, 4.9f, 6f);

        bench.Cables.Remove(branch);
        bench.Settle();
        Assert.True(bench.SpreadAcross(TrunkColour, dot, way, 9f) < 3f, "a dot with no branch");
    }

    /// <summary>Links submitted input first (as imnodes allows) hang and
    /// hold branches as those submitted output first do: a junction goes by
    /// the output, whichever end it is.</summary>
    [Fact]
    public void ALinkSubmittedInputFirstHangsAsOne()
    {
        using var bench = new Bench { Capture = true };
        Cable trunk = new() { Id = 1, Start = In(3), End = Out(1), Colour = TrunkColour };
        trunk.Points.Add(bench.Middle(Out(1), In(3)));
        bench.Cables.Add(trunk);
        bench.Cables.Add(new Cable { Id = 2, Start = In(2), End = Out(1), Colour = BranchColour, Junction = new LinkJunction(1, 0) });
        bench.Settle();
        Assert.True(bench.Hangs(2));
        Assert.True(bench.NearestDrawn(BranchColour, bench.OutPin(1)) > 30f, "the branch still reaches its output pin");
    }

    /// <summary>Two branches on one point draw one dot, not one each: the
    /// trunk's colour has as many vertices there as with one.</summary>
    [Fact]
    public void TwoBranchesOnOnePointDrawOneDot()
    {
        using var bench = new Bench { Capture = true };
        var (trunk, _) = Standard(bench);
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        int one = bench.CountNear(TrunkColour, dot, 7f);
        bench.Cables.Add(new Cable { Id = 3, Start = Out(1), End = In(4), Colour = BranchColour, Junction = new LinkJunction(1, 0) });
        bench.Settle();
        Assert.True(bench.Hangs(3));
        Assert.Equal(one, bench.CountNear(TrunkColour, dot, 7f));
    }

    /// <summary>The dot is half as large again while the trunk's point
    /// under it is hovered, in the trunk's hovered colour; and while it is
    /// dragged.</summary>
    [Fact]
    public void TheDotGrowsWhileItsPointIsHoveredOrDragged()
    {
        using var bench = new Bench { Capture = true };
        var (trunk, _) = Standard(bench);
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        Vector2 way = bench.WayAt(trunk, 0);
        bench.Frame(dot);
        bench.Frame(dot);
        Assert.True(bench.PointHovered);
        Assert.Equal((1, 0), (bench.PointLink, bench.PointIndex));
        Assert.InRange(bench.SpreadAcross(HoveredColour, dot, way, 12f), 7.4f, 8.6f);

        // Dragged away from the mouse's reach of other things, it stays big.
        bench.Frame(dot, left: true);
        Vector2 to = dot + new Vector2(0, 30);
        bench.Frame(to, left: true);
        Vector2 moved = bench.ToScreen(trunk.Points[0]);
        Assert.True(Vector2.Distance(moved, dot + new Vector2(0, 30)) < 1.01f, "the point did not follow the mouse");
        bench.Frame(to, left: true);
        Assert.InRange(bench.SpreadAcross(SelectedColour, moved, way, 12f), 7.4f, 8.6f);
        bench.Frame(to);
    }

    /// <summary>The dot takes its trunk's state, not its branch's: the
    /// trunk selected, it is in the selected colour; the branch selected, in
    /// the trunk's own.</summary>
    [Fact]
    public void TheDotTakesItsTrunksState()
    {
        using var bench = new Bench { Capture = true };
        var (trunk, _) = Standard(bench);
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        Vector2 way = bench.WayAt(trunk, 0);
        bench.SelectLink(1);
        bench.Settle();
        Assert.True(bench.SpreadAcross(SelectedColour, dot, way, 9f) > 4.9f);

        bench.ClearSelection();
        bench.SelectLink(2);
        bench.Settle();
        Assert.True(bench.SpreadAcross(TrunkColour, dot, way, 9f) > 4.9f);
    }

    /// <summary>With an outline, the dot has the trunk's outline round it,
    /// as its points do.</summary>
    [Fact]
    public void TheDotHasItsTrunksOutline()
    {
        using var bench = new Bench { Capture = true };
        var (trunk, _) = Standard(bench);
        trunk.Outline = 2f;
        bench.Settle();
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        Vector2 way = bench.WayAt(trunk, 0);
        Assert.InRange(bench.SpreadAcross(OutlineColour, dot, way, 12f), 6.9f, 8f);
    }

    /// <summary>A bigger <see cref="NodesStyle.JunctionDotRadius"/> draws a
    /// bigger dot.</summary>
    [Fact]
    public void TheDotsRadiusIsTheStyles()
    {
        using var bench = new Bench { Capture = true };
        var (trunk, _) = Standard(bench);
        bench.MakeCurrent();
        NodeEditor.GetStyle().JunctionDotRadius = 9f;
        bench.Settle();
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        Assert.InRange(bench.SpreadAcross(TrunkColour, dot, bench.WayAt(trunk, 0), 14f), 8.9f, 10f);
    }

    /// <summary>The dot's radius is a style variable: pushed, it is the
    /// radius (and the link's thickness is not); popped, it comes
    /// back.</summary>
    [Fact]
    public void TheDotsRadiusCanBePushed()
    {
        using var bench = new Bench();
        bench.MakeCurrent();
        NodesStyle style = NodeEditor.GetStyle();
        float radius = style.JunctionDotRadius, thickness = style.LinkThickness;
        NodeEditor.PushStyleVar(NodesStyleVar.JunctionDotRadius, 9f);
        Assert.Equal((9f, thickness), (style.JunctionDotRadius, style.LinkThickness));
        NodeEditor.PopStyleVar();
        Assert.Equal((radius, thickness), (style.JunctionDotRadius, style.LinkThickness));
    }

    /// <summary>Branches on two points of one trunk draw a dot on each; one
    /// point hovered, or dragged, makes its own dot big and not the
    /// other's.</summary>
    [Fact]
    public void EachPointsDotIsItsOwn()
    {
        using var bench = new Bench { Capture = true };
        Cable trunk = new() { Id = 1, Start = Out(1), End = In(3), Colour = TrunkColour };
        trunk.Points.Add(bench.Middle(Out(1), In(3)) - new Vector2(40, 0));
        trunk.Points.Add(bench.Middle(Out(1), In(3)) + new Vector2(40, 0));
        bench.Cables.Add(trunk);
        bench.Cables.Add(new Cable { Id = 2, Start = Out(1), End = In(2), Colour = BranchColour, Junction = new LinkJunction(1, 0) });
        bench.Cables.Add(new Cable { Id = 3, Start = Out(1), End = In(4), Colour = BranchColour, Junction = new LinkJunction(1, 1) });
        bench.Settle();
        Vector2 first = bench.ToScreen(trunk.Points[0]), second = bench.ToScreen(trunk.Points[1]);
        Assert.InRange(bench.SpreadAcross(TrunkColour, first, bench.WayAt(trunk, 0), 9f), 4.9f, 6f);
        Assert.InRange(bench.SpreadAcross(TrunkColour, second, bench.WayAt(trunk, 1), 9f), 4.9f, 6f);

        bench.Frame(second);
        bench.Frame(second);
        Assert.Equal((true, 1, 1), (bench.PointHovered, bench.PointLink, bench.PointIndex));
        Assert.InRange(bench.SpreadAcross(HoveredColour, second, bench.WayAt(trunk, 1), 12f), 7.4f, 8.6f);
        Assert.InRange(bench.SpreadAcross(HoveredColour, first, bench.WayAt(trunk, 0), 9f), 4.9f, 6f);

        bench.Frame(second, left: true);
        Vector2 to = second + new Vector2(0, 30);
        bench.Frame(to, left: true);
        bench.Frame(to, left: true);
        Assert.True(Vector2.Distance(bench.ToScreen(trunk.Points[1]), to) < 1.01f, "the point did not follow the mouse");
        Assert.InRange(bench.SpreadAcross(SelectedColour, to, bench.WayAt(trunk, 1), 12f), 7.4f, 8.6f);
        Assert.InRange(bench.SpreadAcross(SelectedColour, first, bench.WayAt(trunk, 0), 9f), 4.9f, 6f);
        bench.Frame(to);
    }

    /// <summary>The minimap draws a branch from its dot too.</summary>
    [Fact]
    public void TheMiniMapDrawsABranchFromItsDot()
    {
        using var bench = new Bench { Capture = true, MiniMap = true };
        var (trunk, _) = Standard(bench);
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        Vector2 way = bench.WayAt(trunk, 0);
        foreach (float t in new[] { 0.3f, 0.5f, 0.7f })
        {
            Vector2 expected = bench.MiniMapSpace(Bench.OnCurve(dot, way, bench.InPin(2), t));
            Assert.True(bench.NearestDrawn(MiniMapLinkColour, expected) < 3f, $"nothing in the minimap at t = {t}");
        }
    }

    /// <summary>
    /// A junction holds only on a trunk submitted this frame, joining two
    /// pins, from the branch's own output, with that point, and not on
    /// itself; otherwise the link is drawn from its pin, as if it had none.
    /// </summary>
    [Theory]
    [InlineData("no such link")]
    [InlineData("point past the end")]
    [InlineData("negative point")]
    [InlineData("itself")]
    [InlineData("loose trunk")]
    [InlineData("another output")]
    public void AJunctionThatDoesNotHoldDrawsTheLinkFromItsPin(string why)
    {
        using var bench = new Bench { Capture = true };
        var (trunk, branch) = Standard(bench);
        Assert.True(bench.Hangs(2));
        switch (why)
        {
            case "no such link": branch.Junction = new LinkJunction(99, 0); break;
            case "point past the end": branch.Junction = new LinkJunction(1, 1); break;
            case "negative point": branch.Junction = new LinkJunction(1, -1); break;
            case "itself":
                branch.Points.Add(bench.ToGrid(bench.InPin(2) - new Vector2(60, -40)));
                branch.Junction = new LinkJunction(2, 0);
                break;
            case "loose trunk":
                trunk.End = -1;
                trunk.LooseEnd = bench.ToGrid(Empty);
                break;
            case "another output":
                trunk.Start = Out(4);
                break;
        }
        bench.Settle();
        Assert.False(bench.Hangs(2));
        Assert.True(bench.NearestDrawn(BranchColour, bench.OutPin(1)) < OnTheCurve, "not drawn from its pin");
    }

    /// <summary>The trunk no longer submitted (the app deleted it), the
    /// branch goes back to its pin, from the first frame without it (when
    /// the library still has the trunk's slot, not in use).</summary>
    [Fact]
    public void ABranchWhoseTrunkIsGoneIsDrawnFromItsPin()
    {
        using var bench = new Bench { Capture = true };
        var (trunk, _) = Standard(bench);
        bench.Cables.Remove(trunk);
        bench.Frame(Rest);
        Assert.False(bench.Hangs(2));
        Assert.True(bench.NearestDrawn(BranchColour, bench.OutPin(1)) < OnTheCurve);
        bench.Settle();
        Assert.False(bench.Hangs(2));
        Assert.True(bench.NearestDrawn(BranchColour, bench.OutPin(1)) < OnTheCurve);
    }

    /// <summary>Branches hanging from each other in a loop hang from
    /// nothing, nor does a branch off the loop: none would reach the
    /// output.</summary>
    [Fact]
    public void BranchesInALoopHangFromNothing()
    {
        using var bench = new Bench();
        Cable a = new() { Id = 1, Start = Out(1), End = In(2), Colour = TrunkColour, Junction = new LinkJunction(2, 0) };
        Cable b = new() { Id = 2, Start = Out(1), End = In(3), Colour = BranchColour, Junction = new LinkJunction(1, 0) };
        Cable c = new() { Id = 3, Start = Out(1), End = In(4), Colour = BranchColour, Junction = new LinkJunction(1, 0) };
        a.Points.Add(bench.Middle(Out(1), In(2)));
        b.Points.Add(bench.Middle(Out(1), In(3)));
        bench.Cables.AddRange([a, b, c]);
        bench.Settle();
        Assert.False(bench.Hangs(1));
        Assert.False(bench.Hangs(2));
        Assert.False(bench.Hangs(3));

        // Broken at one place, the rest hang again.
        a.Junction = null;
        bench.Settle();
        Assert.Equal((false, true, true), (bench.Hangs(1), bench.Hangs(2), bench.Hangs(3)));
    }

    /// <summary>A chain of branches holds with up to
    /// <see cref="NodeEditor.MaxJunctionDepth"/> trunks above a branch, and
    /// no further.</summary>
    [Fact]
    public void AChainOfBranchesHoldsToTheDepthLimit()
    {
        using var bench = new Bench();
        int depth = NodeEditor.MaxJunctionDepth;
        for (int i = 0; i <= depth + 1; i++)
        {
            Cable link = new() { Id = i + 1, Start = Out(1), End = i == 0 ? In(3) : In(2), Colour = BranchColour };
            link.Points.Add(bench.Middle(Out(1), In(3)) + new Vector2(0, 3 * i));
            if (i > 0) link.Junction = new LinkJunction(i, 0);
            bench.Cables.Add(link);
        }
        bench.Settle();
        Assert.True(bench.Hangs(depth + 1), "a branch with the most trunks above it");
        Assert.False(bench.Hangs(depth + 2), "a branch with one too many");
    }

    /// <summary>A branch leaves its dot on the way its trunk runs through the
    /// point, the bisector of the trunk's two pieces there: here, where the
    /// trunk turns sharply, not on its way out of the point.</summary>
    [Fact]
    public void ABranchLeavesASharpCornerOnTheWayTheTrunkRunsThrough()
    {
        using var bench = new Bench { Capture = true };
        Cable trunk = Lopsided(bench);
        bench.Cables.Add(new Cable { Id = 2, Start = Out(1), End = In(2), Colour = BranchColour, Junction = new LinkJunction(1, 0) });
        bench.Settle();
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        Vector2 way = bench.WayAt(trunk, 0);
        Vector2 onwards = Vector2.Normalize(bench.InPin(3) - dot);
        Assert.True(Apart(dot, way, onwards, bench.InPin(2)) > 8f, "the scene's ways are too alike");
        foreach (float t in new[] { 0.1f, 0.25f, 0.4f, 0.6f, 0.9f })
        {
            Vector2 expected = Bench.OnCurve(dot, way, bench.InPin(2), t);
            Assert.True(bench.NearestDrawn(BranchColour, expected) < OnTheCurve, $"nothing drawn at t = {t}");
        }
    }

    /// <summary>A branch of a branch leaves its dot on the way its own trunk
    /// runs through the point, and that trunk runs from its dot, not from
    /// the output pin.</summary>
    [Fact]
    public void ABranchOfABranchLeavesOnTheWayItsTrunkRunsFromItsDot()
    {
        using var bench = new Bench { Capture = true };
        var (trunk, branch, _) = Chain(bench);
        Assert.Equal((true, true), (bench.Hangs(2), bench.Hangs(3)));
        Vector2 fork = bench.ToScreen(trunk.Points[0]), dot = bench.ToScreen(branch.Points[0]);
        Vector2 way = NodeEditor.KnotTangent(fork, dot, bench.InPin(2));
        Vector2 fromPin = NodeEditor.KnotTangent(bench.OutPin(1), dot, bench.InPin(2));
        Assert.True(Apart(dot, way, fromPin, bench.InPin(4)) > 8f, "the scene's ways are too alike");
        foreach (float t in new[] { 0.1f, 0.25f, 0.4f, 0.6f, 0.9f })
        {
            Vector2 expected = Bench.OnCurve(dot, way, bench.InPin(4), t);
            Assert.True(bench.NearestDrawn(TwigColour, expected) < OnTheCurve, $"nothing drawn at t = {t}");
        }
    }

    /// <summary>A loose branch is drawn from its dot too, on the way the
    /// trunk runs, to its free end, and not from its pin.</summary>
    [Fact]
    public void ALooseBranchIsDrawnFromItsDot()
    {
        using var bench = new Bench { Capture = true };
        var (trunk, branch) = Standard(bench);
        branch.End = -1;
        branch.LooseEnd = bench.ToGrid(Empty);
        bench.Settle();
        Assert.True(bench.Hangs(2));
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        foreach (float t in new[] { 0.1f, 0.3f, 0.6f, 0.9f })
        {
            Vector2 expected = Bench.OnCurve(dot, bench.WayAt(trunk, 0), Empty, t);
            Assert.True(bench.NearestDrawn(BranchColour, expected) < OnTheCurve, $"nothing drawn at t = {t}");
        }
        Assert.True(bench.NearestDrawn(BranchColour, bench.OutPin(1) + new Vector2(10, 0)) > 20f, "drawn from its pin");
    }

    // ----- hovering and selecting -----

    /// <summary>A branch is hovered along its curve from the dot, and by its
    /// input pin, but not by the output pin it no longer reaches: there the
    /// trunk is, though the branch was submitted first.</summary>
    [Fact]
    public void ABranchIsHoveredAlongItsCurveAndNotByItsOutputPin()
    {
        using var bench = new Bench();
        var (trunk, _) = Standard(bench, branchFirst: true);
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        Vector2 on = Bench.OnCurve(dot, bench.WayAt(trunk, 0), bench.InPin(2), 0.5f);
        bench.Frame(on);
        bench.Frame(on);
        Assert.Equal((true, 2), (bench.LinkHovered, bench.HoveredLink));

        bench.Frame(bench.OutPin(1));
        bench.Frame(bench.OutPin(1));
        Assert.Equal((true, 1), (bench.LinkHovered, bench.HoveredLink));

        bench.Frame(bench.InPin(2));
        bench.Frame(bench.InPin(2));
        Assert.Equal((true, 2), (bench.LinkHovered, bench.HoveredLink));
    }

    /// <summary>The box selector takes a branch where it touches its curve
    /// from the dot, away from its trunk.</summary>
    [Fact]
    public void ABoxOverABranchsCurveSelectsIt()
    {
        using var bench = new Bench();
        var (trunk, _) = Standard(bench);
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        Vector2 on = Bench.OnCurve(dot, bench.WayAt(trunk, 0), bench.InPin(2), 0.4f);
        bench.Box(on + new Vector2(-30, -30), on + new Vector2(4, 4));
        Assert.True(bench.LinkSelected(2));
        Assert.False(bench.LinkSelected(1));
    }

    // ----- making a branch -----

    /// <summary>
    /// With the branch modifier held, a press on a link away from its points
    /// begins a link from its output, reported as begun there, branching from
    /// the place on the curve nearest the mouse; the link is neither
    /// selected nor changed. Made on a pin, the point is added to the trunk
    /// then (one <see cref="LinkPointEditKind.Added"/> edit) and
    /// <see cref="NodeEditor.IsLinkBranching"/> names the trunk and the new
    /// point, so the app's new link hangs from it.
    /// </summary>
    [Fact]
    public void AnAltPressOnALinkBranchesFromANewPoint()
    {
        using var bench = new Bench();
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Colour = TrunkColour });
        bench.Settle();
        Vector2 at = bench.Straight(1, 3, 0.5f);
        bench.Frame(at, alt: true);
        bench.Frame(at, left: true, alt: true);
        Assert.True(bench.Started);
        Assert.Equal(Out(1), bench.StartedAt);
        Assert.True(bench.Branching);
        Assert.Equal((1, 0), (bench.BranchTrunk, bench.BranchPoint));
        Assert.False(bench.LinkSelected(1));
        Assert.Empty(bench.AllEdits);

        Vector2 to = bench.InPin(2);
        bench.Frame((at + to) * 0.5f, left: true);
        bench.Frame(to, left: true);
        Assert.True(bench.Branching);
        Assert.Empty(bench.AllEdits);
        bench.Frame(to);
        Assert.Equal((1, Out(1), In(2)), (bench.CreatedCount, bench.LastCreatedStart, bench.LastCreatedEnd));
        Assert.True(bench.Branching);
        Assert.Equal((1, 0), (bench.BranchTrunk, bench.BranchPoint));
        LinkPointEdit added = Assert.Single(bench.AllEdits);
        Assert.Equal((LinkPointEditKind.Added, 1, 0), (added.Kind, added.LinkId, added.Index));
        Assert.True(Vector2.Distance(bench.ToScreen(added.Position), at) < 1.5f, "the point is not where the press was");

        bench.Settle();
        Cable made = bench.Cables[^1];
        Assert.Equal(new LinkJunction(1, 0), made.Junction);
        Assert.True(bench.Hangs(made.Id));
        Assert.False(bench.Branching);
    }

    /// <summary>On a bend point, the branch hangs from that point, and no
    /// point is added.</summary>
    [Fact]
    public void AnAltPressOnABendPointBranchesFromIt()
    {
        using var bench = new Bench();
        Cable trunk = new() { Id = 1, Start = Out(1), End = In(3), Colour = TrunkColour };
        trunk.Points.Add(bench.Middle(Out(1), In(3)) - new Vector2(40, 0));
        trunk.Points.Add(bench.Middle(Out(1), In(3)) + new Vector2(40, 0));
        bench.Cables.Add(trunk);
        bench.Settle();
        Vector2 at = bench.ToScreen(trunk.Points[1]);
        bench.Frame(at, alt: true);
        bench.Frame(at, left: true, alt: true);
        Assert.Equal((true, 1, 1), (bench.Branching, bench.BranchTrunk, bench.BranchPoint));
        Vector2 to = bench.InPin(2);
        bench.Frame(to, left: true);
        bench.Frame(to);
        Assert.Equal(1, bench.CreatedCount);
        Assert.Equal((true, 1, 1), (bench.Branching, bench.BranchTrunk, bench.BranchPoint));
        Assert.Empty(bench.AllEdits);
        Assert.Equal(2, trunk.Points.Count);
        bench.Settle();
        Assert.Equal(new LinkJunction(1, 1), bench.Cables[^1].Junction);
    }

    /// <summary>An Alt press on a branch's curve, away from its points, adds
    /// the new point where the curve the branch is drawn along (from its
    /// dot, on the trunk's way) passes nearest the press, and the new branch
    /// hangs from it. Pressed early on the curve, where it lies farthest
    /// (about 5 px) from the curve it would take leaving its dot
    /// level.</summary>
    [Fact]
    public void AnAltPressOnABranchsCurveBranchesFromItThere()
    {
        using var bench = new Bench();
        var (trunk, _) = Standard(bench);
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        Vector2 at = Bench.OnCurve(dot, bench.WayAt(trunk, 0), bench.InPin(2), 0.15f);
        var level = NodeEditor.GetLinkPiece([dot, bench.InPin(2)], 0, 0.1f, Vector2.UnitX);
        float offLevel = float.MaxValue;
        for (float s = 0f; s <= 1f; s += 0.0005f)
        {
            offLevel = MathF.Min(offLevel, Vector2.Distance(at, NodeEditor.EvalCubicBezier(s, level.P0, level.P1, level.P2, level.P3)));
        }
        Assert.True(offLevel > 4f, $"the press is {offLevel:F1} px from the curve leaving level");
        bench.Frame(at, alt: true);
        Assert.Equal((true, 2), (bench.LinkHovered, bench.HoveredLink));
        bench.Frame(at, left: true, alt: true);
        Assert.Equal((true, 2, 0), (bench.Branching, bench.BranchTrunk, bench.BranchPoint));
        bench.Frame(bench.InPin(4), left: true);
        bench.Frame(bench.InPin(4));
        Assert.Equal(1, bench.CreatedCount);
        LinkPointEdit added = Assert.Single(bench.AllEdits);
        Assert.Equal((LinkPointEditKind.Added, 2, 0), (added.Kind, added.LinkId, added.Index));
        Assert.True(Vector2.Distance(bench.ToScreen(added.Position), at) < 1.5f, "the point is not where the press was");
        bench.Settle();
        Assert.Equal(new LinkJunction(2, 0), bench.Cables[^1].Junction);
    }

    /// <summary>
    /// The branch begun on a new point leaves on the way the trunk runs
    /// there: the link being made is drawn from the dot, which is drawn over
    /// it in the trunk's colour, while the trunk keeps its shape.
    /// </summary>
    [Fact]
    public void TheBranchBeingMadeIsDrawnFromItsDot()
    {
        using var bench = new Bench { Capture = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Colour = TrunkColour });
        bench.Settle();
        Vector2 at = bench.OnPiece(1, 3, 0.5f);
        Vector2 way = bench.WayOnPiece(1, 3, 0.5f);
        bench.Frame(at, alt: true);
        bench.Frame(at, left: true, alt: true);
        Vector2 to = bench.InPin(2) + new Vector2(-60, 40);
        bench.Frame(to, left: true);
        bench.Frame(to, left: true);
        foreach (float t in new[] { 0.1f, 0.3f, 0.6f, 0.9f })
        {
            Vector2 expected = Bench.OnCurve(at, way, to, t);
            Assert.True(bench.NearestDrawn(MadeColour, expected) < OnTheCurve, $"nothing drawn at t = {t}");
        }
        Assert.True(bench.NearestDrawn(MadeColour, bench.OutPin(1) + new Vector2(10, 0)) > 20f, "drawn from the pin");
        Assert.InRange(bench.SpreadAcross(TrunkColour, at, way, 9f), 4.9f, 6f); // the dot, not big
        bench.Frame(Empty, left: true, escape: true);
        bench.Frame(Empty);
    }

    /// <summary>A branch begun on a bend point leaves on the way the trunk
    /// runs through that point, which is neither level nor along the chord
    /// across the point where the trunk turns sharply there.</summary>
    [Fact]
    public void TheBranchBeingMadeFromABendPointLeavesOnTheTrunksWay()
    {
        using var bench = new Bench { Capture = true };
        Cable trunk = Lopsided(bench);
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        Vector2 way = bench.WayAt(trunk, 0);
        Vector2 chord = Vector2.Normalize(bench.InPin(3) - bench.OutPin(1));
        Vector2 to = bench.InPin(2) + new Vector2(-60, 40);
        Assert.True(Apart(dot, way, Vector2.UnitX, to) > 8f && Apart(dot, way, chord, to) > 8f, "the scene's ways are too alike");

        bench.Frame(dot, alt: true);
        bench.Frame(dot, left: true, alt: true);
        Assert.Equal((true, 1, 0), (bench.Branching, bench.BranchTrunk, bench.BranchPoint));
        bench.Frame(to, left: true);
        bench.Frame(to, left: true);
        foreach (float t in new[] { 0.1f, 0.25f, 0.4f, 0.6f, 0.9f })
        {
            Vector2 expected = Bench.OnCurve(dot, way, to, t);
            Assert.True(bench.NearestDrawn(MadeColour, expected) < OnTheCurve, $"nothing drawn at t = {t}");
        }
        bench.Frame(to, left: true, escape: true);
        bench.Frame(to);
    }

    /// <summary>Let go of on empty canvas, the branch is left loose, the
    /// point added then, and the app's loose link hangs from it.</summary>
    [Fact]
    public void ABranchLetGoOfOnEmptyCanvasIsLeftLooseHangingFromItsPoint()
    {
        using var bench = new Bench();
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Colour = TrunkColour });
        bench.Settle();
        Vector2 at = bench.OnPiece(1, 3, 0.4f);
        bench.Frame(at, alt: true);
        bench.Frame(at, left: true, alt: true);
        bench.Frame(Empty, left: true);
        bench.Frame(Empty);
        Assert.Equal(1, bench.LeftLooseCount);
        Assert.Equal((true, 1, 0), (bench.Branching, bench.BranchTrunk, bench.BranchPoint));
        Assert.Equal(LinkPointEditKind.Added, Assert.Single(bench.AllEdits).Kind);
        bench.Settle();
        Cable loose = bench.Cables[^1];
        Assert.Equal((-1, new LinkJunction(1, 0)), (loose.End, loose.Junction));
        Assert.True(bench.Hangs(loose.Id));
    }

    /// <summary>Let go of with Escape, or a right press, the branch is
    /// dropped and the trunk gets no point.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABranchDroppedAddsNoPoint(bool right)
    {
        using var bench = new Bench();
        Cable trunk = new() { Id = 1, Start = Out(1), End = In(3), Colour = TrunkColour };
        bench.Cables.Add(trunk);
        bench.Settle();
        Vector2 at = bench.OnPiece(1, 3, 0.5f);
        bench.Frame(at, alt: true);
        bench.Frame(at, left: true, alt: true);
        bench.Frame(Empty, left: true);
        bench.Frame(Empty, left: true, right: right, escape: !right);
        Assert.Equal(1, bench.DroppedCount);
        bench.Frame(Empty);
        bench.Settle();
        Assert.Empty(bench.AllEdits);
        Assert.Empty(trunk.Points);
        Assert.Single(bench.Cables);
    }

    /// <summary>With links held on a click, an Alt click holds the branch,
    /// and a press on a pin makes it, adding the point.</summary>
    [Fact]
    public void AnAltClickHoldsABranch()
    {
        using var bench = new Bench(hold: true);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Colour = TrunkColour });
        bench.Settle();
        Vector2 at = bench.OnPiece(1, 3, 0.5f);
        bench.Frame(at, alt: true);
        bench.Frame(at, left: true, alt: true);
        bench.Frame(at);
        Assert.True(bench.Held);
        Assert.True(bench.Branching);
        Vector2 to = bench.InPin(2);
        bench.Frame(to);
        bench.Frame(to);
        Assert.True(bench.Branching);
        bench.Frame(to, left: true);
        Assert.Equal(1, bench.CreatedCount);
        Assert.True(bench.Branching);
        Assert.Single(bench.AllEdits);
        bench.Frame(to);
        bench.Settle();
        Assert.Equal(new LinkJunction(1, 0), bench.Cables[^1].Junction);
    }

    /// <summary>A held branch stays a branch through a pan begun while it
    /// is held, and is made one after it.</summary>
    [Fact]
    public void AHeldBranchStaysABranchThroughAPan()
    {
        using var bench = new Bench(hold: true);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Colour = TrunkColour });
        bench.Settle();
        Vector2 at = bench.OnPiece(1, 3, 0.5f);
        bench.Frame(at, alt: true);
        bench.Frame(at, left: true, alt: true);
        bench.Frame(at);
        bench.Frame(Empty);
        Assert.True(bench.Held && bench.Branching);
        bench.Frame(Empty, middle: true);
        Assert.True(bench.Branching, "not a branch as the pan began");
        Vector2 panned = Empty + new Vector2(20, 10);
        bench.Frame(panned, middle: true);
        Assert.True(bench.Branching, "not a branch while panning");
        bench.Frame(panned);
        Assert.True(bench.Held && bench.Branching);
        Vector2 to = bench.InPin(2);
        bench.Frame(to);
        bench.Frame(to);
        bench.Frame(to, left: true);
        Assert.Equal((1, true), (bench.CreatedCount, bench.Branching));
        bench.Frame(to);
        bench.Settle();
        Assert.Equal(new LinkJunction(1, 0), bench.Cables[^1].Junction);
    }

    /// <summary>A link begun from a pin after a branch was made is plain,
    /// though it leaves the same output.</summary>
    [Fact]
    public void ALinkFromAPinAfterABranchIsPlain()
    {
        using var bench = new Bench();
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Colour = TrunkColour });
        bench.Settle();
        Vector2 at = bench.OnPiece(1, 3, 0.5f);
        bench.Frame(at, alt: true);
        bench.Frame(at, left: true, alt: true);
        bench.Frame(bench.InPin(2), left: true);
        bench.Frame(bench.InPin(2));
        Assert.Equal((1, true), (bench.CreatedCount, bench.Branching));
        bench.Settle();

        bench.Frame(bench.OutPin(1));
        bench.Frame(bench.OutPin(1), left: true);
        Assert.Equal((true, Out(1), false), (bench.Started, bench.StartedAt, bench.Branching));
        bench.Frame(bench.InPin(4), left: true);
        Assert.False(bench.Branching);
        bench.Frame(bench.InPin(4));
        Assert.Equal((2, false), (bench.CreatedCount, bench.Branching));
        bench.Settle();
        Assert.Null(bench.Cables[^1].Junction);
        Assert.Single(bench.AllEdits);
    }

    /// <summary>With links made on snapping (an input's
    /// <see cref="AttributeFlags.EnableLinkCreationOnSnap"/>), a branch the
    /// app does not make is reported made again as it is let go of on the
    /// pin; its point is added once all the same.</summary>
    [Fact]
    public void ABranchMadeOnSnapAddsItsPointOnce()
    {
        using var bench = new Bench { SnapCreates = true, Refuses = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Colour = TrunkColour });
        bench.Settle();
        Vector2 at = bench.OnPiece(1, 3, 0.5f);
        bench.Frame(at, alt: true);
        bench.Frame(at, left: true, alt: true);
        Vector2 to = bench.InPin(2);
        bench.Frame((at + to) * 0.5f, left: true);
        bench.Frame(to, left: true);
        Assert.Equal((1, true), (bench.CreatedCount, bench.Branching));
        bench.Frame(to, left: true);
        bench.Frame(to);
        Assert.Equal((2, true), (bench.CreatedCount, bench.Branching));
        LinkPointEdit added = Assert.Single(bench.AllEdits);
        Assert.Equal((LinkPointEditKind.Added, 1, 0), (added.Kind, added.LinkId, added.Index));
    }

    /// <summary>The detach modifier held as well detaches the link, as
    /// without the branch modifier.</summary>
    [Fact]
    public void CtrlWithAltDetaches()
    {
        using var bench = new Bench();
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Colour = TrunkColour });
        bench.Settle();
        Vector2 at = bench.OnPiece(1, 3, 0.8f);
        bench.Frame(at, ctrl: true, alt: true);
        bench.Frame(at, left: true, ctrl: true, alt: true);
        Assert.Equal((1, 1), (bench.DestroyedCount, bench.LastDestroyed));
        Assert.False(bench.Started);
        Assert.False(bench.Branching);
        bench.Frame(Empty, left: true);
        bench.Frame(Empty, left: true, escape: true);
        bench.Frame(Empty);
    }

    /// <summary>The branch modifier held, a press on a pin begins a link
    /// from the pin, as ever, though the link on the pin is hovered.</summary>
    [Fact]
    public void AnAltPressOnAPinBeginsALinkFromThePin()
    {
        using var bench = new Bench();
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Colour = TrunkColour });
        bench.Settle();
        Vector2 at = bench.InPin(3);
        bench.Frame(at, alt: true);
        Assert.Equal((true, 1), (bench.LinkHovered, bench.HoveredLink));
        bench.Frame(at, left: true, alt: true);
        Assert.Equal((true, In(3)), (bench.Started, bench.StartedAt));
        Assert.False(bench.Branching);
        bench.Frame(Empty, left: true, escape: true);
        bench.Frame(Empty);
    }

    /// <summary>With no branch modifier set, or bend points not editable,
    /// an Alt press on a link selects it as any press does.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void WithoutTheModifierOrEditablePointsAnAltPressSelects(bool modifierSet, bool editable)
    {
        using var bench = new Bench(editable: editable);
        bench.BranchModifier = modifierSet ? ModifierKey.Alt : ModifierKey.None;
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Colour = TrunkColour });
        bench.Settle();
        Vector2 at = bench.OnPiece(1, 3, 0.5f);
        bench.Frame(at, alt: true);
        bench.Frame(at, left: true, alt: true);
        bench.Frame(at);
        Assert.False(bench.Started);
        Assert.True(bench.LinkSelected(1));
    }

    /// <summary>A loose link is no trunk: an Alt press on it selects
    /// it.</summary>
    [Fact]
    public void AnAltPressOnALooseLinkSelectsIt()
    {
        using var bench = new Bench();
        Cable loose = new() { Id = 1, Start = Out(1), End = -1, LooseEnd = bench.ToGrid(Empty), Colour = TrunkColour };
        bench.Cables.Add(loose);
        bench.Settle();
        Vector2 at = Bench.OnCurve(bench.OutPin(1), Vector2.UnitX, bench.ToScreen(loose.LooseEnd), 0.5f);
        bench.Frame(at, alt: true);
        Assert.Equal((true, 1), (bench.LinkHovered, bench.HoveredLink));
        bench.Frame(at, left: true, alt: true);
        bench.Frame(at);
        Assert.False(bench.Started);
        Assert.True(bench.LinkSelected(1));
    }

    /// <summary>A branch can have branches: Alt on a branch's own point
    /// hangs the new one there.</summary>
    [Fact]
    public void ABranchOfABranch()
    {
        using var bench = new Bench();
        var (trunk, branch) = Standard(bench);
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        branch.Points.Add(bench.ToGrid(Bench.OnCurve(dot, bench.WayAt(trunk, 0), bench.InPin(2), 0.5f)));
        bench.Settle();
        Vector2 at = bench.ToScreen(branch.Points[0]);
        bench.Frame(at, alt: true);
        bench.Frame(at, left: true, alt: true);
        Assert.Equal((true, 2, 0), (bench.Branching, bench.BranchTrunk, bench.BranchPoint));
        bench.Frame(bench.InPin(4), left: true);
        bench.Frame(bench.InPin(4));
        Assert.Equal(1, bench.CreatedCount);
        bench.Settle();
        Cable made = bench.Cables[^1];
        Assert.Equal(new LinkJunction(2, 0), made.Junction);
        Assert.True(bench.Hangs(made.Id));
    }

    /// <summary>Removing the point a branch hangs from (a double-click on
    /// the dot) is reported as any point's removal; the app drops the
    /// junction, and the branch goes back to its pin.</summary>
    [Fact]
    public void RemovingTheDotsPointLetsTheBranchGo()
    {
        using var bench = new Bench { Capture = true };
        var (trunk, branch) = Standard(bench);
        bench.DoubleClick(bench.ToScreen(trunk.Points[0]));
        LinkPointEdit removed = Assert.Single(bench.AllEdits);
        Assert.Equal((LinkPointEditKind.Removed, 1, 0), (removed.Kind, removed.LinkId, removed.Index));
        Assert.Null(branch.Junction);
        bench.Settle();
        Assert.False(bench.Hangs(2));
        Assert.True(bench.NearestDrawn(BranchColour, bench.OutPin(1)) < OnTheCurve);
    }

    // ----- carrying a junction -----

    /// <summary>
    /// A branch detached at its input end keeps its junction: the link being
    /// made is drawn from the dot and is a branch again when made. Detached
    /// at its dot (the press nearer the dot than the input, though farther
    /// from the output pin than the input), the dot end comes off and the
    /// input end stays.
    /// </summary>
    [Theory]
    [InlineData(0.85f, true)]
    [InlineData(0.4f, false)]
    public void ABranchDetachedAtItsInputKeepsItsJunction(float t, bool atInput)
    {
        using var bench = new Bench { Capture = true };
        var (trunk, _) = Standard(bench);
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        Vector2 way = bench.WayAt(trunk, 0);
        Vector2 at = Bench.OnCurve(dot, way, bench.InPin(2), t);
        float toDot = Vector2.Distance(at, dot), toIn = Vector2.Distance(at, bench.InPin(2)), toOut = Vector2.Distance(at, bench.OutPin(1));
        Assert.True(atInput ? toIn < toDot : toDot < toIn && toIn < toOut, "the press is not where the case needs it");
        bench.Frame(at, ctrl: true);
        bench.Frame(at, left: true, ctrl: true);
        Assert.Equal((1, 2), (bench.DestroyedCount, bench.LastDestroyed));
        Assert.Equal(atInput, bench.Branching);
        Vector2 to = atInput ? bench.InPin(4) : bench.OutPin(4);
        bench.Frame(to + new Vector2(0, 30), left: true);
        bench.Frame(to + new Vector2(0, 30), left: true);
        if (atInput)
        {
            Assert.True(bench.NearestDrawn(MadeColour, Bench.OnCurve(dot, way, to + new Vector2(0, 30), 0.2f)) < OnTheCurve);
        }
        bench.Frame(to, left: true);
        bench.Frame(to);
        Assert.Equal(1, bench.CreatedCount);
        // (reported output first, however it was made)
        Assert.Equal(atInput ? (Out(1), In(4)) : (Out(4), In(2)), (bench.LastCreatedStart, bench.LastCreatedEnd));
        Assert.Equal(atInput, bench.Branching);
        bench.Settle();
        Assert.Equal(atInput ? new LinkJunction(1, 0) : (LinkJunction?)null, bench.Cables[^1].Junction);
    }

    /// <summary>A loose branch picked up by its plug is still drawn from its
    /// dot, and is a branch again when made.</summary>
    [Fact]
    public void ALooseBranchPickedUpKeepsItsJunction()
    {
        using var bench = new Bench();
        var (trunk, branch) = Standard(bench);
        branch.End = -1;
        branch.LooseEnd = bench.ToGrid(Empty);
        bench.Settle();
        Assert.True(bench.Hangs(2));
        bench.Frame(Empty);
        bench.Frame(Empty, left: true);
        Assert.Equal((1, 2), (bench.DestroyedCount, bench.LastDestroyed));
        Assert.Equal((true, 1, 0), (bench.Branching, bench.BranchTrunk, bench.BranchPoint));
        bench.Frame(bench.InPin(2), left: true);
        bench.Frame(bench.InPin(2));
        Assert.Equal(1, bench.CreatedCount);
        Assert.True(bench.Branching);
        bench.Settle();
        Assert.Equal(new LinkJunction(1, 0), bench.Cables[^1].Junction);
        _ = trunk;
    }

    /// <summary>
    /// A trunk detached at its input end, its branches hung by the app from
    /// the link being made (<see cref="LinkJunction.OnLinkBeingMade"/>), are
    /// drawn from its point as it is dragged, and the dot with them; made
    /// again from the same output, the app hangs them from the new link.
    /// </summary>
    [Fact]
    public void BranchesHangFromATrunkBeingReplugged()
    {
        using var bench = new Bench { Capture = true };
        var (trunk, branch) = Standard(bench);
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        Vector2 at = Bench.OnCurve(dot, bench.WayAt(trunk, 0), bench.InPin(3), 0.8f);
        bench.Frame(at, ctrl: true);
        bench.Frame(at, left: true, ctrl: true);
        Assert.Equal(1, bench.LastDestroyed);
        Assert.Equal(LinkJunction.BeingMade(0), branch.Junction);
        Vector2 to = bench.InPin(4) + new Vector2(-20, 40);
        bench.Frame(to, left: true);
        bench.Frame(to, left: true);
        Assert.Equal(NodeEditor.TrunkBeingMade, bench.TrunkSlotOf(2));
        Assert.True(bench.NearestDrawn(BranchColour, dot) < OnTheCurve, "the branch is not drawn from the dot");
        Assert.True(bench.NearestDrawn(BranchColour, bench.OutPin(1)) > 30f, "the branch is drawn from its pin");
        // (across the way the link being made runs through the point, which
        // its own stroke barely spreads across)
        Vector2 across = NodeEditor.KnotTangent(bench.OutPin(1), dot, to);
        Assert.InRange(bench.SpreadAcross(MadeColour, dot, across, 9f), 4.9f, 6f);

        bench.Frame(bench.InPin(4), left: true);
        bench.Frame(bench.InPin(4));
        Assert.Equal((Out(1), In(4)), (bench.LastCreatedStart, bench.LastCreatedEnd));
        Cable replugged = bench.Cables[^1];
        Assert.Equal(new LinkJunction(replugged.Id, 0), branch.Junction);
        bench.Settle();
        Assert.True(bench.Hangs(2));
    }

    /// <summary>A branch on a point the link being made lacks (the app hangs
    /// every branch of a re-plugged trunk from it) hangs from
    /// nothing.</summary>
    [Fact]
    public void ABranchOnAPointTheLinkBeingMadeLacksHangsFromNothing()
    {
        using var bench = new Bench();
        var (trunk, _) = Standard(bench);
        Cable past = new() { Id = 3, Start = Out(1), End = In(4), Colour = BranchColour, Junction = new LinkJunction(1, 1) };
        bench.Cables.Add(past);
        bench.Settle();
        Assert.False(bench.Hangs(3));
        Vector2 at = Bench.OnCurve(bench.ToScreen(trunk.Points[0]), bench.WayAt(trunk, 0), bench.InPin(3), 0.8f);
        bench.Frame(at, ctrl: true);
        bench.Frame(at, left: true, ctrl: true);
        Assert.Equal((1, LinkJunction.BeingMade(1)), (bench.LastDestroyed, past.Junction));
        bench.Frame(Empty, left: true);
        bench.Frame(Empty, left: true);
        Assert.Equal((NodeEditor.TrunkBeingMade, -1), (bench.TrunkSlotOf(2), bench.TrunkSlotOf(3)));
        bench.Frame(Empty, left: true, escape: true);
        bench.Frame(Empty);
    }

    /// <summary>A branch detached at its input end with a branch of its own:
    /// the app hangs that one from the link being made, and it leaves its
    /// dot on the way the link being made runs through its point, from that
    /// link's own dot towards the mouse.</summary>
    [Fact]
    public void ABranchOfABranchBeingDraggedLeavesOnTheWayTheLinkBeingMadeRuns()
    {
        using var bench = new Bench { Capture = true };
        var (trunk, branch, twig) = Chain(bench);
        Vector2 fork = bench.ToScreen(trunk.Points[0]), dot = bench.ToScreen(branch.Points[0]);
        var last = NodeEditor.GetLinkPiece([fork, dot, bench.InPin(2)], 1, 0.1f, bench.WayAt(trunk, 0));
        Vector2 at = NodeEditor.EvalCubicBezier(0.8f, last.P0, last.P1, last.P2, last.P3);
        bench.Frame(at, ctrl: true);
        bench.Frame(at, left: true, ctrl: true);
        Assert.Equal((2, true), (bench.LastDestroyed, bench.Branching));
        Assert.Equal(LinkJunction.BeingMade(0), twig.Junction);
        Vector2 to = bench.InPin(2) + new Vector2(-30, 60);
        bench.Frame(to, left: true);
        bench.Frame(to, left: true);
        Assert.Equal(NodeEditor.TrunkBeingMade, bench.TrunkSlotOf(3));
        Vector2 way = NodeEditor.KnotTangent(fork, dot, to);
        Vector2 fromPin = NodeEditor.KnotTangent(bench.OutPin(1), dot, to);
        Vector2 toCorner = NodeEditor.KnotTangent(fork, dot, Vector2.Zero);
        Assert.True(Apart(dot, way, fromPin, bench.InPin(4)) > 8f && Apart(dot, way, toCorner, bench.InPin(4)) > 8f,
            "the scene's ways are too alike");
        foreach (float t in new[] { 0.1f, 0.25f, 0.4f, 0.6f, 0.9f })
        {
            Vector2 expected = Bench.OnCurve(dot, way, bench.InPin(4), t);
            Assert.True(bench.NearestDrawn(TwigColour, expected) < OnTheCurve, $"nothing drawn at t = {t}");
        }
        bench.Frame(to, left: true, escape: true);
        bench.Frame(to);
    }

    /// <summary>A trunk being re-plugged that is dropped instead: the app
    /// lets its branches go, and they return to their pins.</summary>
    [Fact]
    public void BranchesOfATrunkDroppedGoBackToTheirPins()
    {
        using var bench = new Bench();
        var (trunk, branch) = Standard(bench);
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        Vector2 at = Bench.OnCurve(dot, bench.WayAt(trunk, 0), bench.InPin(3), 0.8f);
        bench.Frame(at, ctrl: true);
        bench.Frame(at, left: true, ctrl: true);
        bench.Frame(Empty, left: true);
        bench.Frame(Empty, left: true, escape: true);
        Assert.Null(branch.Junction);
        bench.Frame(Empty);
        Assert.False(bench.Hangs(2));
    }

    /// <summary>A link being made hangs only branches from its own output:
    /// detached at its output end, the trunk holds none up.</summary>
    [Fact]
    public void ALinkBeingMadeFromAnotherPinHoldsNoBranches()
    {
        using var bench = new Bench();
        var (trunk, branch) = Standard(bench);
        Vector2 at = bench.OnLink(trunk, 0, 0.15f);
        bench.Frame(at, ctrl: true);
        bench.Frame(at, left: true, ctrl: true);
        Assert.Equal(1, bench.LastDestroyed);
        Assert.Equal(LinkJunction.BeingMade(0), branch.Junction);
        bench.Frame(Empty, left: true);
        bench.Frame(Empty, left: true);
        Assert.False(bench.Hangs(2));
        bench.Frame(Empty, left: true, escape: true);
        bench.Frame(Empty);
        _ = trunk;
    }

    /// <summary>The trunk gone while a branch is held, the branch is drawn
    /// from its pin and made as a plain link.</summary>
    [Fact]
    public void ABranchWhoseTrunkGoesWhileHeldIsMadePlain()
    {
        using var bench = new Bench(hold: true);
        Cable trunk = new() { Id = 1, Start = Out(1), End = In(3), Colour = TrunkColour };
        bench.Cables.Add(trunk);
        bench.Settle();
        Vector2 at = bench.OnPiece(1, 3, 0.5f);
        bench.Frame(at, alt: true);
        bench.Frame(at, left: true, alt: true);
        bench.Frame(at);
        Assert.True(bench.Held && bench.Branching);
        bench.Cables.Remove(trunk);
        bench.Frame(bench.InPin(2));
        Assert.True(bench.Held);
        Assert.False(bench.Branching);
        bench.Frame(bench.InPin(2), left: true);
        Assert.Equal(1, bench.CreatedCount);
        Assert.False(bench.Branching);
        Assert.Empty(bench.AllEdits);
        bench.Frame(bench.InPin(2));
    }

    // ----- allocation -----

    /// <summary>Warm frames allocate nothing (the plan's rule for the
    /// library) with branches drawn and in the minimap, a dot hovered and
    /// dragged, a branch made by Alt and left loose, and a trunk
    /// re-plugged with its branch hanging from it.</summary>
    [Fact]
    public void WarmFramesAllocateNothing()
    {
        using var bench = new Bench { MiniMap = true };
        var (trunk, _) = Standard(bench);
        Vector2 dot = bench.ToScreen(trunk.Points[0]);
        Vector2 onBranch = Bench.OnCurve(dot, bench.WayAt(trunk, 0), bench.InPin(2), 0.5f);
        Vector2 nearIn3 = Bench.OnCurve(dot, bench.WayAt(trunk, 0), bench.InPin(3), 0.8f);

        var frames = new List<(Vector2 Mouse, bool Left, bool Ctrl, bool Alt, bool Escape)>();
        void Add(Vector2 mouse, bool left = false, bool ctrl = false, bool alt = false, bool escape = false) =>
            frames.Add((mouse, left, ctrl, alt, escape));

        // Hover the branch and the dot; drag the dot and back.
        Add(onBranch);
        Add(dot);
        Add(dot, left: true);
        Add(dot + new Vector2(0, 20), left: true);
        Add(dot, left: true);
        Add(dot);
        // Alt from the dot to empty canvas, then Escape (nothing kept).
        Add(dot, alt: true);
        Add(dot, left: true, alt: true);
        Add(Empty, left: true);
        Add(Empty, left: true, escape: true);
        Add(Empty);
        // Re-plug the trunk in its own input: its branch hangs from it.
        Add(nearIn3, ctrl: true);
        Add(nearIn3, left: true, ctrl: true);
        Add(bench.InPin(3) + new Vector2(-30, 20), left: true);
        Add(bench.InPin(3), left: true);
        Add(bench.InPin(3));
        Add(Rest);

        long warm = 0;
        for (int pass = 0; pass < 5; pass++)
        {
            foreach (var f in frames)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                bench.Frame(f.Mouse, f.Left, ctrl: f.Ctrl, alt: f.Alt, escape: f.Escape);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (pass >= 3)
                {
                    warm += bytes;
                }
            }
        }
        Assert.True(bench.CreatedCount >= 5);
        Assert.Equal(2, bench.Cables.Count);
        Assert.True(bench.Hangs(2));
        Assert.Equal(0, warm);
    }

    /// <summary>A link the bench keeps: grid space; <see cref="End"/> -1 for
    /// a loose one. A link made again from one detached or picked up keeps
    /// its id.</summary>
    private sealed class Cable
    {
        public int Id, Start, End = -1;
        public Vector2 LooseEnd;
        public uint Colour;
        public float Outline;
        public readonly List<Vector2> Points = [];
        public LinkJunction? Junction;
    }

    private sealed class Bench : IDisposable
    {
        private static readonly Vector2 HostPos = new(20, 20), HostSize = new(760, 560);
        private static readonly Vector2 SpacerSize = new(100, 40);
        private static readonly Vector2[] NodeGrid = [default, new(40, 60), new(420, 20), new(420, 280), new(180, 330)];

        private readonly ImGuiContextPtr _gui;
        private readonly NodesContext _nodes;
        private readonly EditorContext _editor;
        private readonly Vector2[] _pos = new Vector2[5], _size = new Vector2[5], _grid = new Vector2[5];
        private readonly Vector2[] _inMin = new Vector2[5], _inMax = new Vector2[5];
        private readonly Vector2[] _outMin = new Vector2[5], _outMax = new Vector2[5];
        private readonly Stack<Cable> _spare = new();
        private Cable? _carried;
        private int _nextId = 101;
        private Vector2 _offset;

        /// <summary>The links, submitted each frame in order.</summary>
        public readonly List<Cable> Cables = new(16);

        /// <summary>Every edit reported so far (room for the warm frames'
        /// test, so its growing is no allocation of the library's).</summary>
        public readonly List<LinkPointEdit> AllEdits = new(1024);

        public bool MiniMap, Editable, Hold, Capture;

        /// <summary>Every attribute makes links on snapping
        /// (<see cref="AttributeFlags.EnableLinkCreationOnSnap"/>), and the
        /// bench makes no link the library reports made.</summary>
        public bool SnapCreates, Refuses;

        public ModifierKey BranchModifier = ModifierKey.Alt;

        public readonly List<(Vector2 Pos, uint Col)> Vertices = [];

        /// <summary>The queries, after the last frame's editor ended.</summary>
        public bool Started, Held, Dropped, LeftLoose, Branching, LinkHovered, PointHovered, NodeHovered;

        public int StartedAt, BranchTrunk, BranchPoint, HoveredLink, PointLink, PointIndex;

        public int DroppedCount, LeftLooseCount, CreatedCount, DestroyedCount;

        public int LastCreatedStart, LastCreatedEnd, LastDestroyed;

        public Bench(bool hold = false, bool editable = true)
        {
            _gui = HeadlessImGui.Create(new Vector2(800, 600));
            ImGui.GetIO().ConfigInputTrickleEventQueue = false;
            _nodes = NodeEditor.CreateContext();
            NodeEditor.SetCurrentContext(_nodes);
            _editor = NodeEditor.EditorContextCreate();
            NodeEditor.EditorContextSet(_editor);
            NodeEditor.GetIO().LinkDetachWithModifierClick = ModifierKey.Ctrl;
            Hold = hold;
            Editable = editable;
            NodesStyle style = NodeEditor.GetStyle();
            style.Colors[(int)NodesCol.Link] = MadeColour;
            style.Colors[(int)NodesCol.LinkHovered] = HoveredColour;
            style.Colors[(int)NodesCol.LinkSelected] = SelectedColour;
            style.Colors[(int)NodesCol.LinkOutline] = OutlineColour;
            style.Colors[(int)NodesCol.LinkOutlineHovered] = OutlineColour;
            style.Colors[(int)NodesCol.LinkOutlineSelected] = OutlineColour;
            style.Colors[(int)NodesCol.MiniMapLink] = MiniMapLinkColour;
            for (int id = 1; id <= 4; id++)
            {
                NodeEditor.SetNodeGridSpacePos(id, NodeGrid[id]);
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
            Assert.False(LinkHovered || NodeHovered, "the box begins on something");
            Frame(from, left: true);
            Frame(to, left: true);
            Frame(to);
        }

        public void SelectLink(int id)
        {
            MakeCurrent();
            NodeEditor.SelectLink(id);
        }

        public void ClearSelection()
        {
            MakeCurrent();
            NodeEditor.ClearLinkSelection();
        }

        public bool LinkSelected(int id)
        {
            MakeCurrent();
            return NodeEditor.IsLinkSelected(id);
        }

        /// <summary>Whether the link hangs from a junction this frame.</summary>
        public bool Hangs(int id) => TrunkSlotOf(id) != -1;

        /// <summary>The trunk the library found for the link this frame: a
        /// slot, -1, or <see cref="NodeEditor.TrunkBeingMade"/>.</summary>
        public int TrunkSlotOf(int id) => _editor.Links.Pool[_editor.Links.IdToIndex(id)].TrunkIdx;

        public Vector2 ToScreen(Vector2 grid) => grid + _offset;

        public Vector2 ToGrid(Vector2 screen) => screen - _offset;

        public Vector2 OutPin(int id) => new(_pos[id].X + _size[id].X, (_outMin[id].Y + _outMax[id].Y) * 0.5f);

        public Vector2 InPin(int id) => new(_pos[id].X, (_inMin[id].Y + _inMax[id].Y) * 0.5f);

        public Vector2 PinOf(int attribute) => attribute % 10 == 2 ? OutPin(attribute / 10) : InPin(attribute / 10);

        /// <summary>Halfway along the straight line between two pins, in grid
        /// space.</summary>
        public Vector2 Middle(int a, int b) => ToGrid((PinOf(a) + PinOf(b)) * 0.5f);

        /// <summary>A point <paramref name="t"/> of the way along the straight
        /// line from node <paramref name="from"/>'s output to node
        /// <paramref name="to"/>'s input (on a link with no points only where
        /// the curve crosses it, at the middle).</summary>
        public Vector2 Straight(int from, int to, float t) => Vector2.Lerp(OutPin(from), InPin(to), t);

        /// <summary>The point at <paramref name="t"/> along a link with no
        /// points from node <paramref name="from"/>'s output to node
        /// <paramref name="to"/>'s input.</summary>
        public Vector2 OnPiece(int from, int to, float t) => OnCurve(OutPin(from), Vector2.UnitX, InPin(to), t);

        /// <summary>The way a link with no points between the same pins
        /// runs at <paramref name="t"/>, as the bisector of the directions to
        /// its ends from there would make a new point run.</summary>
        public Vector2 WayOnPiece(int from, int to, float t) =>
            NodeEditor.KnotTangent(OutPin(from), OnPiece(from, to, t), InPin(to));

        /// <summary>The point at <paramref name="t"/> along a one-piece curve
        /// from <paramref name="start"/>, leaving on <paramref name="way"/>,
        /// to <paramref name="end"/>, as the library draws it.</summary>
        public static Vector2 OnCurve(Vector2 start, Vector2 way, Vector2 end, float t)
        {
            var c = NodeEditor.GetLinkPiece([start, end], 0, 0.1f, way);
            return OnPolyline(c, t);
        }

        /// <summary>The point at <paramref name="t"/> along a link from a pin
        /// (not a branch) on its piece <paramref name="piece"/>.</summary>
        public Vector2 OnLink(Cable link, int piece, float t)
        {
            var knots = new List<Vector2> { PinOf(link.Start) };
            foreach (Vector2 point in link.Points) knots.Add(ToScreen(point));
            knots.Add(PinOf(link.End));
            var c = NodeEditor.GetLinkPiece(CollectionsMarshal.AsSpan(knots), piece, 0.1f);
            return OnPolyline(c, t);
        }

        /// <summary>The curve's point at the vertex of its drawn polyline
        /// nearest <paramref name="t"/>, where the stroke has vertices about
        /// it.</summary>
        private static Vector2 OnPolyline(NodeEditor.CubicBezier c, float t)
        {
            float snapped = MathF.Round(t * c.NumSegments) / c.NumSegments;
            return NodeEditor.EvalCubicBezier(snapped, c.P0, c.P1, c.P2, c.P3);
        }

        /// <summary>The way a trunk (from a pin, not itself a branch) runs
        /// through its point <paramref name="k"/>.</summary>
        public Vector2 WayAt(Cable trunk, int k)
        {
            Vector2 before = k == 0 ? PinOf(trunk.Start) : ToScreen(trunk.Points[k - 1]);
            Vector2 after = k + 1 == trunk.Points.Count ? PinOf(trunk.End) : ToScreen(trunk.Points[k + 1]);
            return NodeEditor.KnotTangent(before, ToScreen(trunk.Points[k]), after);
        }

        public Vector2 MiniMapSpace(Vector2 screen)
        {
            MakeCurrent();
            return NodeEditor.ScreenSpaceToMiniMapSpace(_editor, screen);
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

        public int CountNear(uint colour, Vector2 centre, float within)
        {
            int count = 0;
            foreach (var (pos, col) in Vertices)
            {
                if ((col & 0xFFFFFF) == (colour & 0xFFFFFF) && Vector2.Distance(pos, centre) <= within) count++;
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

        public void Frame(
            Vector2 mouse, bool left = false, bool right = false, bool ctrl = false, bool alt = false, bool escape = false,
            bool middle = false)
        {
            MakeCurrent();
            var io = ImGui.GetIO();
            io.AddMousePosEvent(mouse.X, mouse.Y);
            io.AddMouseButtonEvent(0, left);
            io.AddMouseButtonEvent(1, right);
            io.AddMouseButtonEvent(2, middle);
            io.AddKeyEvent(ImGuiKey.LeftCtrl, ctrl);
            io.AddKeyEvent(ImGuiKey.ModCtrl, ctrl);
            io.AddKeyEvent(ImGuiKey.LeftAlt, alt);
            io.AddKeyEvent(ImGuiKey.ModAlt, alt);
            io.AddKeyEvent(ImGuiKey.Escape, escape);
            ImGui.NewFrame();
            NodesIO nodesIo = NodeEditor.GetIO();
            nodesIo.LooseLinkEnds = true;
            nodesIo.EditableLinkPoints = Editable;
            nodesIo.HoldLinksOnClick = Hold;
            nodesIo.LinkBranchModifier = BranchModifier;
            ImGui.SetNextWindowPos(HostPos);
            ImGui.SetNextWindowSize(HostSize);
            ImGui.Begin("host",
                ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings |
                ImGuiWindowFlags.NoBringToFrontOnFocus);
            NodeEditor.BeginNodeEditor();
            if (SnapCreates) NodeEditor.PushAttributeFlag(AttributeFlags.EnableLinkCreationOnSnap);
            for (int id = 1; id <= 4; id++) DrawNode(id);
            if (SnapCreates) NodeEditor.PopAttributeFlag();
            foreach (Cable cable in Cables)
            {
                Submit(cable);
            }
            if (MiniMap)
            {
                NodeEditor.MiniMap(0.2f, MiniMapLocation.BottomRight);
            }
            NodeEditor.EndNodeEditor();
            Started = NodeEditor.IsLinkStarted(out StartedAt);
            Held = NodeEditor.IsLinkHeld(out _);
            Dropped = NodeEditor.IsLinkDropped(out _);
            LeftLoose = NodeEditor.IsLinkLeftLoose(out int leftAt, out Vector2 leftEnd);
            bool created = NodeEditor.IsLinkCreated(out int createdStart, out int createdEnd);
            bool destroyed = NodeEditor.IsLinkDestroyed(out int destroyedId);
            Branching = NodeEditor.IsLinkBranching(out BranchTrunk, out BranchPoint);
            LinkHovered = NodeEditor.IsLinkHovered(out HoveredLink);
            PointHovered = NodeEditor.IsLinkPointHovered(out PointLink, out PointIndex);
            NodeHovered = NodeEditor.IsNodeHovered(out _);

            // The app makes the edits to its copies, in order, and keeps its
            // junctions on the points they hang from.
            foreach (LinkPointEdit edit in NodeEditor.GetLinkPointEdits())
            {
                AllEdits.Add(edit);
                Cable cable = Find(edit.LinkId);
                switch (edit.Kind)
                {
                    case LinkPointEditKind.Added:
                        cable.Points.Insert(edit.Index, edit.Position);
                        MoveJunctions(edit.LinkId, edit.Index, 1);
                        break;
                    case LinkPointEditKind.Moved: cable.Points[edit.Index] = edit.Position; break;
                    case LinkPointEditKind.Removed:
                        cable.Points.RemoveAt(edit.Index);
                        MoveJunctions(edit.LinkId, edit.Index, -1);
                        break;
                    case LinkPointEditKind.EndMoved: cable.LooseEnd = edit.Position; break;
                }
            }
            if (destroyed)
            {
                DestroyedCount++;
                LastDestroyed = destroyedId;
                _carried = Find(destroyedId);
                Cables.Remove(_carried);
                HangFromTheLinkBeingMade(destroyedId);
            }
            if (created)
            {
                CreatedCount++;
                (LastCreatedStart, LastCreatedEnd) = (createdStart, createdEnd);
                if (!Refuses)
                {
                    Cable made = Make(createdStart);
                    made.End = createdEnd;
                    Replug(made);
                }
            }
            if (Dropped)
            {
                DroppedCount++;
                Replug(null);
            }
            if (LeftLoose)
            {
                LeftLooseCount++;
                Cable made = Make(leftAt);
                made.End = -1;
                made.LooseEnd = leftEnd;
                Replug(null);
            }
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

        private static void Submit(Cable cable)
        {
            NodeEditor.PushColorStyle(NodesCol.Link, cable.Colour);
            NodeEditor.PushStyleVar(NodesStyleVar.LinkOutlineThickness, cable.Outline);
            ReadOnlySpan<Vector2> points = CollectionsMarshal.AsSpan(cable.Points);
            if (cable.End != -1)
            {
                if (cable.Junction is { } junction)
                    NodeEditor.Link(cable.Id, cable.Start, cable.End, points, junction);
                else
                    NodeEditor.Link(cable.Id, cable.Start, cable.End, points);
            }
            else if (cable.Junction is { } junction)
            {
                NodeEditor.LooseLink(cable.Id, cable.Start, cable.LooseEnd, points, junction);
            }
            else
            {
                NodeEditor.LooseLink(cable.Id, cable.Start, cable.LooseEnd, points);
            }
            NodeEditor.PopStyleVar();
            NodeEditor.PopColorStyle();
        }

        /// <summary>A new link from a link made or left loose: the one
        /// carried, or a new one, a branch if the library says so.</summary>
        private Cable Make(int start)
        {
            Cable made = _spare.Count > 0 ? _spare.Pop() : new Cable();
            made.Id = _carried?.Id ?? _nextId++;
            made.Start = start;
            made.Points.Clear();
            made.Colour = BranchColour;
            made.Outline = 0f;
            if (_carried is not null)
            {
                made.Points.AddRange(_carried.Points);
                made.Colour = _carried.Colour;
                made.Outline = _carried.Outline;
            }
            made.Junction = Branching ? new LinkJunction(BranchTrunk, BranchPoint) : null;
            Cables.Add(made);
            return made;
        }

        /// <summary>A trunk taken away: its branches hang from the link being
        /// made.</summary>
        private void HangFromTheLinkBeingMade(int trunkId)
        {
            foreach (Cable cable in Cables)
            {
                if (cable.Junction is { OnLinkBeingMade: false } j && j.TrunkLinkId == trunkId)
                {
                    cable.Junction = LinkJunction.BeingMade(j.PointIndex);
                }
            }
        }

        /// <summary>The link being made ended: branches hanging from it hang
        /// from <paramref name="made"/> if it runs from the carried link's
        /// output, and otherwise from nothing.</summary>
        private void Replug(Cable? made)
        {
            bool sameOutput = made is not null && made.End != -1 && _carried is not null &&
                OutputOf(made.Start, made.End) == OutputOf(_carried.Start, _carried.End);
            foreach (Cable cable in Cables)
            {
                if (cable.Junction is { OnLinkBeingMade: true } j)
                {
                    cable.Junction = sameOutput ? new LinkJunction(made!.Id, j.PointIndex) : null;
                }
            }
            if (_carried is not null) _spare.Push(_carried);
            _carried = null;
        }

        private static int OutputOf(int start, int end) => start % 10 == 2 ? start : end;

        private void MoveJunctions(int trunkId, int index, int by)
        {
            foreach (Cable cable in Cables)
            {
                if (cable.Junction is not { OnLinkBeingMade: false } j || j.TrunkLinkId != trunkId) continue;
                if (by < 0 && j.PointIndex == index)
                {
                    cable.Junction = null;
                }
                else if (j.PointIndex >= index && (by > 0 || j.PointIndex > index))
                {
                    cable.Junction = j with { PointIndex = j.PointIndex + by };
                }
            }
        }

        private Cable Find(int id)
        {
            foreach (Cable cable in Cables)
            {
                if (cable.Id == id) return cable;
            }
            throw new InvalidOperationException($"no link {id}");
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
