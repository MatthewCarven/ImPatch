// Ported from imnodes (commit b2ec254): ImObjectPool, ImNodeData, ImPinData,
// ImLinkData and the ObjectPool* functions, imnodes_internal.h. imnodes is
// MIT-licensed, Copyright (c) 2019 Johann Muszynski: see LICENSE-imnodes.md
// beside this file.

using System.Numerics;
using System.Runtime.InteropServices;

namespace ImPatch;

/// <summary>
/// An object kept in an <see cref="ObjectPool{T}"/>. imnodes builds a slot's
/// object with placement new and runs its destructor when the slot is freed;
/// here <see cref="Construct"/> and <see cref="Destruct"/> do the same to an
/// object that stays in its slot, so a slot allocates only the first time
/// the pool grows into it.
/// </summary>
internal abstract class PoolObject
{
    public int Id;

    /// <summary>imnodes' constructor taking the id: every field back to its
    /// starting value.</summary>
    public abstract void Construct(int id);

    /// <summary>imnodes' destructor. Only a node's does anything.</summary>
    public virtual void Destruct()
    {
    }
}

/// <summary>A node's colours, taken from the style at <c>BeginNode</c>.</summary>
internal struct NodeColorStyle
{
    public uint Background, BackgroundHovered, BackgroundSelected, Outline, Titlebar, TitlebarHovered, TitlebarSelected;
}

/// <summary>A node's layout values, taken from the style at <c>BeginNode</c>.</summary>
internal struct NodeLayoutStyle
{
    public float CornerRounding;
    public Vector2 Padding;
    public float BorderThickness;
}

/// <summary>imnodes' <c>ImNodeData</c>.</summary>
internal sealed class NodeData : PoolObject
{
    /// <summary>The node's origin, in grid space.</summary>
    public Vector2 Origin;
    public Rect TitleBarContentRect;
    public Rect Rect;
    public NodeColorStyle ColorStyle;
    public NodeLayoutStyle LayoutStyle;
    public readonly List<int> PinIndices = [];
    public bool Draggable;

    /// <summary>How far a node drag moved the node this frame, set as it
    /// moves (meaningful only for a selected, draggable node in a frame that
    /// drags), so the bend points of a link between two moved nodes move
    /// with them (plan step W4; not in imnodes).</summary>
    public Vector2 TranslatedBy;

    public override void Construct(int id)
    {
        Id = id;
        TranslatedBy = default;
        Origin = default;
        TitleBarContentRect = default;
        Rect = default;
        ColorStyle = default;
        LayoutStyle = default;
        PinIndices.Clear();
        Draggable = true;
    }

    /// <summary>imnodes' <c>~ImNodeData</c> marks the id as reserved.</summary>
    public override void Destruct() => Id = int.MinValue;
}

/// <summary>A pin's colours, taken from the style at the attribute's begin.</summary>
internal struct PinColorStyle
{
    public uint Background, Hovered;
}

/// <summary>imnodes' <c>ImPinData</c>.</summary>
internal sealed class PinData : PoolObject
{
    public int ParentNodeIdx;
    public Rect AttributeRect;
    public AttributeType Type;
    public PinShape Shape;

    /// <summary>The pin's centre, in screen space.</summary>
    public Vector2 Pos;
    public AttributeFlags Flags;
    public PinColorStyle ColorStyle;

    /// <summary>The pin's label this frame, or null, its text colour and
    /// its tag's outline colour, all taken as the attribute begins (plan step
    /// W7; not in imnodes).</summary>
    public string? Label;
    public uint LabelTextColor;
    public uint LabelOutlineColor;

    /// <summary>Where the label's tag was drawn this frame, in screen space,
    /// valid while <see cref="LabelDrawn"/>.</summary>
    public Rect LabelRect;
    public bool LabelDrawn;

    public override void Construct(int id)
    {
        Id = id;
        ParentNodeIdx = 0;
        AttributeRect = default;
        Type = AttributeType.None;
        Shape = PinShape.CircleFilled;
        Pos = default;
        Flags = AttributeFlags.None;
        ColorStyle = default;
        Label = null;
        LabelTextColor = 0;
        LabelOutlineColor = 0;
        LabelRect = default;
        LabelDrawn = false;
    }
}

/// <summary>A link's colours, taken from the style at <c>Link</c>. The
/// outlines, one per state, are not in imnodes.</summary>
internal struct LinkColorStyle
{
    public uint Base, Hovered, Selected, Outline, OutlineHovered, OutlineSelected;
}

/// <summary>A link's widths and slack (plan step W8), taken from the style
/// at <c>Link</c>, as a node's layout values are at <c>BeginNode</c>. Not in
/// imnodes, which read the thickness from the style when the editor
/// ended.</summary>
internal struct LinkLayoutStyle
{
    public float Thickness, OutlineThickness, Slack;
}

/// <summary>imnodes' <c>ImLinkData</c>, with the link's widths and bend
/// points.</summary>
internal sealed class LinkData : PoolObject
{
    /// <summary>The link's pins. A loose link (<see cref="NodeEditor.LooseLink(int, int, System.Numerics.Vector2)"/>,
    /// plan step W5) has no end pin: <see cref="EndPinIdx"/> is -1, and
    /// <see cref="LooseEnd"/> is where its free end lies.</summary>
    public int StartPinIdx, EndPinIdx;

    /// <summary>A loose link's free end this frame, in grid space (plan step
    /// W5; not in imnodes). Meaningless while <see cref="EndPinIdx"/> names a
    /// pin.</summary>
    public Vector2 LooseEnd;
    public LinkColorStyle ColorStyle;
    public LinkLayoutStyle LayoutStyle;

    /// <summary>The link's bend points this frame, in grid space, from its
    /// output end to its input end: the app's, copied at <c>Link</c> (plan
    /// step W4; not in imnodes). The list keeps its capacity from frame to
    /// frame, so a warm frame copies them without allocating.</summary>
    public readonly List<Vector2> Points = [];

    /// <summary>The link is a branch: it hangs from <see cref="Junction"/>'s
    /// point of another link rather than leaving its output pin (plan step
    /// W6; not in imnodes). Set at each submission.</summary>
    public bool HasJunction;
    public LinkJunction Junction;

    /// <summary>The slot of the trunk the branch hangs from this frame, or
    /// -1 (no junction, or none that holds); <c>NodeEditor.TrunkBeingMade</c>
    /// for the link being made. Worked out once all the frame's links are
    /// submitted, at <c>EndNodeEditor</c>.</summary>
    public int TrunkIdx = -1;

    /// <summary>The trunk <see cref="Junction"/> names, if it holds on its
    /// own, before chains of trunks are checked for loops: scratch for
    /// working out <see cref="TrunkIdx"/>.</summary>
    public int TrunkCandidate = -1;

    /// <summary>The link's label this frame, or null, and its text colour,
    /// both taken at each submission (plan step W7; not in imnodes).</summary>
    public string? Label;
    public uint LabelTextColor;

    /// <summary>Where the label's tag was drawn this frame, in screen space,
    /// valid while <see cref="LabelDrawn"/>.</summary>
    public Rect LabelRect;
    public bool LabelDrawn;

    /// <summary>The link's rope, while links swing (plan step W9; not in
    /// imnodes): made with the slot, kept with its buffers when the slot is
    /// reused, and starting at rest for each new link. The link being made
    /// takes it when the link is pulled off a pin, and hands one over when it
    /// is made.</summary>
    public LinkRope Rope = new();

    public override void Construct(int id)
    {
        Id = id;
        StartPinIdx = 0;
        EndPinIdx = 0;
        Rope.Forget();
        LooseEnd = default;
        ColorStyle = default;
        LayoutStyle = default;
        Points.Clear();
        HasJunction = false;
        Junction = default;
        TrunkIdx = -1;
        TrunkCandidate = -1;
        Label = null;
        LabelTextColor = 0;
        LabelRect = default;
        LabelDrawn = false;
    }
}

/// <summary>
/// imnodes' <c>ImObjectPool</c>: the caller's ids mapped to slots that are
/// reused. Each frame <see cref="ObjectPools.Reset{T}"/> marks every slot
/// unused, the frame's calls mark the ones still submitted, and
/// <see cref="ObjectPools.Update{T}"/> frees the rest.
/// </summary>
internal sealed class ObjectPool<T> where T : PoolObject, new()
{
    public readonly List<T> Pool = [];
    public readonly List<bool> InUse = [];

    /// <summary>Freed slots, reused last freed first.</summary>
    public readonly List<int> FreeList = [];

    /// <summary>Id to slot. A freed id maps to -1 (imnodes' <c>ImGuiStorage</c>
    /// keeps the key).</summary>
    public readonly Dictionary<int, int> IdMap = [];

    /// <summary>The id's slot, or -1 (imnodes' <c>IdMap.GetInt(id, -1)</c>).</summary>
    public int IdToIndex(int id) => IdMap.TryGetValue(id, out int index) ? index : -1;
}

/// <summary>imnodes' <c>ObjectPool*</c> functions, with the node pool's own
/// versions taking the editor whose depth order they keep.</summary>
internal static class ObjectPools
{
    public static int Find<T>(ObjectPool<T> objects, int id) where T : PoolObject, new() => objects.IdToIndex(id);

    /// <summary>Frees every slot no longer in use (imnodes' generic
    /// <c>ObjectPoolUpdate</c>).</summary>
    public static void Update<T>(ObjectPool<T> objects) where T : PoolObject, new()
    {
        for (int i = 0; i < objects.InUse.Count; ++i)
        {
            int id = objects.Pool[i].Id;

            if (!objects.InUse[i] && objects.IdToIndex(id) == i)
            {
                objects.IdMap[id] = -1;
                objects.FreeList.Add(i);
                objects.Pool[i].Destruct();
            }
        }
    }

    /// <summary>The node pool's <c>ObjectPoolUpdate</c>: a node still in use
    /// forgets its pins (they are submitted again each frame), and a node
    /// freed for the first time leaves the depth order.</summary>
    public static void UpdateNodes(EditorContext editor)
    {
        ObjectPool<NodeData> nodes = editor.Nodes;
        for (int i = 0; i < nodes.InUse.Count; ++i)
        {
            if (nodes.InUse[i])
            {
                nodes.Pool[i].PinIndices.Clear();
            }
            else
            {
                int id = nodes.Pool[i].Id;

                if (nodes.IdToIndex(id) == i)
                {
                    // Remove node idx from the depth stack the first time we
                    // detect that this idx slot is unused.
                    List<int> depthStack = editor.NodeDepthOrder;
                    int elem = depthStack.IndexOf(i);
                    Check.Assert(elem >= 0, "a freed node is missing from the depth order");
                    depthStack.RemoveAt(elem);

                    nodes.IdMap[id] = -1;
                    nodes.FreeList.Add(i);
                    nodes.Pool[i].Destruct();
                }
            }
        }
    }

    /// <summary>Marks every slot unused, at the start of a frame.</summary>
    public static void Reset<T>(ObjectPool<T> objects) where T : PoolObject, new() =>
        CollectionsMarshal.AsSpan(objects.InUse).Clear();

    /// <summary>The id's slot, made if it has none, and marked in use.</summary>
    public static int FindOrCreateIndex<T>(ObjectPool<T> objects, int id) where T : PoolObject, new()
    {
        int index = objects.IdToIndex(id);

        // Construct new object
        if (index == -1)
        {
            index = TakeSlot(objects);
            objects.Pool[index].Construct(id);
            objects.IdMap[id] = index;
        }

        // Flag it as used
        objects.InUse[index] = true;

        return index;
    }

    /// <summary>The node pool's <c>ObjectPoolFindOrCreateIndex</c>: a new node
    /// goes on top of the depth order.</summary>
    public static int FindOrCreateNodeIndex(EditorContext editor, int nodeId)
    {
        ObjectPool<NodeData> nodes = editor.Nodes;
        int nodeIdx = nodes.IdToIndex(nodeId);

        // Construct new node
        if (nodeIdx == -1)
        {
            nodeIdx = TakeSlot(nodes);
            nodes.Pool[nodeIdx].Construct(nodeId);
            nodes.IdMap[nodeId] = nodeIdx;

            editor.NodeDepthOrder.Add(nodeIdx);
        }

        // Flag node as used
        nodes.InUse[nodeIdx] = true;

        return nodeIdx;
    }

    public static T FindOrCreateObject<T>(ObjectPool<T> objects, int id) where T : PoolObject, new() =>
        objects.Pool[FindOrCreateIndex(objects, id)];

    public static NodeData FindOrCreateNode(EditorContext editor, int nodeId) =>
        editor.Nodes.Pool[FindOrCreateNodeIndex(editor, nodeId)];

    /// <summary>The last freed slot, or a new one at the end.</summary>
    private static int TakeSlot<T>(ObjectPool<T> objects) where T : PoolObject, new()
    {
        if (objects.FreeList.Count == 0)
        {
            Check.Assert(objects.Pool.Count == objects.InUse.Count, "pool and in-use flags differ in length");
            int index = objects.Pool.Count;
            objects.Pool.Add(new T());
            objects.InUse.Add(false);
            return index;
        }

        int last = objects.FreeList.Count - 1;
        int reused = objects.FreeList[last];
        objects.FreeList.RemoveAt(last);
        return reused;
    }
}
