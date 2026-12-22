using System.Numerics;
using System.Runtime.InteropServices;
using ImPatch;
using Hexa.NET.ImGui;

namespace ImPatch.Tests;

/// <summary>
/// Labels on links and beside pins (docs/cable-features.md#labels), headless,
/// frame by frame. The bench is the app: it submits its links each frame (two
/// pins, or a pin and a free end; bend points; a junction), each in its own
/// colour, with a label and a label colour of its own when it has them, and
/// gives its pins the labels it holds. Four nodes, each with an input pin, a
/// button and an output pin: nodes 1 and 2 level with each other (so a link
/// between them runs straight and level), node 3 below node 2, node 4 below
/// between them.
/// </summary>
[Collection(ImGuiContextCollection.Name)]
public sealed class NodeEditorLabelTests
{
    /// <summary>Where the mouse waits: on the display, off the host
    /// window.</summary>
    private static readonly Vector2 Rest = new(795, 595);

    private const uint LinkColour = 0xFF3050D0, OtherColour = 0xFFD0A030, TwigColour = 0xFF50F070;

    private const uint HoveredColour = 0xFFC02040, SelectedColour = 0xFF4060E0, OutlineColour = 0xFF8020E0;

    private const uint TextColour = 0xFF10F0F0, OtherTextColour = 0xFFF010F0, StyleTextColour = 0xFF0A0A0A;

    private const uint PinColour = 0xFF20C0A0, PinHoveredColour = 0xFFA0F020, PinTextColour = 0xFF6010B0;
    private const uint PinOutlineColour = 0xFF40A0F0, OtherPinOutline = 0xFF904010;

    private static int In(int node) => node * 10;

    private static int Out(int node) => node * 10 + 2;

    /// <summary>The middle, by length, of a piece of curve: measured on
    /// 4,000 samples, not on the polyline the library draws.</summary>
    private static Vector2 ArcMiddle(NodeEditor.CubicBezier c, out float length)
    {
        const int Samples = 4000;
        var points = new Vector2[Samples + 1];
        var walked = new float[Samples + 1];
        for (int i = 0; i <= Samples; i++)
        {
            points[i] = NodeEditor.EvalCubicBezier(i / (float)Samples, c.P0, c.P1, c.P2, c.P3);
            if (i > 0) walked[i] = walked[i - 1] + Vector2.Distance(points[i - 1], points[i]);
        }
        length = walked[Samples];
        float half = 0.5f * length;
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

    private static NodeEditor.CubicBezier Piece(Vector2[] knots, int i, Vector2 startWay) =>
        NodeEditor.GetLinkPiece(knots, i, 0.1f, startWay);

    /// <summary>The way a link through these knots runs through knot
    /// <paramref name="k"/>, as the library bends it.</summary>
    private static Vector2 WayThrough(Vector2[] knots, int k) => NodeEditor.KnotTangent(knots[k - 1], knots[k], knots[k + 1]);

    private static void AssertNear(Vector2 expected, Vector2 actual) =>
        Assert.True(Vector2.Distance(expected, actual) < 0.01f, $"{actual}, not {expected}");

    // ----- where a link's label sits -----

    /// <summary>A link with no points: its label's tag is centred on the
    /// middle of its curve by length (here, the curve running level, half
    /// way between its pins), in screen pixels.</summary>
    [Fact]
    public void ALinksLabelSitsOnTheMiddleOfItsCurve()
    {
        using var bench = new Bench();
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Label = "16" });
        bench.Settle();
        Vector2 expected = ArcMiddle(Piece([bench.OutPin(1), bench.InPin(2)], 0, Vector2.UnitX), out _);
        Vector2 centre = bench.LabelCentre(1);
        Assert.True(Vector2.Distance(centre, expected) < 1.2f, $"label at {centre}, the middle is {expected}");
        Assert.True(Vector2.Distance(expected, (bench.OutPin(1) + bench.InPin(2)) * 0.5f) < 1f, "the scene's pins should be level");
    }

    /// <summary>A bent link: the label sits on the middle of its longest
    /// piece, whichever piece that is, and well clear of the bend
    /// point.</summary>
    [Theory]
    [InlineData(0.25f, 1)]
    [InlineData(0.75f, 0)]
    public void OnABentLinkTheLabelSitsOnTheMiddleOfItsLongestPiece(float along, int longest)
    {
        using var bench = new Bench();
        Vector2 point = Vector2.Lerp(bench.OutPin(1), bench.InPin(3), along) + new Vector2(0, -30);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Label = "4", Points = { bench.ToGrid(point) } });
        bench.Settle();
        Vector2[] knots = [bench.OutPin(1), point, bench.InPin(3)];
        Vector2 first = ArcMiddle(Piece(knots, 0, Vector2.UnitX), out float firstLength);
        Vector2 second = ArcMiddle(Piece(knots, 1, Vector2.UnitX), out float secondLength);
        Assert.Equal(longest, secondLength > firstLength ? 1 : 0);
        Vector2 expected = longest == 1 ? second : first;
        Vector2 centre = bench.LabelCentre(1);
        Assert.True(Vector2.Distance(centre, expected) < 1.2f, $"label at {centre}, the longest piece's middle is {expected}");
        Assert.True(Vector2.Distance(centre, point) > 25f, "the label sits on the bend point");
    }

    /// <summary>
    /// A sharp, lopsided corner (a straight scene can't tell the candidate
    /// places apart): a point 60 px straight below node 1's output, so the
    /// link drops, turns hard and runs to node 3's input. The label sits on
    /// the middle by length of the long piece, on the curve, and the scene
    /// keeps it apart from every other place it could have gone: the corner,
    /// the middle of the whole curve, the middle of the long piece's chord,
    /// its curve at t = 0.5, and the short piece's middle.
    /// </summary>
    [Fact]
    public void OnASharpLopsidedCornerTheLabelSitsHalfWayAlongTheLongPiece()
    {
        using var bench = new Bench { Capture = true };
        Vector2 corner = bench.OutPin(1) + new Vector2(0, 60);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Label = "16", Points = { bench.ToGrid(corner) } });
        bench.Settle();
        Vector2[] knots = [bench.OutPin(1), corner, bench.InPin(3)];
        var shortPiece = Piece(knots, 0, Vector2.UnitX);
        var longPiece = Piece(knots, 1, Vector2.UnitX);
        Vector2 shortMiddle = ArcMiddle(shortPiece, out float shortLength);
        Vector2 expected = ArcMiddle(longPiece, out float longLength);
        Assert.True(longLength > 2f * shortLength);
        Vector2 way = WayThrough(knots, 1);
        Assert.True(MathF.Abs(way.X) > 0.3f && MathF.Abs(way.Y) > 0.3f, $"the corner's way {way} is level or upright");

        Vector2 centre = bench.LabelCentre(1);
        Assert.True(Vector2.Distance(centre, expected) < 1.2f, $"label at {centre}, the long piece's middle is {expected}");

        // The other places, each far enough off (over twice the 1.2 px the
        // check above allows) for it to tell.
        Vector2 parameterMiddle = NodeEditor.EvalCubicBezier(0.5f, longPiece.P0, longPiece.P1, longPiece.P2, longPiece.P3);
        Vector2 chordMiddle = (longPiece.P0 + longPiece.P3) * 0.5f;
        Vector2 wholeMiddle = WholeArcMiddle([shortPiece, longPiece]);
        foreach (var (name, other) in new[]
                 {
                     ("the corner", corner), ("the whole curve's middle", wholeMiddle), ("the chord's middle", chordMiddle),
                     ("t = 0.5", parameterMiddle), ("the short piece's middle", shortMiddle),
                 })
        {
            Assert.True(Vector2.Distance(expected, other) > 3f, $"the scene can't tell the label's place from {name}: {Vector2.Distance(expected, other):F2} px");
        }

        // On the curve as drawn: the link's own stroke passes under the tag
        // (a 3 px stroke has no vertex on its centre line, but 2.5 px off it,
        // and the tag is placed on whole pixels).
        bench.ClearLabels();
        bench.Settle();
        float off = bench.NearestDrawn(LinkColour, centre);
        Assert.True(off < 2.5f + 1.5f, $"the label is {off:F2} px off the drawn curve");
    }

    /// <summary>The middle by length of a curve made of these pieces.</summary>
    private static Vector2 WholeArcMiddle(NodeEditor.CubicBezier[] pieces)
    {
        float total = 0f;
        foreach (var p in pieces)
        {
            ArcMiddle(p, out float length);
            total += length;
        }
        float half = 0.5f * total;
        foreach (var p in pieces)
        {
            ArcMiddle(p, out float length);
            if (half <= length)
            {
                const int Samples = 4000;
                float walked = 0f;
                Vector2 last = p.P0;
                for (int i = 1; i <= Samples; i++)
                {
                    Vector2 next = NodeEditor.EvalCubicBezier(i / (float)Samples, p.P0, p.P1, p.P2, p.P3);
                    walked += Vector2.Distance(last, next);
                    if (walked >= half) return next;
                    last = next;
                }
            }
            half -= length;
        }
        return pieces[^1].P3;
    }

    /// <summary>A branch: its label sits on its own curve, which starts at
    /// its dot on the trunk's way (here a sharp, lopsided corner, so the way
    /// is far from level), not at its output pin; the trunk's label sits on
    /// the trunk.</summary>
    [Fact]
    public void ABranchsLabelSitsOnItsOwnCurveFromItsDot()
    {
        using var bench = new Bench();
        Vector2 dot = bench.OutPin(1) + new Vector2(0, 60);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Label = "16", Points = { bench.ToGrid(dot) } });
        bench.Cables.Add(new Cable { Id = 2, Start = Out(1), End = In(2), Label = "8", Junction = new LinkJunction(1, 0) });
        bench.Settle();
        Assert.True(bench.Hangs(2));
        Vector2[] trunk = [bench.OutPin(1), dot, bench.InPin(3)];
        Vector2 way = WayThrough(trunk, 1);
        Vector2 expected = ArcMiddle(Piece([dot, bench.InPin(2)], 0, way), out _);
        Vector2 fromThePin = ArcMiddle(Piece([bench.OutPin(1), bench.InPin(2)], 0, Vector2.UnitX), out _);
        Vector2 leavingLevel = ArcMiddle(Piece([dot, bench.InPin(2)], 0, Vector2.UnitX), out _);
        Assert.True(Vector2.Distance(expected, fromThePin) > 8f && Vector2.Distance(expected, leavingLevel) > 3f,
            $"the scene can't tell them apart: {Vector2.Distance(expected, fromThePin):F2} px from the pin's, {Vector2.Distance(expected, leavingLevel):F2} px from leaving level");

        Vector2 centre = bench.LabelCentre(2);
        Assert.True(Vector2.Distance(centre, expected) < 1.2f, $"branch label at {centre}, its curve's middle is {expected}");
        Vector2 trunkLabel = ArcMiddle(Piece(trunk, 1, Vector2.UnitX), out _);
        Assert.True(Vector2.Distance(bench.LabelCentre(1), trunkLabel) < 1.2f);
    }

    /// <summary>A branch of a branch: its label sits on its curve from its
    /// own dot, which leaves on the way its trunk (itself a branch, drawn
    /// from its dot) runs there.</summary>
    [Fact]
    public void ABranchOfABranchsLabelSitsOnItsCurveFromItsDot()
    {
        using var bench = new Bench();
        Vector2 dot = Vector2.Lerp(bench.OutPin(1), bench.InPin(3), 0.4f) + new Vector2(0, 40);
        Vector2 twigDot = dot + new Vector2(60, -90);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(3), Points = { bench.ToGrid(dot) } });
        bench.Cables.Add(new Cable { Id = 2, Start = Out(1), End = In(2), Junction = new LinkJunction(1, 0), Points = { bench.ToGrid(twigDot) } });
        bench.Cables.Add(new Cable { Id = 3, Start = Out(1), End = In(4), Colour = TwigColour, Label = "2", Junction = new LinkJunction(2, 0) });
        bench.Settle();
        Assert.True(bench.Hangs(3));
        Vector2 way = WayThrough([dot, twigDot, bench.InPin(2)], 1);
        Vector2 expected = ArcMiddle(Piece([twigDot, bench.InPin(4)], 0, way), out _);
        Vector2 centre = bench.LabelCentre(3);
        Assert.True(Vector2.Distance(centre, expected) < 1.2f, $"twig label at {centre}, its curve's middle is {expected}");
    }

    /// <summary>A loose link: its label sits on the middle of its curve's
    /// longest piece, which runs to its free end.</summary>
    [Fact]
    public void ALooseLinksLabelSitsOnItsCurveToItsFreeEnd()
    {
        using var bench = new Bench();
        Vector2 end = bench.OutPin(1) + new Vector2(260, 200);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = -1, LooseEnd = bench.ToGrid(end), Label = "3" });
        bench.Settle();
        Vector2 expected = ArcMiddle(Piece([bench.OutPin(1), end], 0, Vector2.UnitX), out _);
        Vector2 centre = bench.LabelCentre(1);
        Assert.True(Vector2.Distance(centre, expected) < 1.2f, $"label at {centre}, the curve's middle is {expected}");
    }

    // ----- what a link's label looks like -----

    /// <summary>
    /// The tag: filled in the link's colour for its state (at rest, hovered,
    /// selected), over the link's outline when it has one, with the text in
    /// the label colour the link was submitted with. The link runs level
    /// through the tag's middle, so the tag's upper band lies clear of the
    /// link's own stroke.
    /// </summary>
    [Fact]
    public void TheTagIsInTheLinksColourForItsStateWithItsOwnTextColour()
    {
        using var bench = new Bench { Capture = true };
        var link = new Cable { Id = 1, Start = Out(1), End = In(2), Label = "16", TextColour = TextColour };
        bench.Cables.Add(link);
        bench.Settle();
        Assert.True(bench.InTagTop(LinkColour, 1) > 0, "no tag in the link's colour");
        Assert.True(bench.InTag(TextColour, 1) > 0, "no text in the link's label colour");
        Assert.Equal(0, bench.AboveTag(OutlineColour, 1));

        bench.Frame(bench.LabelCentre(1));
        Assert.True(bench.LinkHovered);
        Assert.True(bench.InTagTop(HoveredColour, 1) > 0, "the hovered link's tag");
        Assert.Equal(0, bench.InTagTop(LinkColour, 1));

        bench.Frame(Rest);
        bench.SelectLink(1);
        bench.Settle();
        Assert.True(bench.InTagTop(SelectedColour, 1) > 0, "the selected link's tag");
        Assert.Equal(0, bench.InTagTop(LinkColour, 1));

        bench.ClearSelection();
        link.Outline = 2f;
        bench.Settle();
        Assert.True(bench.AboveTag(OutlineColour, 1) > 0, "no outline round the tag");
        Assert.True(bench.InTagTop(LinkColour, 1) > 0);
    }

    /// <summary>The label colour is each link's own, taken when it is
    /// submitted (as its colours are), not the style's when the editor
    /// ends.</summary>
    [Fact]
    public void EachLinkTakesItsLabelColourWhenSubmitted()
    {
        using var bench = new Bench { Capture = true, UseStyleTextColour = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Label = "4", TextColour = TextColour });
        bench.Cables.Add(new Cable { Id = 2, Start = Out(1), End = In(3), Label = "4", TextColour = OtherTextColour, Colour = OtherColour });
        bench.Cables.Add(new Cable { Id = 3, Start = Out(4), End = In(3), Label = "4", Colour = TwigColour });
        bench.Settle();
        Assert.True(bench.InTag(TextColour, 1) > 0);
        Assert.Equal(0, bench.InTag(OtherTextColour, 1));
        Assert.True(bench.InTag(OtherTextColour, 2) > 0);
        Assert.Equal(0, bench.InTag(TextColour, 2));
        Assert.True(bench.InTag(StyleTextColour, 3) > 0, "the style's colour, pushed for none");
    }

    /// <summary>The tag is the text at the labels' font size plus the
    /// padding each side, in screen pixels: a set font size holds whatever
    /// size ImGui's font is (an app's zoom), and 0 follows ImGui's.</summary>
    [Fact]
    public void TheTagsSizeIsTheTextsAtTheLabelFontSizePlusThePadding()
    {
        using var bench = new Bench();
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Label = "16" });
        bench.Settle();
        Vector2 small = bench.LabelSize(1);
        Assert.InRange(small.Y, 13f + 2f - 0.01f, 13f + 2f + 0.01f); // the default font, 13 px, and 1 px each side

        bench.Style.LabelPadding = new Vector2(10f, 4f);
        bench.Settle();
        AssertNear(small + new Vector2(14f, 6f), bench.LabelSize(1));

        bench.Style.LabelPadding = new Vector2(3f, 1f);
        bench.FontSize = 26f;
        bench.Settle();
        Vector2 followed = bench.LabelSize(1);
        Assert.InRange(followed.Y, 26f + 2f - 0.01f, 26f + 2f + 0.01f);
        Assert.True(followed.X > small.X + 5f);

        bench.Style.LabelFontSize = 13f;
        bench.Settle();
        AssertNear(small, bench.LabelSize(1));

        bench.FontSize = null;
        bench.Style.LabelFontSize = 20f;
        bench.Settle();
        Assert.InRange(bench.LabelSize(1).Y, 20f + 2f - 0.01f, 20f + 2f + 0.01f);
    }

    /// <summary>A tag's ends are round: its fill comes nowhere near the
    /// corners of its rectangle (its rounding is about half its height, so
    /// the nearest the fill comes is (√2 − 1) times that), but reaches the
    /// middle of each end.</summary>
    [Fact]
    public void ATagsEndsAreRound()
    {
        using var bench = new Bench { Capture = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Label = "16" });
        bench.PinLabels[Out(4)] = "3";
        bench.Settle();
        foreach (var (fill, tag) in new[] { (LinkColour, bench.TagRect(1)), (PinColour, bench.PinTagRect(Out(4))) })
        {
            Vector2 min = tag.Min, max = tag.Max;
            float middle = 0.5f * (min.Y + max.Y);
            foreach (var corner in new[] { min, max, new Vector2(min.X, max.Y), new Vector2(max.X, min.Y) })
            {
                Assert.Equal(0, bench.CountNear(fill, corner, 1.5f));
            }
            float band = 0.25f * (max.Y - min.Y); // ImGui trims the rounding by 1 px: a short straight middle
            Assert.True(bench.CountIn(fill, new Vector2(min.X - 0.6f, middle - band), new Vector2(min.X + 0.6f, middle + band)) > 0, "the tag's left end does not reach its middle");
            Assert.True(bench.CountIn(fill, new Vector2(max.X - 0.6f, middle - band), new Vector2(max.X + 0.6f, middle + band)) > 0, "the tag's right end does not reach its middle");
        }
    }

    /// <summary>A tag's text sits in from its top-left corner by the
    /// padding: widened by 5 × 3 px, the text moves 5 × 3 px further from
    /// that corner, link and pin alike.</summary>
    [Fact]
    public void ATagsTextSitsInByThePadding()
    {
        using var bench = new Bench { Capture = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Label = "16", TextColour = TextColour });
        bench.PinLabels[Out(4)] = "3";
        bench.Settle();
        Vector2 linkIn = InkFromCorner(TextColour, bench.TagRect(1));
        Vector2 pinIn = InkFromCorner(PinTextColour, bench.PinTagRect(Out(4)));

        bench.Style.LabelPadding = new Vector2(8f, 4f);
        bench.Settle();
        AssertNear(linkIn + new Vector2(5f, 3f), InkFromCorner(TextColour, bench.TagRect(1)));
        AssertNear(pinIn + new Vector2(5f, 3f), InkFromCorner(PinTextColour, bench.PinTagRect(Out(4))));

        // Where the text's top-left glyph vertex lies from the tag's corner.
        Vector2 InkFromCorner(uint colour, (Vector2 Min, Vector2 Max) tag)
        {
            Vector2 ink = new(float.MaxValue, float.MaxValue);
            foreach (var (pos, col) in bench.Vertices)
            {
                if ((col & 0xFFFFFF) != (colour & 0xFFFFFF) || pos.X < tag.Min.X - 4f || pos.Y < tag.Min.Y - 4f || pos.X > tag.Max.X || pos.Y > tag.Max.Y) continue;
                ink = Vector2.Min(ink, pos);
            }
            Assert.True(ink.X < float.MaxValue, "no text in the tag");
            return ink - tag.Min;
        }
    }

    /// <summary>A label is taken by the next link submitted only: the link
    /// after it has none, null or empty gives none, and a label no link
    /// takes is gone at the next frame.</summary>
    [Fact]
    public void ALabelGoesToTheNextLinkOnlyAndNoFurther()
    {
        using var bench = new Bench();
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Label = "16" });
        bench.Cables.Add(new Cable { Id = 2, Start = Out(1), End = In(3) });
        bench.Cables.Add(new Cable { Id = 3, Start = Out(4), End = In(3), Label = "" });
        bench.Settle();
        Assert.True(bench.HasLabel(1));
        Assert.False(bench.HasLabel(2));
        Assert.False(bench.HasLabel(3));
        Assert.False(bench.HasLabel(99));

        bench.Cables[0].Label = null;
        bench.TrailingLabel = "7"; // set after the last link: no link takes it
        bench.Frame(Rest);
        Assert.False(bench.HasLabel(1));
        bench.TrailingLabel = null;
        bench.Frame(Rest);
        Assert.False(bench.HasLabel(1), "the label left over took the first link of the next frame");
    }

    /// <summary>A link no longer submitted has no label: its slot is free,
    /// whatever it held last frame.</summary>
    [Fact]
    public void ALinkNoLongerSubmittedHasNoLabel()
    {
        using var bench = new Bench { Capture = true };
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Label = "16", TextColour = TextColour });
        bench.Settle();
        Vector2 centre = bench.LabelCentre(1);
        Assert.True(bench.CountNear(TextColour, centre, 6f) > 0);
        bench.Cables.Clear();
        bench.Frame(Rest);
        Assert.Equal(0, bench.CountNear(TextColour, centre, 12f));
        Assert.False(bench.HasLabel(1));
    }

    /// <summary>Labels take no mouse: the link under a link's label is
    /// hovered there, and a pin's label away from its pin leaves the canvas
    /// empty under it.</summary>
    [Fact]
    public void LabelsTakeNoMouse()
    {
        using var bench = new Bench();
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Label = "16" });
        bench.PinLabels[Out(3)] = "12";
        bench.Settle();
        bench.Frame(bench.LabelCentre(1));
        Assert.True(bench.LinkHovered);
        Assert.Equal(1, bench.HoveredLink);

        Assert.True(bench.PinLabelRect(Out(3), out Vector2 min, out Vector2 max));
        Vector2 far = new(max.X - 2f, 0.5f * (min.Y + max.Y));
        Assert.True(Vector2.Distance(far, bench.OutPin(3)) > 12f);
        bench.Frame(far);
        Assert.False(bench.LinkHovered || bench.PinHovered || bench.NodeHovered);
    }

    // ----- a pin's label -----

    /// <summary>A pin's label sits beside its pin, its tag
    /// <see cref="ImPatchStyle.PinLabelOffset"/> from the pin's centre on the
    /// side away from the node (right of an output, left of an input) and
    /// centred on its line; another offset moves it.</summary>
    [Fact]
    public void APinsLabelSitsBesideItsPinAwayFromItsNode()
    {
        using var bench = new Bench();
        bench.PinLabels[Out(1)] = "3";
        bench.PinLabels[In(2)] = "1";
        bench.Settle();
        Assert.True(bench.PinLabelRect(Out(1), out Vector2 min, out Vector2 max));
        Vector2 pin = bench.OutPin(1);
        Assert.InRange(min.X - pin.X, 8f - 1f, 8f);
        Assert.InRange(0.5f * (min.Y + max.Y) - pin.Y, -1f, 1f);
        Assert.True(bench.PinLabelRect(In(2), out min, out max));
        pin = bench.InPin(2);
        Assert.InRange(pin.X - max.X, 8f - 1f, 8f + 1f);
        Assert.InRange(0.5f * (min.Y + max.Y) - pin.Y, -1f, 1f);
        Assert.False(bench.PinLabelRect(Out(2), out _, out _));

        bench.Style.PinLabelOffset = 20f;
        bench.Settle();
        Assert.True(bench.PinLabelRect(Out(1), out min, out _));
        Assert.InRange(min.X - bench.OutPin(1).X, 20f - 1f, 20f);
    }

    /// <summary>A pin's tag is in the pin's colour for its state (hovered
    /// with its pin), with its text in the label colour the pin was begun
    /// with.</summary>
    [Fact]
    public void APinsTagIsInThePinsColourWithItsOwnTextColour()
    {
        using var bench = new Bench { Capture = true };
        bench.PinLabels[Out(1)] = "3";
        bench.PinLabels[Out(4)] = "2";
        bench.PinTextColours[Out(4)] = OtherTextColour;
        bench.Settle();
        Assert.True(bench.InPinTagTop(PinColour, Out(1)) > 0, "no tag in the pin's colour");
        Assert.True(bench.InPinTag(PinTextColour, Out(1)) > 0, "no text in the pin's label colour");
        Assert.True(bench.InPinTag(OtherTextColour, Out(4)) > 0, "the colour pushed as the pin began");
        Assert.Equal(0, bench.InPinTag(PinTextColour, Out(4)));

        bench.Frame(bench.OutPin(1));
        Assert.True(bench.PinHovered);
        Assert.True(bench.InPinTagTop(PinHoveredColour, Out(1)) > 0, "the hovered pin's tag");
        Assert.Equal(0, bench.InPinTagTop(PinColour, Out(1)));
    }

    /// <summary>A pin's tag stands on its outline, in the outline colour the
    /// pin was begun with, <see cref="ImPatchStyle.PinLabelOutlineThickness"/>
    /// each side; at 0 it has none.</summary>
    [Fact]
    public void APinsTagHasAnOutlineOfItsOwn()
    {
        using var bench = new Bench { Capture = true };
        bench.PinLabels[Out(1)] = "3";
        bench.PinLabels[Out(4)] = "2";
        bench.PinOutlineColours[Out(4)] = OtherPinOutline;
        bench.Settle();
        Assert.True(bench.AbovePinTag(PinOutlineColour, Out(1)) > 0, "no outline round the pin's tag");
        Assert.True(bench.AbovePinTag(OtherPinOutline, Out(4)) > 0, "not the outline pushed as the pin began");
        Assert.Equal(0, bench.AbovePinTag(PinOutlineColour, Out(4)));
        Assert.True(bench.InPinTagTop(PinColour, Out(1)) > 0, "the tag's fill is not over its outline");

        bench.Style.PinLabelOutlineThickness = 0f;
        bench.Settle();
        Assert.Equal(0, bench.AbovePinTag(PinOutlineColour, Out(1)));
        Assert.Equal(0, bench.AbovePinTag(OtherPinOutline, Out(4)));
        Assert.Equal(0, bench.CountIn(PinOutlineColour, Vector2.Zero, new Vector2(800, 600)));
    }

    /// <summary>A pin label is taken by the next pin begun only (null or
    /// empty gives none), and left over it is gone at the next
    /// frame.</summary>
    [Fact]
    public void APinLabelGoesToTheNextPinOnly()
    {
        using var bench = new Bench();
        bench.PinLabels[In(1)] = "5";
        bench.PinLabels[In(2)] = "";   // empty gives none
        bench.PinLabels[In(3)] = null; // as null does
        bench.Settle();
        Assert.True(bench.PinLabelRect(In(1), out _, out _));
        Assert.False(bench.PinLabelRect(In(2), out _, out _));
        Assert.False(bench.PinLabelRect(In(3), out _, out _));
        Assert.False(bench.PinLabelRect(Out(1), out _, out _));
        Assert.False(bench.PinLabelRect(999, out _, out _));
        bench.PinLabels.Clear();
        bench.TrailingPinLabel = "6"; // set in node 4 after its last pin
        bench.Frame(Rest);
        bench.TrailingPinLabel = null;
        bench.Frame(Rest);
        Assert.False(bench.PinLabelRect(In(1), out _, out _));
        Assert.False(bench.PinLabelRect(In(2), out _, out _), "the label left over took a pin of the next frame");
    }

    /// <summary>A pin label set in a node after its last pin is gone when
    /// the node ends: the next node's first pin doesn't take it.</summary>
    [Fact]
    public void APinLabelLeftOverInANodeEndsWithIt()
    {
        using var bench = new Bench();
        bench.TrailingPinLabel = "6";
        bench.TrailingPinLabelNode = 1;
        bench.Settle();
        for (int id = 1; id <= 4; id++)
        {
            Assert.False(bench.PinLabelRect(In(id), out _, out _), $"node {id}'s input took the label left over in node 1");
            Assert.False(bench.PinLabelRect(Out(id), out _, out _), $"node {id}'s output took the label left over in node 1");
        }
    }

    // ----- allocation -----

    /// <summary>Warm frames allocate nothing with labels on a plain link, a
    /// bent one, a branch and a loose link, and beside pins, hovered and
    /// selected.</summary>
    [Fact]
    public void WarmFramesAllocateNothing()
    {
        using var bench = new Bench();
        Vector2 dot = Vector2.Lerp(bench.OutPin(1), bench.InPin(3), 0.4f) + new Vector2(0, 40);
        bench.Cables.Add(new Cable { Id = 1, Start = Out(1), End = In(2), Label = "16", TextColour = TextColour });
        bench.Cables.Add(new Cable { Id = 2, Start = Out(1), End = In(3), Label = "8", Points = { bench.ToGrid(dot) } });
        bench.Cables.Add(new Cable { Id = 3, Start = Out(1), End = In(4), Label = "8", Junction = new LinkJunction(2, 0) });
        bench.Cables.Add(new Cable { Id = 4, Start = Out(3), End = -1, LooseEnd = bench.ToGrid(bench.OutPin(3) + new Vector2(80, 60)), Label = "2" });
        bench.PinLabels[Out(1)] = "3";
        bench.PinLabels[In(4)] = "1";
        bench.Settle();
        Vector2 onLink = bench.LabelCentre(1);
        bench.SelectLink(2);

        long warm = 0;
        for (int pass = 0; pass < 5; pass++)
        {
            foreach (Vector2 mouse in new[] { onLink, bench.OutPin(1), Rest, dot })
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                bench.Frame(mouse);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (pass >= 3) warm += bytes;
            }
        }
        Assert.True(bench.HasLabel(3) && bench.Hangs(3));
        Assert.Equal(0, warm);
    }

    /// <summary>A link the bench keeps: grid space; <see cref="End"/> -1 for
    /// a loose one.</summary>
    private sealed class Cable
    {
        public int Id, Start, End = -1;
        public Vector2 LooseEnd;
        public uint Colour = LinkColour;
        public float Outline;
        public string? Label;
        public uint? TextColour;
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

        /// <summary>The links, submitted each frame in order.</summary>
        public readonly List<Cable> Cables = new(16);

        /// <summary>Each pin's label, by attribute (room to spare, so a warm
        /// frame's lookups allocate nothing).</summary>
        public readonly Dictionary<int, string?> PinLabels = new(16);

        /// <summary>A link label set after the last link, and a pin label
        /// set in a node (<see cref="TrailingPinLabelNode"/>) after its last
        /// pin: taken by nothing.</summary>
        public string? TrailingLabel, TrailingPinLabel;

        /// <summary>The node <see cref="TrailingPinLabel"/> is set in: the
        /// last one drawn, 4, by default.</summary>
        public int TrailingPinLabelNode = 4;

        /// <summary>ImGui's font size pushed round the canvas (an app's zoom),
        /// or none.</summary>
        public float? FontSize;

        public bool Capture;

        /// <summary>The style's link label colour is <see cref="StyleTextColour"/>
        /// (the bench's own default otherwise).</summary>
        public bool UseStyleTextColour;

        /// <summary>A label colour pushed for a pin as its attribute
        /// begins, by attribute.</summary>
        public readonly Dictionary<int, uint> PinTextColours = new(16);

        /// <summary>A tag outline colour pushed for a pin as its attribute
        /// begins, by attribute.</summary>
        public readonly Dictionary<int, uint> PinOutlineColours = new(16);

        public readonly List<(Vector2 Pos, uint Col)> Vertices = [];

        public bool LinkHovered, PinHovered, NodeHovered, Destroyed;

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
            style.Colors[(int)ImPatchCol.Link] = LinkColour;
            style.Colors[(int)ImPatchCol.LinkHovered] = HoveredColour;
            style.Colors[(int)ImPatchCol.LinkSelected] = SelectedColour;
            style.Colors[(int)ImPatchCol.LinkOutline] = OutlineColour;
            style.Colors[(int)ImPatchCol.LinkOutlineHovered] = OutlineColour;
            style.Colors[(int)ImPatchCol.LinkOutlineSelected] = OutlineColour;
            style.Colors[(int)ImPatchCol.Pin] = PinColour;
            style.Colors[(int)ImPatchCol.PinHovered] = PinHoveredColour;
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

        public void ClearLabels()
        {
            foreach (Cable c in Cables) c.Label = null;
            PinLabels.Clear();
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

        public bool Hangs(int id) => _editor.Links.Pool[_editor.Links.IdToIndex(id)].TrunkIdx != -1;

        public Vector2 ToScreen(Vector2 grid) => grid + _offset;

        public Vector2 ToGrid(Vector2 screen) => screen - _offset;

        public Vector2 OutPin(int id) => new(_pos[id].X + _size[id].X, (_outMin[id].Y + _outMax[id].Y) * 0.5f);

        public Vector2 InPin(int id) => new(_pos[id].X, (_inMin[id].Y + _inMax[id].Y) * 0.5f);

        public bool HasLabel(int id)
        {
            MakeCurrent();
            return NodeEditor.TryGetLinkLabelRect(id, out _, out _);
        }

        public Vector2 LabelCentre(int id)
        {
            MakeCurrent();
            Assert.True(NodeEditor.TryGetLinkLabelRect(id, out Vector2 min, out Vector2 max), $"link {id} has no label drawn");
            return 0.5f * (min + max);
        }

        public Vector2 LabelSize(int id)
        {
            MakeCurrent();
            Assert.True(NodeEditor.TryGetLinkLabelRect(id, out Vector2 min, out Vector2 max), $"link {id} has no label drawn");
            return max - min;
        }

        public bool PinLabelRect(int attribute, out Vector2 min, out Vector2 max)
        {
            MakeCurrent();
            return NodeEditor.TryGetPinLabelRect(attribute, out min, out max);
        }

        public (Vector2 Min, Vector2 Max) TagRect(int id)
        {
            MakeCurrent();
            Assert.True(NodeEditor.TryGetLinkLabelRect(id, out Vector2 min, out Vector2 max), $"link {id} has no label drawn");
            return (min, max);
        }

        public (Vector2 Min, Vector2 Max) PinTagRect(int attribute)
        {
            Assert.True(PinLabelRect(attribute, out Vector2 min, out Vector2 max), $"pin {attribute} has no label drawn");
            return (min, max);
        }

        /// <summary>Vertices of the colour inside a tag (a pixel's slack).</summary>
        private int Inside(uint colour, (Vector2 Min, Vector2 Max) tag) => CountIn(colour, tag.Min - Vector2.One, tag.Max + Vector2.One);

        /// <summary>Vertices of the colour in a tag's upper band, 4 px or more
        /// above its middle: clear of a level 3 px stroke through it.</summary>
        private int InTopBand(uint colour, (Vector2 Min, Vector2 Max) tag) =>
            CountIn(colour, tag.Min - Vector2.One, new Vector2(tag.Max.X + 1f, 0.5f * (tag.Min.Y + tag.Max.Y) - 4f));

        public int InTag(uint colour, int id) => Inside(colour, TagRect(id));

        public int InTagTop(uint colour, int id) => InTopBand(colour, TagRect(id));

        public int InPinTag(uint colour, int attribute) => Inside(colour, PinTagRect(attribute));

        public int InPinTagTop(uint colour, int attribute) => InTopBand(colour, PinTagRect(attribute));

        /// <summary>Vertices of the colour in the 3 px just above a tag: its
        /// outline, when it has one.</summary>
        public int AboveTag(uint colour, int id) => Above(colour, TagRect(id));

        /// <summary>The same above a pin's tag.</summary>
        public int AbovePinTag(uint colour, int attribute) => Above(colour, PinTagRect(attribute));

        private int Above(uint colour, (Vector2 Min, Vector2 Max) tag) =>
            CountIn(colour, new Vector2(tag.Min.X - 3f, tag.Min.Y - 3.5f), new Vector2(tag.Max.X + 3f, tag.Min.Y - 0.75f));

        public int CountIn(uint colour, Vector2 min, Vector2 max)
        {
            int count = 0;
            foreach (var (pos, col) in Vertices)
            {
                if ((col & 0xFFFFFF) == (colour & 0xFFFFFF) && pos.X >= min.X && pos.Y >= min.Y && pos.X <= max.X && pos.Y <= max.Y) count++;
            }
            return count;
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

        public void Frame(Vector2 mouse, bool left = false, bool ctrl = false)
        {
            MakeCurrent();
            var io = ImGui.GetIO();
            io.AddMousePosEvent(mouse.X, mouse.Y);
            io.AddMouseButtonEvent(0, left);
            io.AddKeyEvent(ImGuiKey.LeftCtrl, ctrl);
            io.AddKeyEvent(ImGuiKey.ModCtrl, ctrl);
            ImGui.NewFrame();
            ImPatchIO nodesIo = NodeEditor.GetIO();
            nodesIo.LooseLinkEnds = true;
            nodesIo.EditableLinkPoints = true;
            NodeEditor.GetStyle().Colors[(int)ImPatchCol.LinkLabelText] = UseStyleTextColour ? StyleTextColour : TextColour;
            NodeEditor.GetStyle().Colors[(int)ImPatchCol.PinLabelText] = PinTextColour;
            NodeEditor.GetStyle().Colors[(int)ImPatchCol.PinLabelOutline] = PinOutlineColour;
            ImGui.SetNextWindowPos(HostPos);
            ImGui.SetNextWindowSize(HostSize);
            ImGui.Begin("host",
                ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings |
                ImGuiWindowFlags.NoBringToFrontOnFocus);
            if (FontSize is float size) ImGui.PushFont(ImGui.GetFont(), size);
            NodeEditor.BeginNodeEditor();
            for (int id = 1; id <= 4; id++) DrawNode(id);
            foreach (Cable cable in Cables)
            {
                Submit(cable);
            }
            if (TrailingLabel is not null) NodeEditor.SetNextLinkLabel(TrailingLabel);
            NodeEditor.EndNodeEditor();
            if (FontSize is not null) ImGui.PopFont();
            LinkHovered = NodeEditor.IsLinkHovered(out HoveredLink);
            PinHovered = NodeEditor.IsPinHovered(out _);
            NodeHovered = NodeEditor.IsNodeHovered(out _);
            Destroyed = NodeEditor.IsLinkDestroyed(out _);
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
            NodeEditor.PushColorStyle(ImPatchCol.Link, cable.Colour);
            NodeEditor.PushStyleVar(ImPatchStyleVar.LinkOutlineThickness, cable.Outline);
            if (cable.TextColour is uint text) NodeEditor.PushColorStyle(ImPatchCol.LinkLabelText, text);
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
            if (cable.TextColour is not null) NodeEditor.PopColorStyle();
            NodeEditor.PopStyleVar();
            NodeEditor.PopColorStyle();
        }

        private void DrawNode(int id)
        {
            NodeEditor.BeginNode(id);
            if (PinLabels.TryGetValue(In(id), out string? inLabel)) NodeEditor.SetNextPinLabel(inLabel);
            bool inColour = PinTextColours.TryGetValue(In(id), out uint inText);
            if (inColour) NodeEditor.PushColorStyle(ImPatchCol.PinLabelText, inText);
            bool inOutline = PinOutlineColours.TryGetValue(In(id), out uint inEdge);
            if (inOutline) NodeEditor.PushColorStyle(ImPatchCol.PinLabelOutline, inEdge);
            NodeEditor.BeginInputAttribute(In(id));
            if (inOutline) NodeEditor.PopColorStyle();
            if (inColour) NodeEditor.PopColorStyle();
            ImGui.TextUnformatted("< in");
            NodeEditor.EndInputAttribute();
            _inMin[id] = ImGui.GetItemRectMin();
            _inMax[id] = ImGui.GetItemRectMax();
            NodeEditor.BeginStaticAttribute(id * 10 + 1);
            ImGui.Button("press");
            ImGui.Dummy(SpacerSize);
            NodeEditor.EndStaticAttribute();
            if (PinLabels.TryGetValue(Out(id), out string? outLabel)) NodeEditor.SetNextPinLabel(outLabel);
            bool outColour = PinTextColours.TryGetValue(Out(id), out uint outText);
            if (outColour) NodeEditor.PushColorStyle(ImPatchCol.PinLabelText, outText);
            bool outOutline = PinOutlineColours.TryGetValue(Out(id), out uint outEdge);
            if (outOutline) NodeEditor.PushColorStyle(ImPatchCol.PinLabelOutline, outEdge);
            NodeEditor.BeginOutputAttribute(Out(id));
            if (outOutline) NodeEditor.PopColorStyle();
            if (outColour) NodeEditor.PopColorStyle();
            ImGui.TextUnformatted("out >");
            NodeEditor.EndOutputAttribute();
            _outMin[id] = ImGui.GetItemRectMin();
            _outMax[id] = ImGui.GetItemRectMax();
            if (id == TrailingPinLabelNode && TrailingPinLabel is not null) NodeEditor.SetNextPinLabel(TrailingPinLabel);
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
