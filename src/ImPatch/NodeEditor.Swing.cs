// Not from imnodes: links that swing as ropes when their knots move
// (docs/cable-features.md#swing). Opt-in (ImPatchIO.SwingingLinks), and only
// for links that hang (ImPatchStyle.LinkSlack above zero): a taut link has
// nothing to swing.
//
// Each piece of a link's curve between two of its knots (its pins or free
// end, its bend points, a branch's dot) is a rope of RopePointsPerPiece
// points, Verlet-integrated: a point's position and its last position, in
// grid space, so a pan never sets a rope swinging. Each point is pulled
// towards its place on the curve the link hangs in at rest (the cubic and
// its droop), kept from its neighbours by its spacing along that curve
// (so a point swung sideways rises, as a chain's link does), and damped. The
// knots never swing: they are where the app and the pins put them. When a
// link's knots move, its rope is left behind and swings; once every point
// is within RestDistance of its place and moving less than that a step,
// the rope rests and the link is drawn and hit-tested exactly as it hangs
// still, by the same calls. A resting rope costs a comparison of its knots
// each frame.
//
// Two kinds of rope would never get there by themselves. Where a link doubles
// back, its spacing can hold a small fold beside the curve against the
// spring. And where a rope is slow, or far from the grid's origin, a step's
// damping is less than a float can hold there, so it sways for good. So a
// rope still off its curve once any free swing would have died down
// (SwingTime) is eased home, its spacing let go. Every rope comes to rest,
// and an app that draws only while something moves can stop.
//
// The ropes step once per EndNodeEditor, by ImPatchIO.LinkSwingStep (1/60 s by
// default), never by ImGui's measured frame time, so the same frames give
// the same picture every time. Their buffers belong to each link's slot and
// keep their size, so a warm frame allocates nothing.
//
// A frame ImGui skips (the canvas laid nothing out: its window minimised to
// nothing, collapsed or clipped away) is no move. Every node and pin then
// measures as an empty box at its node's corner, so stepping would yank
// every rope towards those corners and set it flailing when the frames came
// back. The ropes don't step, and a carry, settle or shake asked for in that
// frame waits for the next one laid out. The flail itself is kept, on
// purpose: ShakeLinks gives every rope that same yank and lets it swing back.

using System.Numerics;

namespace ImPatch;

public static partial class NodeEditor
{
    /// <summary>How many points each piece's rope has between its two knots
    /// (the knots themselves are fixed).</summary>
    internal const int RopePointsPerPiece = 16;

    /// <summary>A rope rests once every point is this near its place on the
    /// curve and moved less than this in the last step (grid pixels).</summary>
    internal const float RestDistance = 0.05f;

    /// <summary>A knot that moves less than this (grid pixels) has not moved:
    /// screen positions taken back to grid space can differ by rounding.</summary>
    private const float KnotStill = 1e-3f;

    /// <summary>How many times over a swing falls to about a third (1/e)
    /// before its rope is eased home whatever it still does
    /// (<see cref="SwingTime"/>): what is left of a free swing is then a
    /// twenty-thousandth of it, too small to see.</summary>
    private const float SwingFades = 10f;

    /// <summary>How fast a rope is eased home, in seconds: the time for its
    /// distance to fall to about a third (1/e).</summary>
    private const float EaseTime = 0.07f;

    /// <summary>How many times a step pulls each pair of neighbouring points
    /// back towards their spacing along the curve.</summary>
    private const int RopePasses = 4;

    /// <summary>The longest step the ropes take, in seconds: a longer frame
    /// (a hitch, a window dragged) is taken as this, so a rope never
    /// overshoots wildly.</summary>
    private const float LongestSwingStep = 1f / 20f;

    // ----- the public side

    /// <summary>
    /// The links' moves this frame are the view's, not the links' own: an
    /// app that zooms by moving its nodes (positions scaled about an origin)
    /// calls this in the frame it rescales, between
    /// <see cref="BeginNodeEditor"/> and <see cref="EndNodeEditor"/>. A link
    /// swinging keeps its swing, carried along with its curve and scaled
    /// with each piece; a link at rest stays at rest. A pan needs no call:
    /// ropes swing in grid space, which a pan doesn't move. Asked for on a
    /// frame ImGui skips, it holds for the next frame laid out.
    /// (<see cref="ImPatchIO.SwingingLinks"/>; not in imnodes.)
    /// </summary>
    public static void CarryLinkSwing()
    {
        Check.Assert(G.CurrentScope != Scope.None, "call between BeginNodeEditor and EndNodeEditor");
        Editor.SwingCarried = true;
    }

    /// <summary>
    /// Every link stops swinging and rests on its curve this frame, the link
    /// being made too: for an app that puts a different graph in the same
    /// editor context (a fresh context starts at rest anyway). Call between
    /// <see cref="BeginNodeEditor"/> and <see cref="EndNodeEditor"/>; asked
    /// for on a frame ImGui skips, it holds for the next frame laid out. Not
    /// in imnodes.
    /// </summary>
    public static void SettleLinks()
    {
        Check.Assert(G.CurrentScope != Scope.None, "call between BeginNodeEditor and EndNodeEditor");
        Editor.SwingSettled = true;
    }

    /// <summary>
    /// Shakes every link that swings: this frame each one swings as though
    /// its nodes had a moment ago shrunk to empty boxes at their corners,
    /// pulling its pins in with them, then falls back to its curve and
    /// settles, as a link does that its knots moved. An app can call it when
    /// its window comes back from being minimised, say, to have the links
    /// drop back into place. Links that don't swing
    /// (<see cref="ImPatchIO.SwingingLinks"/> off, or no slack) and links new
    /// this frame are left alone, as is the link being made, and a frame that
    /// settles the links or carries them (<see cref="SettleLinks"/>,
    /// <see cref="CarryLinkSwing"/>) doesn't shake them. Call between
    /// <see cref="BeginNodeEditor"/> and <see cref="EndNodeEditor"/>; asked
    /// for on a frame ImGui skips (the canvas laid nothing out), the shake
    /// waits for the next frame. Not in imnodes.
    /// </summary>
    public static void ShakeLinks()
    {
        Check.Assert(G.CurrentScope != Scope.None, "call between BeginNodeEditor and EndNodeEditor");
        Editor.SwingShaken = true;
    }

    /// <summary>
    /// How far a link swings from its curve this frame, at its furthest, in
    /// screen pixels: 0 while it rests, or doesn't swing
    /// (<see cref="ImPatchIO.SwingingLinks"/> off, or no slack), or isn't
    /// there. Every link comes to rest in the end. An app that redraws only
    /// when something changes can redraw while any link swings (and see
    /// <see cref="FrameGuard"/>). Call after <see cref="EndNodeEditor"/>. Not in
    /// imnodes.
    /// </summary>
    public static float GetLinkSwing(int linkId)
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.None, "call after EndNodeEditor");
        EditorContext editor = Editor;
        int idx = editor.Links.IdToIndex(linkId);
        if (idx == -1 || !editor.Links.InUse[idx])
        {
            return 0f;
        }
        LinkRope rope = editor.Links.Pool[idx].Rope;
        return rope.Swinging ? rope.Furthest : 0f;
    }

    /// <summary>As <see cref="GetLinkSwing"/>, for the link being made
    /// (dragged or held) as last drawn: 0 when there is none.</summary>
    public static float GetSwingOfLinkBeingMade()
    {
        ImPatchContext g = G;
        Check.Assert(g.CurrentScope == Scope.None, "call after EndNodeEditor");
        EditorContext editor = Editor;
        LinkRope rope = editor.RopeBeingMade;
        bool drawn = editor.ClickInteraction.Type == ClickInteractionType.LinkCreation && rope.SteppedOn == editor.SwingFrame;
        return drawn && rope.Swinging ? rope.Furthest : 0f;
    }

    // ----- what the curves read

    /// <summary>A link's hang as its curve is built: its slack, and its rope
    /// while it swings, with the pixels of the space the curve is built in per
    /// grid pixel (1 on the canvas, the minimap's scaling there).</summary>
    internal static LinkHang HangOf(LinkData link, float scale = 1f) =>
        new(link.LayoutStyle.Slack, link.Rope.Swinging ? link.Rope : null, scale);

    /// <summary>The link being made's hang: the style's slack, and its rope
    /// while it swings.</summary>
    private static LinkHang HangOfLinkBeingMade(EditorContext editor) =>
        new(G.Style.LinkSlack, editor.RopeBeingMade.Swinging ? editor.RopeBeingMade : null);

    /// <summary>Sets a piece's swing from its link's rope: the rope's offsets
    /// for that piece while it swings with as many pieces as the curve has,
    /// else none.</summary>
    private static void SetSwing(ref CubicBezier cubicBezier, in LinkHang hang, int piece, int pieces)
    {
        if (hang.Rope is { Swinging: true } rope && rope.Pieces == pieces && piece < pieces)
        {
            cubicBezier.Swing = rope.Offsets;
            cubicBezier.SwingAt = piece * RopePointsPerPiece;
            cubicBezier.SwingScale = hang.Scale;
            cubicBezier.SwingReach = rope.Reach[piece] * hang.Scale;
            return;
        }
        cubicBezier.Swing = null;
        cubicBezier.SwingAt = 0;
        cubicBezier.SwingScale = 0f;
        cubicBezier.SwingReach = 0f;
    }

    /// <summary>A swinging piece's offset at <paramref name="t"/>, in the
    /// curve's own pixels: zero at both knots, the rope's offsets at its
    /// points, straight between.</summary>
    private static Vector2 SwingOffset(in CubicBezier cb, float t)
    {
        Vector2[] offsets = cb.Swing!;
        float s = t * (RopePointsPerPiece + 1);
        int j = (int)s;
        if (j < 0)
        {
            j = 0;
        }
        else if (j > RopePointsPerPiece)
        {
            j = RopePointsPerPiece;
        }
        float f = s - j;
        Vector2 a = j == 0 ? Vector2.Zero : offsets[cb.SwingAt + j - 1];
        Vector2 b = j == RopePointsPerPiece ? Vector2.Zero : offsets[cb.SwingAt + j];
        return (a + (b - a) * f) * cb.SwingScale;
    }

    // ----- stepping

    /// <summary>
    /// Steps every link's rope once, after the nodes are drawn (so the pins
    /// stand where they are drawn this frame) and before the links are: the
    /// links, their labels, the minimap and this frame's box selector then
    /// see this step, and the next frame's hover, which runs before the
    /// nodes, sees the picture last drawn.
    /// </summary>
    internal static void StepLinkSwing(EditorContext editor)
    {
        ImPatchContext g = G;
        editor.SwingFrame++;
        bool on = g.Io.SwingingLinks;
        float step = SwingStep();
        bool shake = editor.SwingShaken && on && step > 0f && !editor.SwingCarried && !editor.SwingSettled;
        Vector2 toGrid = g.CanvasOriginScreenSpace + editor.Panning;
        ObjectPool<LinkData> links = editor.Links;
        for (int idx = 0; idx < links.Pool.Count; ++idx)
        {
            if (!links.InUse[idx])
            {
                continue;
            }
            LinkData link = links.Pool[idx];
            Span<Vector2> knots = KnotsOf(editor, link, out Vector2 way);
            int trunkPoint = link.TrunkIdx != -1 ? link.Junction.PointIndex : -1;
            LinkRope rope = link.Rope;
            if (!rope.IsFor(link.StartPinIdx, link.EndPinIdx, link.TrunkIdx, trunkPoint, knots.Length - 1))
            {
                rope = TakeHandOver(editor, link, knots.Length - 1);
                rope.Name(link.StartPinIdx, link.EndPinIdx, link.TrunkIdx, trunkPoint);
            }
            if (shake && rope.Known)
            {
                // A step with its pins in at their nodes' corners, then this
                // frame's own: the yank, and the swing back from it.
                StepRope(rope, ShakenKnots(editor, link, knots), way, link.LayoutStyle.Slack, toGrid, on, step, false, false);
                knots = KnotsOf(editor, link, out way);
            }
            StepRope(rope, knots, way, link.LayoutStyle.Slack, toGrid, on, step, editor.SwingCarried, editor.SwingSettled);
        }
        editor.SwingHandOver = false;
    }

    /// <summary>
    /// A link's knots (<paramref name="knots"/>, from its output end) with
    /// each of its pins where it stands when its node shrinks to an empty
    /// box at its corner, as on a frame ImGui skips; its bend points, a
    /// branch's dot and a loose link's free end stay put. The span is the
    /// context's shake scratch, good until the next call.
    /// </summary>
    private static Span<Vector2> ShakenKnots(EditorContext editor, LinkData link, ReadOnlySpan<Vector2> knots)
    {
        ImPatchContext g = G;
        if (g.ShakeScratch.Length < knots.Length)
        {
            Array.Resize(ref g.ShakeScratch, Math.Max(knots.Length, 2 * g.ShakeScratch.Length));
        }
        Span<Vector2> shaken = g.ShakeScratch.AsSpan(0, knots.Length);
        knots.CopyTo(shaken);
        PinData startPin = editor.Pins.Pool[link.StartPinIdx];
        // Knots run from the output end: a link begun at an input is turned
        // round (LinkKnots), and a branch's first knot is its dot.
        bool turned = startPin.Type == AttributeType.Input;
        int startAt = turned ? knots.Length - 1 : 0;
        if (startAt != 0 || link.TrunkIdx == -1)
        {
            shaken[startAt] = ShrunkPin(editor, startPin);
        }
        if (link.EndPinIdx != -1)
        {
            int endAt = turned ? 0 : knots.Length - 1;
            if (endAt != 0 || link.TrunkIdx == -1)
            {
                shaken[endAt] = ShrunkPin(editor, editor.Pins.Pool[link.EndPinIdx]);
            }
        }
        return shaken;
    }

    /// <summary>Where a pin stands, in screen space, when its node holds
    /// nothing but its padding: the node an empty box at its origin, the
    /// pin's attribute a point at the box's inner corner.</summary>
    private static Vector2 ShrunkPin(EditorContext editor, PinData pin)
    {
        NodeData node = editor.Nodes.Pool[pin.ParentNodeIdx];
        Vector2 origin = GridSpaceToScreenSpace(editor, node.Origin);
        Vector2 padding = node.LayoutStyle.Padding;
        Vector2 inside = origin + padding;
        return GetScreenSpacePinCoordinates(new Rect(origin, origin + 2f * padding), new Rect(inside, inside), pin.Type);
    }

    /// <summary>The time each frame's step takes: the IO's, kept between 0 and
    /// <see cref="LongestSwingStep"/> (not a number: 0).</summary>
    private static float SwingStep()
    {
        float step = G.Io.LinkSwingStep;
        return step > 0f ? MathF.Min(step, LongestSwingStep) : 0f;
    }

    /// <summary>
    /// The rope for a link that is new, or whose ends or junction changed:
    /// the link being made's, if that was made into this link (or left loose
    /// as it) last frame and is still swinging, taken over so the swing goes
    /// on; otherwise the link's own, starting again at rest.
    /// </summary>
    private static LinkRope TakeHandOver(EditorContext editor, LinkData link, int pieces)
    {
        LinkRope made = editor.RopeBeingMade;
        bool handed = editor.SwingHandOver && made.Swinging && made.Pieces == pieces &&
            ((link.StartPinIdx == editor.SwingHandOverStart && link.EndPinIdx == editor.SwingHandOverEnd) ||
             (link.StartPinIdx == editor.SwingHandOverEnd && link.EndPinIdx == editor.SwingHandOverStart));
        if (!handed)
        {
            link.Rope.Forget();
            return link.Rope;
        }
        editor.RopeBeingMade = link.Rope;
        editor.RopeBeingMade.Forget();
        link.Rope = made;
        editor.SwingHandOver = false;
        return made;
    }

    /// <summary>
    /// The link being made has been made, or left loose (with its end pin
    /// -1): its swing goes on in the link the app submits for it next frame.
    /// </summary>
    private static void HandOverLinkBeingMade(EditorContext editor, int startPinIdx, int endPinIdx)
    {
        editor.SwingHandOver = true;
        editor.SwingHandOverStart = startPinIdx;
        editor.SwingHandOverEnd = endPinIdx;
    }

    /// <summary>
    /// A link pulled off a pin, or a loose link picked up: the link being
    /// made takes its rope, so its swing goes on as it is dragged. Its rope
    /// was stepped this frame as the link's, and isn't stepped again.
    /// </summary>
    private static void TakeRopeIntoLinkBeingMade(EditorContext editor, LinkData link)
    {
        LinkRope old = editor.RopeBeingMade;
        editor.RopeBeingMade = link.Rope;
        link.Rope = old;
        old.Forget();
        editor.RopeBeingMade.SteppedOn = editor.SwingFrame;
    }

    /// <summary>
    /// Steps the link being made's rope, before it is drawn: through
    /// <paramref name="knots"/> (screen space) from its pin, or its dot, to
    /// the mouse or the pin it snaps to. A link being made that wasn't drawn
    /// last frame is a new one, and starts at rest. Once a frame, and not on
    /// a frame ImGui skips.
    /// </summary>
    private static void StepLinkBeingMade(EditorContext editor, ReadOnlySpan<Vector2> knots, Vector2 way)
    {
        ImPatchContext g = G;
        LinkRope rope = editor.RopeBeingMade;
        if (g.CanvasSkipped || rope.SteppedOn == editor.SwingFrame)
        {
            return;
        }
        if (rope.SteppedOn != editor.SwingFrame - 1 || rope.Pieces != knots.Length - 1)
        {
            rope.Forget();
        }
        rope.SteppedOn = editor.SwingFrame;
        StepRope(
            rope, knots, way, g.Style.LinkSlack, g.CanvasOriginScreenSpace + editor.Panning, g.Io.SwingingLinks, SwingStep(),
            editor.SwingCarried, editor.SwingSettled);
    }

    /// <summary>
    /// One step of one rope through <paramref name="screenKnots"/>. Off, or
    /// with no slack: the rope rests and forgets its knots, so it starts at
    /// rest when it swings again. Knots new to it (or <paramref name="settle"/>):
    /// it rests on them. Knots unmoved and at rest: nothing. Moved: a rope at
    /// rest starts swinging from where it rested (or, carried, rests on the
    /// new curve), a swinging one (carried, its offsets scaled with each
    /// piece) takes a step towards the new curve.
    /// </summary>
    private static void StepRope(
        LinkRope rope, ReadOnlySpan<Vector2> screenKnots, Vector2 way, float slack, Vector2 toGrid, bool on, float step,
        bool carry, bool settle)
    {
        int pieces = screenKnots.Length - 1;
        if (!on || !(slack > 0f) || pieces < 1)
        {
            rope.Forget();
            return;
        }

        rope.Hold(pieces);
        Span<Vector2> knots = rope.KnotScratch.AsSpan(0, pieces + 1);
        for (int i = 0; i <= pieces; ++i)
        {
            knots[i] = screenKnots[i] - toGrid;
        }

        if (!rope.Known || rope.Pieces != pieces || settle)
        {
            rope.RestOn(knots, way, slack);
            return;
        }

        bool moved = rope.Way != way || rope.Slack != slack;
        for (int i = 0; !moved && i <= pieces; ++i)
        {
            moved = LengthSqr(knots[i] - rope.Knots[i]) > KnotStill * KnotStill;
        }

        if (!rope.Swinging)
        {
            if (!moved)
            {
                return;
            }
            if (carry || step == 0f)
            {
                rope.RestOn(knots, way, slack);
                return;
            }
            // From where it rested: its last curve, still.
            SampleRestCurve(rope.Knots.AsSpan(0, pieces + 1), rope.Way, rope.Slack, rope.Positions);
            Array.Copy(rope.Positions, rope.Previous, pieces * RopePointsPerPiece);
            Array.Copy(rope.Positions, rope.Rest, pieces * RopePointsPerPiece);
            rope.Swinging = true;
            rope.LastStep = step;
        }
        if (moved)
        {
            rope.SwingAfresh();
        }

        int count = pieces * RopePointsPerPiece;
        Span<Vector2> next = rope.RestScratch.AsSpan(0, count);
        SampleRestCurve(knots, way, slack, next);
        if (carry && moved)
        {
            CarryRope(rope, knots, next);
        }
        next.CopyTo(rope.Rest);
        rope.Keep(knots, way, slack);

        if (step > 0f)
        {
            if (rope.Homing)
            {
                EaseHome(rope, count, step);
            }
            else
            {
                Integrate(rope, count, step);
                KeepSpacing(rope, knots);
            }
            rope.LastStep = step;
        }
        Measure(rope, pieces, step);
    }

    /// <summary>A rope carried with its curve (<see cref="CarryLinkSwing"/>):
    /// each point keeps its offset and its velocity from its place, scaled by
    /// how far its piece's chord grew, so the swing looks the same in the new
    /// view.</summary>
    private static void CarryRope(LinkRope rope, ReadOnlySpan<Vector2> knots, ReadOnlySpan<Vector2> next)
    {
        for (int i = 0; i < rope.Pieces; ++i)
        {
            float before = MathF.Sqrt(LengthSqr(rope.Knots[i + 1] - rope.Knots[i]));
            float after = MathF.Sqrt(LengthSqr(knots[i + 1] - knots[i]));
            float scale = before > KnotStill ? after / before : 1f;
            for (int j = 0; j < RopePointsPerPiece; ++j)
            {
                int k = i * RopePointsPerPiece + j;
                rope.Positions[k] = next[k] + (rope.Positions[k] - rope.Rest[k]) * scale;
                rope.Previous[k] = next[k] + (rope.Previous[k] - rope.Rest[k]) * scale;
            }
        }
    }

    /// <summary>The points of the curve the link hangs in at rest, at the
    /// rope's places along each piece (t = j / (points + 1)).</summary>
    private static void SampleRestCurve(ReadOnlySpan<Vector2> knots, Vector2 way, float slack, Span<Vector2> into)
    {
        for (int i = 0; i + 1 < knots.Length; ++i)
        {
            CubicBezier piece = GetLinkPiece(knots, i, 1f, way, slack);
            for (int j = 0; j < RopePointsPerPiece; ++j)
            {
                into[i * RopePointsPerPiece + j] = EvalCurve(piece, (j + 1) / (float)(RopePointsPerPiece + 1));
            }
        }
    }

    /// <summary>Verlet: each point carries on as it moved last step, damped,
    /// pulled towards its place on the curve (a spring that swings in
    /// <see cref="ImPatchStyle.LinkSwingPeriod"/>).</summary>
    private static void Integrate(LinkRope rope, int count, float step)
    {
        ImPatchStyle style = G.Style;
        float period = SwingPeriod(style);
        float omega = 2f * MathF.PI / period;
        float pull = omega * omega * step * step;
        float fade = style.LinkSwingFade > 0f ? MathF.Exp(-step / style.LinkSwingFade) : 0f;
        float carryOn = fade * (step / rope.LastStep);
        Vector2[] p = rope.Positions, previous = rope.Previous, rest = rope.Rest;
        for (int k = 0; k < count; ++k)
        {
            Vector2 now = p[k];
            p[k] = now + (now - previous[k]) * carryOn + (rest[k] - now) * pull;
            previous[k] = now;
        }
    }

    /// <summary>
    /// How long a rope swings after its knots last moved, in seconds, at the
    /// most: <see cref="SwingFades"/> times what a free swing takes to fall
    /// to about a third. Damped lightly, that is twice the fade; damped so
    /// heavily that it only creeps back, the square of the period over the
    /// fade (over the step, at a fade of 0). Their sum is never less than
    /// either. 6.5 s with the style's defaults.
    /// </summary>
    private static float SwingTime(ImPatchStyle style, float step)
    {
        float fade = MathF.Max(style.LinkSwingFade, step);
        float radian = SwingPeriod(style) / (2f * MathF.PI);
        return SwingFades * (2f * fade + radian * radian / fade);
    }

    /// <summary>The style's swing period, at least 0.05 s.</summary>
    private static float SwingPeriod(ImPatchStyle style) =>
        style.LinkSwingPeriod > 0.05f ? style.LinkSwingPeriod : 0.05f;

    /// <summary>The step of a rope being eased home: each point goes part of
    /// the way straight to its place on the curve, its spacing let go, so it
    /// closes smoothly, with no jump as the rope comes to rest.</summary>
    private static void EaseHome(LinkRope rope, int count, float step)
    {
        float keep = MathF.Exp(-step / EaseTime);
        Vector2[] p = rope.Positions, previous = rope.Previous, rest = rope.Rest;
        for (int k = 0; k < count; ++k)
        {
            previous[k] = p[k];
            p[k] = rest[k] + (p[k] - rest[k]) * keep;
        }
    }

    /// <summary>Pulls each pair of neighbouring points (a knot at each end of
    /// a piece, which never moves) half way back towards their spacing on the
    /// curve, <see cref="RopePasses"/> times.</summary>
    private static void KeepSpacing(LinkRope rope, ReadOnlySpan<Vector2> knots)
    {
        const int Gaps = RopePointsPerPiece + 1;
        Vector2[] rest = rope.Rest;
        float[] spacings = rope.Spacing;
        for (int i = 0; i < rope.Pieces; ++i)
        {
            ReadOnlySpan<Vector2> at = rest.AsSpan(i * RopePointsPerPiece, RopePointsPerPiece);
            Span<float> gaps = spacings.AsSpan(i * Gaps, Gaps);
            gaps[0] = MathF.Sqrt(LengthSqr(at[0] - knots[i]));
            for (int s = 1; s < RopePointsPerPiece; ++s)
            {
                gaps[s] = MathF.Sqrt(LengthSqr(at[s] - at[s - 1]));
            }
            gaps[RopePointsPerPiece] = MathF.Sqrt(LengthSqr(knots[i + 1] - at[RopePointsPerPiece - 1]));
        }
        for (int pass = 0; pass < RopePasses; ++pass)
        {
            for (int i = 0; i < rope.Pieces; ++i)
            {
                Span<Vector2> q = rope.Positions.AsSpan(i * RopePointsPerPiece, RopePointsPerPiece);
                ReadOnlySpan<float> gaps = spacings.AsSpan(i * Gaps, Gaps);
                // From the knot, which stays put: the point takes the whole pull.
                q[0] -= Pull(knots[i], q[0], gaps[0]);
                for (int s = 1; s < RopePointsPerPiece; ++s)
                {
                    Vector2 half = 0.5f * Pull(q[s - 1], q[s], gaps[s]);
                    q[s - 1] += half;
                    q[s] -= half;
                }
                // And to the knot.
                q[RopePointsPerPiece - 1] += Pull(q[RopePointsPerPiece - 1], knots[i + 1], gaps[RopePointsPerPiece]);
            }
        }
    }

    /// <summary>Half of how far <paramref name="b"/> stands too far from
    /// <paramref name="a"/> (or too near: negative), along the line from
    /// <paramref name="a"/>; nothing where they meet.</summary>
    private static Vector2 Pull(Vector2 a, Vector2 b, float spacing)
    {
        Vector2 d = b - a;
        float length = MathF.Sqrt(LengthSqr(d));
        return length < 1e-6f ? Vector2.Zero : d * (0.5f * (length - spacing) / length);
    }

    /// <summary>The rope's offsets from its curve, the furthest per piece and
    /// overall; whether it rests now; and, while it doesn't, whether it is to
    /// be eased home, having swung for too long (a step of 0 moves nothing,
    /// and tells nothing).</summary>
    private static void Measure(LinkRope rope, int pieces, float step)
    {
        Vector2[] p = rope.Positions, previous = rope.Previous, rest = rope.Rest, offsets = rope.Offsets;
        float furthestSqr = 0f, fastestSqr = 0f;
        for (int i = 0; i < pieces; ++i)
        {
            float reachSqr = 0f;
            for (int j = 0; j < RopePointsPerPiece; ++j)
            {
                int k = i * RopePointsPerPiece + j;
                Vector2 offset = p[k] - rest[k];
                offsets[k] = offset;
                reachSqr = MathF.Max(reachSqr, LengthSqr(offset));
                fastestSqr = MathF.Max(fastestSqr, LengthSqr(p[k] - previous[k]));
            }
            rope.Reach[i] = MathF.Sqrt(reachSqr);
            furthestSqr = MathF.Max(furthestSqr, reachSqr);
        }
        rope.Furthest = MathF.Sqrt(furthestSqr);
        // Eased home, a rope rests at the latest once easing moves it no more:
        // very far out, a float's next step from home is over RestDistance.
        if ((furthestSqr < RestDistance * RestDistance && fastestSqr < RestDistance * RestDistance) ||
            (rope.Homing && step > 0f && fastestSqr == 0f))
        {
            rope.Swinging = false;
            rope.Furthest = 0f;
            rope.SwingAfresh();
        }
        else if (step > 0f && !rope.Homing)
        {
            rope.SwungFor += step;
            rope.Homing = rope.SwungFor >= SwingTime(G.Style, step);
        }
    }
}

/// <summary>
/// How a link's curve hangs as it is built: its slack, and its rope while
/// that swings, with the pixels of the space the curve is built in per grid
/// pixel. A bare slack converts to one with no rope.
/// </summary>
internal readonly struct LinkHang(float slack, LinkRope? rope = null, float scale = 1f)
{
    public readonly float Slack = slack;
    public readonly LinkRope? Rope = rope;
    public readonly float Scale = scale;

    public static implicit operator LinkHang(float slack) => new(slack);
}

/// <summary>
/// A link's rope: for each piece of its curve,
/// <see cref="NodeEditor.RopePointsPerPiece"/> points' positions, last
/// positions, places on the curve at rest and offsets from them, in grid
/// space, and the gaps between those places; the knots, start way and slack it last stepped through; and which
/// link it belongs to. Its buffers hold four pieces from the start and only
/// ever grow, so stepping allocates nothing after a link's first frames with
/// that many pieces.
/// </summary>
internal sealed class LinkRope
{
    private const int StartPieces = 4;

    public Vector2[] Positions = new Vector2[StartPieces * NodeEditor.RopePointsPerPiece];
    public Vector2[] Previous = new Vector2[StartPieces * NodeEditor.RopePointsPerPiece];
    public Vector2[] Rest = new Vector2[StartPieces * NodeEditor.RopePointsPerPiece];
    public Vector2[] Offsets = new Vector2[StartPieces * NodeEditor.RopePointsPerPiece];
    public Vector2[] RestScratch = new Vector2[StartPieces * NodeEditor.RopePointsPerPiece];
    public float[] Reach = new float[StartPieces];
    public float[] Spacing = new float[StartPieces * (NodeEditor.RopePointsPerPiece + 1)];
    public Vector2[] Knots = new Vector2[StartPieces + 1];
    public Vector2[] KnotScratch = new Vector2[StartPieces + 1];

    /// <summary>How many pieces it last stepped through.</summary>
    public int Pieces;
    public Vector2 Way;
    public float Slack;

    /// <summary>It has knots to compare with: false until its first step,
    /// and after <see cref="Forget"/>.</summary>
    public bool Known;
    public bool Swinging;

    /// <summary>The length of its last step, in seconds.</summary>
    public float LastStep = 1f / 60f;

    /// <summary>Its furthest offset this frame, in grid pixels (0 at rest).</summary>
    public float Furthest;

    /// <summary>How long it has swung since its knots last moved, in
    /// seconds, and whether that is so long that it won't come to rest by
    /// itself: it is then eased home.</summary>
    public float SwungFor;
    public bool Homing;

    /// <summary>The editor's swing frame it was last stepped in (the link
    /// being made's rope).</summary>
    public int SteppedOn = int.MinValue;

    // Which link it belongs to: its pins (end -1 for a loose link), and the
    // trunk and point it hangs from (-1: none).
    private int _startPin = -1, _endPin = -1, _trunk = -1, _trunkPoint = -1;

    public bool IsFor(int startPin, int endPin, int trunk, int trunkPoint, int pieces) =>
        Known && startPin == _startPin && endPin == _endPin && trunk == _trunk && trunkPoint == _trunkPoint && pieces == Pieces;

    public void Name(int startPin, int endPin, int trunk, int trunkPoint)
    {
        _startPin = startPin;
        _endPin = endPin;
        _trunk = trunk;
        _trunkPoint = trunkPoint;
    }

    /// <summary>Its knots moved, or it rests: any swing starts its time
    /// again.</summary>
    public void SwingAfresh()
    {
        SwungFor = 0f;
        Homing = false;
    }

    /// <summary>Rests, with no knots: the next step starts it at rest
    /// wherever its link is.</summary>
    public void Forget()
    {
        Known = false;
        Swinging = false;
        Furthest = 0f;
        Pieces = 0;
        SwingAfresh();
    }

    /// <summary>Rests on these knots.</summary>
    public void RestOn(ReadOnlySpan<Vector2> knots, Vector2 way, float slack)
    {
        Swinging = false;
        Furthest = 0f;
        SwingAfresh();
        Keep(knots, way, slack);
    }

    /// <summary>Takes these as the knots it last stepped through.</summary>
    public void Keep(ReadOnlySpan<Vector2> knots, Vector2 way, float slack)
    {
        knots.CopyTo(Knots);
        Pieces = knots.Length - 1;
        Way = way;
        Slack = slack;
        Known = true;
    }

    /// <summary>Room for <paramref name="pieces"/>: the buffers grow (keeping
    /// what they hold) only past what they have held before.</summary>
    public void Hold(int pieces)
    {
        if (pieces + 1 <= Knots.Length)
        {
            return;
        }
        int room = Math.Max(pieces, 2 * (Knots.Length - 1));
        int points = room * NodeEditor.RopePointsPerPiece;
        Array.Resize(ref Positions, points);
        Array.Resize(ref Previous, points);
        Array.Resize(ref Rest, points);
        Array.Resize(ref Offsets, points);
        Array.Resize(ref RestScratch, points);
        Array.Resize(ref Reach, room);
        Array.Resize(ref Spacing, room * (NodeEditor.RopePointsPerPiece + 1));
        Array.Resize(ref Knots, room + 1);
        Array.Resize(ref KnotScratch, room + 1);
    }
}
