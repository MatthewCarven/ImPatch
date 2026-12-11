// Ported from imnodes (commit b2ec254): the links' curves and the tests
// against them, imnodes.cpp "[SECTION] bezier curve helpers", with Dear
// ImGui's ImLineClosestPoint, ImFloor and ImLerp, which they and the minimap
// use. imnodes is MIT-licensed, Copyright (c) 2019 Johann Muszynski: see
// LICENSE-imnodes.md beside this file. Dear ImGui is MIT-licensed, Copyright
// (c) 2014-2025 Omar Cornut (THIRD-PARTY-NOTICES.md).

using System.Numerics;

namespace CSharpSynthRack.Nodes;

public static partial class NodeEditor
{
    /// <summary>A link's curve: its four control points and how many straight
    /// segments draw and test it; and, not in imnodes, how far it droops
    /// (plan step W8).</summary>
    internal struct CubicBezier
    {
        public Vector2 P0, P1, P2, P3;
        public int NumSegments;

        /// <summary>How far the curve hangs below the cubic at its middle, in
        /// the curve's own pixels (<see cref="Droop"/>): zero, imnodes'
        /// curve.</summary>
        public float Sag;

        /// <summary>While its link swings (plan step W9), its rope's offsets
        /// from the hanging curve, in grid pixels; null while it rests, and
        /// the curve is the cubic and its droop alone.</summary>
        public Vector2[]? Swing;

        /// <summary>Where this piece's points start in <see cref="Swing"/>.</summary>
        public int SwingAt;

        /// <summary>The curve's own pixels per grid pixel: 1 on the canvas,
        /// the minimap's scaling there.</summary>
        public float SwingScale;

        /// <summary>The rope's furthest offset along this piece, in the
        /// curve's own pixels: how far its boxes grow.</summary>
        public float SwingReach;
    }

    /// <summary>Whether a curve is not imnodes' own: it sags (plan step W8)
    /// or swings (W9), so it is drawn through <see cref="EvalCurve"/>'s
    /// points rather than by ImGui's Bézier calls.</summary>
    internal static bool Droops(in CubicBezier cb) => cb.Sag != 0f || cb.Swing is not null;

    /// <summary>
    /// How a sagging piece's droop is shared along it (plan step W8): 16
    /// t²(1 − t)², zero at both ends with no slope there, one at the middle.
    /// So the curve still leaves and reaches every knot on the way it did,
    /// level at a pin and along the bisector at a bend point, and the pieces
    /// still meet smoothly; between, it hangs.
    /// </summary>
    internal static float Droop(float t)
    {
        float u = t * (1f - t);
        return 16f * u * u;
    }

    /// <summary>
    /// The droop at a piece's middle for <paramref name="slack"/> (how much
    /// longer than its straight path the piece hangs, as a fraction; plan
    /// step W8): the piece's horizontal span times √(105 · slack / 256). A
    /// level piece drooping by <see cref="Droop"/> is longer than its chord
    /// by 256/105 · sag² / chord to first order, so the drawn piece is about
    /// <paramref name="slack"/> longer than a straight one. A cable droops
    /// across the way it spans, not along it, so a piece running straight
    /// down droops not at all, and a steep one only a little: drooping by
    /// its whole length, a steep piece dipped below the jack it runs level
    /// into and hooked back up. Zero or less, or not a number, gives no sag.
    /// </summary>
    internal static float SagFor(float span, float slack) =>
        slack > 0f ? span * MathF.Sqrt(SagPerSlack * slack) : 0f;

    /// <summary>105/256: see <see cref="SagFor"/>.</summary>
    private const float SagPerSlack = 105f / 256f;

    /// <summary>A point of the curve: the cubic, its droop when it sags, and
    /// its rope's offset when it swings (plan step W9). With neither it is
    /// <see cref="EvalCubicBezier"/> exactly.</summary>
    internal static Vector2 EvalCurve(in CubicBezier cb, float t)
    {
        Vector2 p = EvalCubicBezier(t, cb.P0, cb.P1, cb.P2, cb.P3);
        if (cb.Sag != 0f)
        {
            p.Y += cb.Sag * Droop(t);
        }
        if (cb.Swing is not null)
        {
            p += SwingOffset(cb, t);
        }
        return p;
    }

    internal static Vector2 EvalCubicBezier(float t, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
    {
        // B(t) = (1-t)**3 p0 + 3(1 - t)**2 t P1 + 3(1-t)t**2 P2 + t**3 P3

        float u = 1.0f - t;
        float b0 = u * u * u;
        float b1 = 3 * u * u * t;
        float b2 = 3 * u * t * t;
        float b3 = t * t * t;
        return new Vector2(
            b0 * p0.X + b1 * p1.X + b2 * p2.X + b3 * p3.X,
            b0 * p0.Y + b1 * p1.Y + b2 * p2.Y + b3 * p3.Y);
    }

    /// <summary>The closest point to <paramref name="p"/> on the curve drawn
    /// as <paramref name="numSegments"/> straight segments.</summary>
    internal static Vector2 GetClosestPointOnCubicBezier(int numSegments, Vector2 p, in CubicBezier cb)
    {
        Check.Assert(numSegments > 0, "a curve needs at least one segment");
        Vector2 pLast = cb.P0;
        Vector2 pClosest = default;
        float pClosestDist = float.MaxValue;
        float tStep = 1.0f / numSegments;
        for (int i = 1; i <= numSegments; ++i)
        {
            Vector2 pCurrent = EvalCurve(cb, tStep * i);
            Vector2 pLine = LineClosestPoint(pLast, pCurrent, p);
            float dist = LengthSqr(p - pLine);
            if (dist < pClosestDist)
            {
                pClosest = pLine;
                pClosestDist = dist;
            }
            pLast = pCurrent;
        }
        return pClosest;
    }

    internal static float GetDistanceToCubicBezier(Vector2 pos, in CubicBezier cubicBezier, int numSegments)
    {
        Vector2 pointOnCurve = GetClosestPointOnCubicBezier(numSegments, pos, cubicBezier);

        Vector2 toCurve = pointOnCurve - pos;
        return MathF.Sqrt(LengthSqr(toCurve));
    }

    /// <summary>A box round the curve's control points, reaching down as far
    /// as it sags (not in imnodes, plan step W8) and out as far as it swings
    /// (W9), grown by the link hover distance.</summary>
    internal static Rect GetContainingRectForCubicBezier(in CubicBezier cb)
    {
        Vector2 min = new(ImMin(cb.P0.X, cb.P3.X), ImMin(cb.P0.Y, cb.P3.Y));
        Vector2 max = new(ImMax(cb.P0.X, cb.P3.X), ImMax(cb.P0.Y, cb.P3.Y));

        float hoverDistance = G.Style.LinkHoverDistance;

        Rect rect = new(min, max);
        rect.Add(cb.P1);
        rect.Add(cb.P2);
        rect.Max.Y += cb.Sag; // the cubic stays inside its control points, and the droop adds at most this
        if (cb.SwingReach > 0f)
        {
            rect.Expand(cb.SwingReach);
        }
        rect.Expand(new Vector2(hoverDistance, hoverDistance));

        return rect;
    }

    /// <summary>The curve from an output to an input: it leaves and arrives
    /// horizontally, a quarter of its straight length out. A link that starts
    /// at an input is turned round first. With its slack above zero it sags
    /// (<see cref="SagFor"/>; plan step W8), and with a rope swinging it
    /// swings (W9); neither is in imnodes.</summary>
    internal static CubicBezier GetCubicBezier(
        Vector2 start, Vector2 end, AttributeType startType, float lineSegmentsPerLength, LinkHang hang = default)
    {
        Check.Assert(startType == AttributeType.Input || startType == AttributeType.Output, "a link starts at an input or an output");
        if (startType == AttributeType.Input)
        {
            (start, end) = (end, start);
        }

        float linkLength = MathF.Sqrt(LengthSqr(end - start));
        Vector2 offset = new(0.25f * linkLength, 0f);
        CubicBezier cubicBezier;
        cubicBezier.P0 = start;
        cubicBezier.P1 = start + offset;
        cubicBezier.P2 = end - offset;
        cubicBezier.P3 = end;
        cubicBezier.NumSegments = Math.Max((int)(linkLength * lineSegmentsPerLength), 1);
        cubicBezier.Sag = SagFor(MathF.Abs(end.X - start.X), hang.Slack);
        cubicBezier.Swing = null;
        cubicBezier.SwingAt = 0;
        cubicBezier.SwingScale = 0f;
        cubicBezier.SwingReach = 0f;
        SetSwing(ref cubicBezier, hang, 0, 1);
        return cubicBezier;
    }

    internal static float EvalImplicitLineEq(Vector2 p1, Vector2 p2, Vector2 p) =>
        (p2.Y - p1.Y) * p.X + (p1.X - p2.X) * p.Y + (p2.X * p1.Y - p1.X * p2.Y);

    internal static int Sign(float val) => (val > 0.0f ? 1 : 0) - (val < 0.0f ? 1 : 0);

    internal static bool RectangleOverlapsLineSegment(Rect rect, Vector2 p1, Vector2 p2)
    {
        // Trivial case: rectangle contains an endpoint
        if (rect.Contains(p1) || rect.Contains(p2))
        {
            return true;
        }

        // Flip rectangle if necessary
        Rect flipRect = rect;

        if (flipRect.Min.X > flipRect.Max.X)
        {
            (flipRect.Min.X, flipRect.Max.X) = (flipRect.Max.X, flipRect.Min.X);
        }

        if (flipRect.Min.Y > flipRect.Max.Y)
        {
            (flipRect.Min.Y, flipRect.Max.Y) = (flipRect.Max.Y, flipRect.Min.Y);
        }

        // Trivial case: line segment lies to one particular side of rectangle
        if ((p1.X < flipRect.Min.X && p2.X < flipRect.Min.X) ||
            (p1.X > flipRect.Max.X && p2.X > flipRect.Max.X) ||
            (p1.Y < flipRect.Min.Y && p2.Y < flipRect.Min.Y) ||
            (p1.Y > flipRect.Max.Y && p2.Y > flipRect.Max.Y))
        {
            return false;
        }

        int c0 = Sign(EvalImplicitLineEq(p1, p2, flipRect.Min));
        int c1 = Sign(EvalImplicitLineEq(p1, p2, new Vector2(flipRect.Max.X, flipRect.Min.Y)));
        int c2 = Sign(EvalImplicitLineEq(p1, p2, new Vector2(flipRect.Min.X, flipRect.Max.Y)));
        int c3 = Sign(EvalImplicitLineEq(p1, p2, flipRect.Max));

        int sum = c0 + c1 + c2 + c3;
        int sumAbs = Math.Abs(c0) + Math.Abs(c1) + Math.Abs(c2) + Math.Abs(c3);

        // At least one corner of rectangle lies on a different side of line segment
        return Math.Abs(sum) != sumAbs;
    }

    internal static bool RectangleOverlapsBezier(Rect rectangle, in CubicBezier cubicBezier)
    {
        Vector2 current = EvalCurve(cubicBezier, 0f);
        float dt = 1.0f / cubicBezier.NumSegments;
        for (int s = 0; s < cubicBezier.NumSegments; ++s)
        {
            Vector2 next = EvalCurve(cubicBezier, (s + 1) * dt);
            if (RectangleOverlapsLineSegment(rectangle, current, next))
            {
                return true;
            }
            current = next;
        }
        return false;
    }

    /// <summary>Whether the box selector touches the link: a quick test of
    /// the box round its ends first (reaching down as far as it sags, plan
    /// step W8, and out as far as it swings, W9), then its segments.</summary>
    internal static bool RectangleOverlapsLink(Rect rectangle, Vector2 start, Vector2 end, AttributeType startType, LinkHang hang = default)
    {
        CubicBezier cubicBezier = GetCubicBezier(start, end, startType, G.Style.LinkLineSegmentsPerLength, hang);

        // First level: simple rejection test via rectangle overlap:

        Rect lrect = new(start, end);
        if (lrect.Min.X > lrect.Max.X)
        {
            (lrect.Min.X, lrect.Max.X) = (lrect.Max.X, lrect.Min.X);
        }

        if (lrect.Min.Y > lrect.Max.Y)
        {
            (lrect.Min.Y, lrect.Max.Y) = (lrect.Max.Y, lrect.Min.Y);
        }
        lrect.Max.Y += cubicBezier.Sag;
        if (cubicBezier.SwingReach > 0f)
        {
            lrect.Expand(cubicBezier.SwingReach);
        }

        if (rectangle.Overlaps(lrect))
        {
            // First, check if either one or both endpoinds are trivially contained
            // in the rectangle

            if (rectangle.Contains(start) || rectangle.Contains(end))
            {
                return true;
            }

            // Second level of refinement: do a more expensive test against the
            // link

            return RectangleOverlapsBezier(rectangle, cubicBezier);
        }

        return false;
    }

    /// <summary>ImGui's <c>ImLineClosestPoint</c>: the point of segment
    /// <paramref name="a"/>–<paramref name="b"/> nearest
    /// <paramref name="p"/>. <c>RectTests</c> checks it against ImGui's
    /// own, called natively.</summary>
    internal static Vector2 LineClosestPoint(Vector2 a, Vector2 b, Vector2 p)
    {
        Vector2 ap = p - a;
        Vector2 abDir = b - a;
        float dot = ap.X * abDir.X + ap.Y * abDir.Y;
        if (dot < 0.0f)
            return a;
        float abLenSqr = abDir.X * abDir.X + abDir.Y * abDir.Y;
        if (dot > abLenSqr)
            return b;
        // ImGui's a + ab_dir * dot / ab_len_sqr, one component at a time.
        return new Vector2(a.X + abDir.X * dot / abLenSqr, a.Y + abDir.Y * dot / abLenSqr);
    }

    /// <summary>ImGui's <c>ImFloor</c> for a float: the floor, through an
    /// integer as ImGui works it out.</summary>
    internal static float Floor(float f)
    {
        int i = (int)f;
        return (f >= 0 || i == f) ? i : i - 1;
    }

    internal static Vector2 Floor(Vector2 v) => new(Floor(v.X), Floor(v.Y));

    /// <summary>ImGui's <c>ImMin</c>, which differs from <see cref="MathF.Min(float, float)"/>
    /// for zeros of either sign and for NaN.</summary>
    internal static float ImMin(float lhs, float rhs) => lhs < rhs ? lhs : rhs;

    /// <summary>ImGui's <c>ImMax</c>.</summary>
    internal static float ImMax(float lhs, float rhs) => lhs >= rhs ? lhs : rhs;

    /// <summary>ImGui's <c>ImLerp</c> for two points and a vector of
    /// weights.</summary>
    internal static Vector2 Lerp(Vector2 a, Vector2 b, Vector2 t) =>
        new(a.X + (b.X - a.X) * t.X, a.Y + (b.Y - a.Y) * t.Y);
}
