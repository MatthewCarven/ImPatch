// Ported from imnodes (commit b2ec254), which uses Dear ImGui's ImRect.
// imnodes is MIT-licensed, Copyright (c) 2019 Johann Muszynski: see
// LICENSE-imnodes.md beside this file.

using System.Diagnostics;
using System.Numerics;

namespace CSharpSynthRack.Nodes;

/// <summary>
/// A rectangle with the semantics of Dear ImGui's <c>ImRect</c>, which imnodes
/// uses throughout: <see cref="Contains(Vector2)"/> takes the top-left edges
/// and leaves out the bottom-right ones, and <see cref="Overlaps"/> is strict.
/// The tests check each member against ImGui's own (<c>RectTests</c>).
/// </summary>
internal struct Rect
{
    public Vector2 Min;
    public Vector2 Max;

    public Rect(Vector2 min, Vector2 max)
    {
        Min = min;
        Max = max;
    }

    public Rect(float x1, float y1, float x2, float y2)
    {
        Min = new Vector2(x1, y1);
        Max = new Vector2(x2, y2);
    }

    public readonly Vector2 GetCenter() => new((Min.X + Max.X) * 0.5f, (Min.Y + Max.Y) * 0.5f);

    public readonly Vector2 GetSize() => new(Max.X - Min.X, Max.Y - Min.Y);

    public readonly float GetWidth() => Max.X - Min.X;

    public readonly float GetHeight() => Max.Y - Min.Y;

    public readonly bool Contains(Vector2 p) => p.X >= Min.X && p.Y >= Min.Y && p.X < Max.X && p.Y < Max.Y;

    public readonly bool Overlaps(Rect r) => r.Min.Y < Max.Y && r.Max.Y > Min.Y && r.Min.X < Max.X && r.Max.X > Min.X;

    public void Add(Vector2 p)
    {
        if (Min.X > p.X) Min.X = p.X;
        if (Min.Y > p.Y) Min.Y = p.Y;
        if (Max.X < p.X) Max.X = p.X;
        if (Max.Y < p.Y) Max.Y = p.Y;
    }

    public void Expand(float amount)
    {
        Min.X -= amount;
        Min.Y -= amount;
        Max.X += amount;
        Max.Y += amount;
    }

    public void Expand(Vector2 amount)
    {
        Min.X -= amount.X;
        Min.Y -= amount.Y;
        Max.X += amount.X;
        Max.Y += amount.Y;
    }

    public readonly bool IsInverted() => Min.X > Max.X || Min.Y > Max.Y;

    public override readonly string ToString() => $"({Min.X}, {Min.Y})-({Max.X}, {Max.Y})";
}

/// <summary>
/// imnodes' <c>IM_ASSERT</c> checks. In a Debug build a failed check throws,
/// so a test or a hidden run stops at the misuse. In a Release build the
/// checks compile away, as they do in the native imnodes that cimnodes ships.
/// </summary>
internal static class Check
{
    [Conditional("DEBUG")]
    public static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException("Node editor: " + message);
    }
}
