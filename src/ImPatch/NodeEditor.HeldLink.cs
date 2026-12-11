// Not from imnodes: click-click links (plan step W3,
// docs/cimnodes-replacement-plan.md §7; a departure from imnodes, editor-design
// §8). With NodesIO.HoldLinksOnClick on, a click on a pin holds a new link
// from it: it follows the mouse with no button down, and the next press ends
// it. imnodes makes links by a press, drag and release only.
//
// The held link is imnodes' link creation (ClickInteractionType.LinkCreation)
// with LinkCreationState.Held set, so hovering, snapping and drawing are the
// dragged link's own. What differs is how it ends: a press, not a release,
// and the press does nothing else.

using System.Numerics;
using Hexa.NET.ImGui;

namespace CSharpSynthRack.Nodes;

public static unsafe partial class NodeEditor
{
    /// <summary>
    /// Whether a link is held (<see cref="NodesIO.HoldLinksOnClick"/>), and
    /// from which attribute: begun by a click on that attribute's pin, it
    /// follows the mouse until a press ends it. False in the frame a press
    /// ended it. Call after <see cref="EndNodeEditor"/>. Not in imnodes.
    /// </summary>
    public static bool IsLinkHeld(out int startedAtAttributeId)
    {
        Check.Assert(G.CurrentScope == Scope.None, "call after EndNodeEditor");
        EditorContext editor = Editor;
        bool held = editor.ClickInteraction.LinkCreation.Held;
        startedAtAttributeId = held ? editor.Pins.Pool[editor.ClickInteraction.LinkCreation.StartPinIdx].Id : 0;
        return held;
    }

    /// <summary>A link is held and nothing else is under way (a pan begun
    /// while it is held is under way).</summary>
    private static bool IsHoldingLink(EditorContext editor) =>
        editor.ClickInteraction.Type == ClickInteractionType.LinkCreation && editor.ClickInteraction.LinkCreation.Held;

    /// <summary>
    /// At the release that would drop a link begun from a pin: whether it is
    /// held instead. It is when the link was begun from the pin (or from a
    /// loose link's plug, plan step W5) rather than by detaching one, and the
    /// press was a click to hold (<see cref="IsClickToHold"/>).
    /// </summary>
    private static bool ShouldHoldLink(EditorContext editor) =>
        editor.ClickInteraction.LinkCreation.Type != LinkCreationType.FromDetach && IsClickToHold();

    /// <summary>
    /// At a release: whether the IO holds links on a click and the press was
    /// one: the mouse never went past ImGui's drag threshold from where it
    /// was pressed, the release frame's position included (ImGui stops
    /// measuring once the button is up).
    /// </summary>
    private static bool IsClickToHold()
    {
        NodesContext g = G;
        if (!g.Io.HoldLinksOnClick)
        {
            return false;
        }

        ImGuiIOPtr io = ImGui.GetIO();
        float threshold = io.MouseDragThreshold;
        float moved = MathF.Max(io.MouseDragMaxDistanceSqr[0], LengthSqr(g.MousePos - io.MouseClickedPos[0]));
        return moved < threshold * threshold;
    }

    /// <summary>
    /// A held link, once drawn this frame: a right press or Escape lets it
    /// go; a left press makes it where it snaps to a pin
    /// (<paramref name="canMake"/>: a pin it may join, and no link joins the
    /// two already), leaves it loose on free canvas with loose ends on (plan
    /// step W5), and lets it go anywhere else, except in the minimap, which
    /// moves the view and keeps it held.
    /// </summary>
    private static void UpdateHeldLink(EditorContext editor, bool canMake)
    {
        NodesContext g = G;
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            LetGoOfHeldLink(editor, waitForRelease: true);
            return;
        }

        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            LetGoOfHeldLink(editor, waitForRelease: false);
            return;
        }

        if (!g.LeftMouseClicked || g.MiniMapWindowHovered)
        {
            return;
        }

        if (!canMake)
        {
            if (g.Io.LooseLinkEnds && OverFreeCanvas())
            {
                LeaveLinkLoose(editor);
                editor.ClickInteraction.LinkCreation.Held = false;
                editor.ClickInteraction.Type = ClickInteractionType.WaitForRelease;
                return;
            }
            LetGoOfHeldLink(editor, waitForRelease: true);
            return;
        }

        // Made, as a dragged link is on release: the queries read the two
        // pins from the link creation's state.
        g.UIState |= UIState.LinkCreated;
        editor.ClickInteraction.LinkCreation.EndPinIdx = g.HoveredPinIdx;
        AddTheBranchPoint(editor);
        editor.ClickInteraction.LinkCreation.Held = false;
        editor.ClickInteraction.Type = ClickInteractionType.WaitForRelease;
    }

    /// <summary>
    /// Lets the held link go, with nothing made: reported as a dropped link,
    /// as a dragged one let go of away from a pin is. With
    /// <paramref name="waitForRelease"/> (a press let it go) nothing else
    /// happens until the buttons are up. A pan under way goes on.
    /// </summary>
    private static void LetGoOfHeldLink(EditorContext editor, bool waitForRelease)
    {
        G.UIState |= UIState.LinkDropped;
        editor.ClickInteraction.LinkCreation.Held = false;
        if (editor.ClickInteraction.Type == ClickInteractionType.LinkCreation)
        {
            editor.ClickInteraction.Type = waitForRelease ? ClickInteractionType.WaitForRelease : ClickInteractionType.None;
        }
    }

    /// <summary>
    /// With a link held, an ImGui item over the whole canvas takes the
    /// mouse's hover before any node's content is submitted, so no control
    /// in a node takes the press that ends the link (or the wheel, or shows
    /// its hover). As the hold where nodes overlap (<c>NodeEditor.Overlap.cs</c>)
    /// it is disabled, so ImGui treats a press on it as one on empty space;
    /// it draws nothing, and ImGui's last item is put back. The minimap, a
    /// child window, keeps the mouse where it lies.
    /// </summary>
    private static void HoldTheMouseForTheHeldLink(EditorContext editor)
    {
        if (!editor.ClickInteraction.LinkCreation.Held)
        {
            return;
        }

        Rect canvas = G.CanvasRectScreenSpace;
        uint id;
        fixed (byte* label = "held_link"u8)
        {
            id = ImGui.GetID(label);
        }
        ref ImGuiLastItemData lastItem = ref ImGui.GetCurrentContext().LastItemData;
        ImGuiLastItemData before = lastItem;
        var bb = new ImRect(canvas.Min, canvas.Max);
        if (ImGuiP.ItemAdd(bb, id))
        {
            ImGuiP.ItemHoverable(bb, id, (ImGuiItemFlags)ImGuiItemFlagsPrivate.Disabled);
        }
        lastItem = before;
    }

    /// <summary>The link being made (dragged or held), from its pin to
    /// <paramref name="endPos"/>, in the style as it is when the editor ends,
    /// outline included; through the bend points of the link it was detached
    /// from, if any (plan step W4); and from its dot, drawn over it, when it
    /// branches from a link still there (plan step W6).</summary>
    private static void DrawLinkBeingMade(EditorContext editor, PinData startPin, Vector2 endPos)
    {
        NodesContext g = G;
        editor.LinkCreationEnd = endPos;
        Vector2 startPos = GetScreenSpacePinCoordinates(editor, startPin);
        bool branch = editor.ClickInteraction.LinkCreation.FromJunction && startPin.Type == AttributeType.Output;
        if (editor.LinkCreationPoints.Count != 0 || branch)
        {
            Span<Vector2> knots = LinkKnots(editor, startPos, endPos, startPin.Type, editor.LinkCreationPoints);
            branch = BranchBeingMade(editor, startPin, knots, out Vector2 startWay);
            if (editor.LinkCreationPoints.Count != 0 || branch)
            {
                DrawLinkPath(
                    knots,
                    startWay,
                    g.Style.Colors[(int)NodesCol.Link],
                    g.Style.LinkThickness,
                    g.Style.Colors[(int)NodesCol.LinkOutline],
                    g.Style.LinkOutlineThickness,
                    g.Style.LinkLineSegmentsPerLength,
                    g.Style.LinkSlack);
                if (branch)
                {
                    DrawDotOfLinkBeingMade(editor, knots[0]);
                }
                return;
            }
        }

        CubicBezier cubicBezier = GetCubicBezier(startPos, endPos, startPin.Type, g.Style.LinkLineSegmentsPerLength, g.Style.LinkSlack);
        DrawLinkCurve(
            cubicBezier,
            g.Style.Colors[(int)NodesCol.Link],
            g.Style.LinkThickness,
            g.Style.Colors[(int)NodesCol.LinkOutline],
            g.Style.LinkOutlineThickness);
    }
}
