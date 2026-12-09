// Not from imnodes: where nodes overlap, the mouse reaches only the topmost
// node under it (plan step N2, docs/cimnodes-replacement-plan.md §7; a
// departure from imnodes, editor-design §8). imnodes stacks nodes by its
// depth order when it draws them, but it leaves the order their ImGui content
// is submitted in to the app, and ImGui gives the mouse to the first item
// submitted under it. So a control of a node behind, submitted first, took a
// press meant for the node in front of it, and where the front node had no
// control of its own, any control behind it did.

using System.Numerics;
using Hexa.NET.ImGui;

namespace CSharpSynthRack.Nodes;

public static unsafe partial class NodeEditor
{
    /// <summary>
    /// The order to begin this frame's nodes in, top first, so that the
    /// topmost node under the mouse takes it. Writes into
    /// <paramref name="order"/> (at least as long as
    /// <paramref name="nodeIds"/>) the positions in <paramref name="nodeIds"/>
    /// to begin them in: first the ids this editor has no node for (new nodes,
    /// which go on top when begun), in the order given, then the others from
    /// the top of the depth order down. Call it before the frame's first
    /// <see cref="BeginNode"/>.
    /// </summary>
    /// <remarks>Not in imnodes, which leaves the order to the app. In this
    /// order each node's controls come before those of every node below it,
    /// and each node, once ended, holds the mouse wherever it lies over a node
    /// below (<see cref="EndNode"/>), so no control of a node below takes a
    /// press there. Begun in any other order the nodes behave as in imnodes:
    /// a node holds the mouse only once every node above it has been
    /// begun.</remarks>
    public static void GetNodeSubmissionOrder(ReadOnlySpan<int> nodeIds, Span<int> order)
    {
        Check.Assert(order.Length >= nodeIds.Length, "the order span is shorter than the ids");
        EditorContext editor = Editor;
        ObjectPool<NodeData> nodes = editor.Nodes;
        int count = 0;
        for (int i = 0; i < nodeIds.Length; ++i)
        {
            if (nodes.IdToIndex(nodeIds[i]) == -1)
            {
                order[count++] = i;
            }
        }

        List<int> depthStack = editor.NodeDepthOrder;
        for (int depthIdx = depthStack.Count - 1; depthIdx >= 0; --depthIdx)
        {
            int at = nodeIds.IndexOf(nodes.Pool[depthStack[depthIdx]].Id);
            if (at >= 0)
            {
                order[count++] = at;
            }
        }
        Check.Assert(count == nodeIds.Length, "a node id was given twice");
    }

    /// <summary>
    /// The end of a node: where the mouse is on it (its rectangle, or the
    /// hover circle of one of its pins that no node above covers, as imnodes
    /// finds pins) and over a node below it too, an ImGui item takes the
    /// mouse's hover, so no control of a node below, begun after this one,
    /// takes a press there. The item is disabled, so ImGui treats a press on
    /// it as one on empty space (it focuses the canvas and holds the mouse
    /// until release), and imnodes still drags the node or begins a link
    /// from the pin. It draws nothing, and ImGui's last item stays the node.
    /// It is added only once every node above this one has been begun this
    /// frame, so it never lies over a control of a node above.
    /// </summary>
    private static void HoldTheMouseOverNodesBelow(EditorContext editor, int nodeIdx)
    {
        NodesContext g = G;
        ObjectPool<NodeData> nodes = editor.Nodes;
        NodeData node = nodes.Pool[nodeIdx];
        Vector2 mouse = g.MousePos;
        float hoverRadiusSqr = g.Style.PinHoverRadius * g.Style.PinHoverRadius;

        // Nothing to hold where the mouse is not on this node.
        bool onRect = node.Rect.Contains(mouse);
        if (!onRect && !AnyPinNear(editor, node, mouse, hoverRadiusSqr))
        {
            return;
        }

        List<int> depthStack = editor.NodeDepthOrder;
        int depth = depthStack.IndexOf(nodeIdx);
        for (int above = depth + 1; above < depthStack.Count; ++above)
        {
            if (!g.NodeIdxToSubmissionIdx.ContainsKey(depthStack[above]))
            {
                return;
            }
        }

        // The nodes below have not been drawn yet this frame: their rectangles
        // are the last frame's.
        bool overNodeBelow = false;
        for (int below = 0; below < depth && !overNodeBelow; ++below)
        {
            overNodeBelow = nodes.Pool[depthStack[below]].Rect.Contains(mouse);
        }
        if (!overNodeBelow)
        {
            return;
        }

        Rect hold = node.Rect;
        if (!onRect && !LivePinNear(editor, node, depth, mouse, hoverRadiusSqr, out hold))
        {
            return;
        }

        uint id;
        fixed (byte* label = "hold"u8)
        {
            id = ImGui.GetID(label);
        }
        ref ImGuiLastItemData lastItem = ref ImGui.GetCurrentContext().LastItemData;
        ImGuiLastItemData nodeItem = lastItem;
        var bb = new ImRect(hold.Min, hold.Max);
        if (ImGuiP.ItemAdd(bb, id))
        {
            ImGuiP.ItemHoverable(bb, id, (ImGuiItemFlags)ImGuiItemFlagsPrivate.Disabled);
        }
        lastItem = nodeItem;
    }

    /// <summary>Whether the mouse is within the hover radius of one of the
    /// node's pins, covered or not.</summary>
    private static bool AnyPinNear(EditorContext editor, NodeData node, Vector2 mouse, float hoverRadiusSqr)
    {
        for (int i = 0; i < node.PinIndices.Count; ++i)
        {
            if (LengthSqr(editor.Pins.Pool[node.PinIndices[i]].Pos - mouse) < hoverRadiusSqr)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// A pin of the node within the hover radius of the mouse that no node
    /// above covers, and the square round its hover circle. These are
    /// imnodes' own tests (<c>ResolveOccludedPins</c>, <c>ResolveHoveredPin</c>),
    /// on the same data: the pin's centre as the last frame drew it, and the
    /// rectangles of the nodes above as this frame laid them out.
    /// </summary>
    private static bool LivePinNear(
        EditorContext editor, NodeData node, int depth, Vector2 mouse, float hoverRadiusSqr, out Rect circle)
    {
        List<int> depthStack = editor.NodeDepthOrder;
        float radius = G.Style.PinHoverRadius;
        for (int i = 0; i < node.PinIndices.Count; ++i)
        {
            Vector2 pinPos = editor.Pins.Pool[node.PinIndices[i]].Pos;
            if (LengthSqr(pinPos - mouse) >= hoverRadiusSqr)
            {
                continue;
            }

            bool occluded = false;
            for (int above = depth + 1; above < depthStack.Count && !occluded; ++above)
            {
                occluded = editor.Nodes.Pool[depthStack[above]].Rect.Contains(pinPos);
            }
            if (!occluded)
            {
                circle = new Rect(pinPos - new Vector2(radius, radius), pinPos + new Vector2(radius, radius));
                return true;
            }
        }
        circle = default;
        return false;
    }
}
