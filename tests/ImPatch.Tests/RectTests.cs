using System.Numerics;
using CSharpSynthRack.Nodes;
using Hexa.NET.ImGui;

namespace CSharpSynthRack.Tests.Nodes;

/// <summary>
/// The node library's <c>Rect</c> against Dear ImGui's own <c>ImRect</c>,
/// called natively through Hexa's <c>ImGuiP</c>: the half-open
/// <c>Contains</c>, the strict <c>Overlaps</c>, <c>Add</c>, <c>Expand</c> and
/// the rest, on inverted rectangles and points on the edges too. imnodes'
/// hit tests rest on these. Also the other ImGui helpers the port carries a
/// copy of: <c>ImLineClosestPoint</c> (link hover), <c>ImFloor</c> and
/// <c>ImLerp</c> (the minimap), compared bit for bit.
/// </summary>
public class RectTests
{
    private static readonly float[] Edges = [-2f, -1f, 0f, 0.5f, 1f, 2f];

    private static IEnumerable<(Rect Ours, ImRect Theirs)> Rects()
    {
        var random = new Random(20261209);
        for (int i = 0; i < 400; i++)
        {
            float F() => i < 200 ? Edges[random.Next(Edges.Length)] : (float)(random.NextDouble() * 20 - 10);
            var min = new Vector2(F(), F());
            var max = new Vector2(F(), F());
            yield return (new Rect(min, max), new ImRect(min, max));
        }
    }

    private static Vector2 Point(Random random) =>
        new(Edges[random.Next(Edges.Length)], Edges[random.Next(Edges.Length)]);

    [Fact]
    public void QueriesMatchImGui()
    {
        var random = new Random(7);
        foreach (var (ours, theirs) in Rects())
        {
            var t = theirs;
            Assert.Equal(ImGuiP.IsInverted(ref t), ours.IsInverted());
            Assert.Equal(ImGuiP.GetCenter(ref t), ours.GetCenter());
            Assert.Equal(ImGuiP.GetSize(ref t), ours.GetSize());
            Assert.Equal(ImGuiP.GetWidth(ref t), ours.GetWidth());
            Assert.Equal(ImGuiP.GetHeight(ref t), ours.GetHeight());
            for (int k = 0; k < 8; k++)
            {
                Vector2 p = Point(random);
                Assert.Equal(ImGuiP.Contains(ref t, p), ours.Contains(p));
            }
        }
    }

    [Fact]
    public void OverlapsMatchesImGui()
    {
        using var others = Rects().Reverse().GetEnumerator();
        foreach (var (ours, theirs) in Rects())
        {
            others.MoveNext();
            var t = theirs;
            Assert.Equal(ImGuiP.Overlaps(ref t, others.Current.Theirs), ours.Overlaps(others.Current.Ours));
        }
    }

    [Fact]
    public void AddAndExpandMatchImGui()
    {
        var random = new Random(11);
        foreach (var (ours, theirs) in Rects())
        {
            Vector2 p = Point(random);
            float amount = Edges[random.Next(Edges.Length)];
            var by = new Vector2(Edges[random.Next(Edges.Length)], Edges[random.Next(Edges.Length)]);

            var t = theirs;
            var o = ours;
            ImGuiP.Add(ref t, p);
            o.Add(p);
            Assert.Equal((t.Min, t.Max), (o.Min, o.Max));

            ImGuiP.Expand(ref t, amount);
            o.Expand(amount);
            Assert.Equal((t.Min, t.Max), (o.Min, o.Max));

            ImGuiP.Expand(ref t, by);
            o.Expand(by);
            Assert.Equal((t.Min, t.Max), (o.Min, o.Max));
        }
    }

    private static string Bits(Vector2 v) =>
        $"{BitConverter.SingleToInt32Bits(v.X):X8} {BitConverter.SingleToInt32Bits(v.Y):X8}";

    /// <summary>Points on a coarse grid (so segments end, start and cross at
    /// the same places) and anywhere in a canvas.</summary>
    private static Vector2 AnyPoint(Random random, int i) => i % 2 == 0
        ? new Vector2(random.Next(-3, 4), random.Next(-3, 4))
        : new Vector2((float)(random.NextDouble() * 1600 - 300), (float)(random.NextDouble() * 1000 - 200));

    [Fact]
    public void LineClosestPointMatchesImGui()
    {
        var random = new Random(13);
        for (int i = 0; i < 4000; i++)
        {
            Vector2 a = AnyPoint(random, i), b = AnyPoint(random, i), p = AnyPoint(random, i);
            if (i % 50 == 0) b = a; // a segment of no length
            Assert.Equal(Bits(ImGuiP.ImLineClosestPoint(a, b, p)), Bits(NodeEditor.LineClosestPoint(a, b, p)));
        }
    }

    [Fact]
    public void FloorAndLerpMatchImGui()
    {
        var random = new Random(17);
        float[] special = [0f, -0f, 0.5f, -0.5f, 1f, -1f, 2.999999f, -2.999999f, 1e7f, -1e7f, 16777215.5f];
        for (int i = 0; i < 4000; i++)
        {
            float f = i < special.Length ? special[i] : (float)(random.NextDouble() * 4000 - 2000);
            Assert.Equal(BitConverter.SingleToInt32Bits(ImGuiP.ImFloor(f)), BitConverter.SingleToInt32Bits(NodeEditor.Floor(f)));
            var v = new Vector2(f, -f * 0.37f);
            Assert.Equal(Bits(ImGuiP.ImFloor(v)), Bits(NodeEditor.Floor(v)));

            Vector2 a = AnyPoint(random, i), b = AnyPoint(random, i);
            var t = new Vector2((float)random.NextDouble(), random.Next(2));
            Assert.Equal(Bits(ImGuiP.ImLerp(a, b, t)), Bits(NodeEditor.Lerp(a, b, t)));
        }
    }
}
