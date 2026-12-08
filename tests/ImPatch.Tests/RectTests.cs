using System.Numerics;
using CSharpSynthRack.Nodes;
using Hexa.NET.ImGui;

namespace CSharpSynthRack.Tests.Nodes;

/// <summary>
/// The node library's <c>Rect</c> against Dear ImGui's own <c>ImRect</c>,
/// called natively through Hexa's <c>ImGuiP</c>: the half-open
/// <c>Contains</c>, the strict <c>Overlaps</c>, <c>Add</c>, <c>Expand</c> and
/// the rest, on inverted rectangles and points on the edges too. imnodes'
/// hit tests rest on these.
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
}
