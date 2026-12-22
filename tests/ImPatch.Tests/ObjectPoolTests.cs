using System.Numerics;
using ImPatch;

namespace ImPatch.Tests;

/// <summary>
/// The node library's object pools, as imnodes keeps them
/// (<c>imnodes_internal.h</c>, <c>ObjectPool*</c>): ids map to slots, a frame
/// marks the slots it submits, the rest are freed, and freed slots are reused
/// last freed first with every field back to its starting value. The node
/// pool also keeps the depth order.
/// </summary>
public class ObjectPoolTests
{
    [Fact]
    public void NewIdsTakeNewSlotsInOrder()
    {
        var pins = new ObjectPool<PinData>();
        Assert.Equal(0, ObjectPools.FindOrCreateIndex(pins, 70));
        Assert.Equal(1, ObjectPools.FindOrCreateIndex(pins, -5));
        Assert.Equal(0, ObjectPools.FindOrCreateIndex(pins, 70));
        Assert.Equal((0, 1, -1), (ObjectPools.Find(pins, 70), ObjectPools.Find(pins, -5), ObjectPools.Find(pins, 3)));
        Assert.Equal([true, true], pins.InUse);
        Assert.Equal((70, -5), (pins.Pool[0].Id, pins.Pool[1].Id));
    }

    [Fact]
    public void AFrameFreesWhatItDidNotSubmit()
    {
        var pins = new ObjectPool<PinData>();
        ObjectPools.FindOrCreateIndex(pins, 10);
        ObjectPools.FindOrCreateIndex(pins, 11);
        ObjectPools.FindOrCreateIndex(pins, 12);

        ObjectPools.Reset(pins);
        Assert.Equal([false, false, false], pins.InUse);
        ObjectPools.FindOrCreateIndex(pins, 11);
        ObjectPools.Update(pins);

        Assert.Equal((-1, 1, -1), (ObjectPools.Find(pins, 10), ObjectPools.Find(pins, 11), ObjectPools.Find(pins, 12)));
        Assert.Equal([0, 2], pins.FreeList);

        // A second update frees nothing twice.
        ObjectPools.Update(pins);
        Assert.Equal([0, 2], pins.FreeList);
    }

    [Fact]
    public void FreedSlotsAreReusedLastFreedFirstAndStartClean()
    {
        var pins = new ObjectPool<PinData>();
        ObjectPools.FindOrCreateIndex(pins, 10);
        ObjectPools.FindOrCreateIndex(pins, 11);
        pins.Pool[1].Pos = new Vector2(5, 6);
        pins.Pool[1].Shape = PinShape.Quad;
        pins.Pool[1].Flags = AttributeFlags.EnableLinkCreationOnSnap;
        pins.Pool[1].ParentNodeIdx = 4;

        ObjectPools.Reset(pins);
        ObjectPools.Update(pins);
        Assert.Equal([0, 1], pins.FreeList);

        Assert.Equal(1, ObjectPools.FindOrCreateIndex(pins, 99));
        Assert.Equal(0, ObjectPools.FindOrCreateIndex(pins, 98));
        Assert.Equal(2, ObjectPools.FindOrCreateIndex(pins, 97));
        PinData reused = pins.Pool[1];
        Assert.Equal((99, Vector2.Zero, PinShape.CircleFilled, AttributeFlags.None, 0),
            (reused.Id, reused.Pos, reused.Shape, reused.Flags, reused.ParentNodeIdx));
        Assert.Equal(AttributeType.None, reused.Type);
    }

    /// <summary>A freed pin or link keeps its id (its destructor does
    /// nothing in imnodes); a freed node's id becomes <c>INT_MIN</c>.</summary>
    [Fact]
    public void OnlyAFreedNodeLosesItsId()
    {
        var editor = new EditorContext();
        ObjectPools.FindOrCreateIndex(editor.Links, 8);
        ObjectPools.FindOrCreateNodeIndex(editor, 9);

        ObjectPools.Reset(editor.Links);
        ObjectPools.Update(editor.Links);
        ObjectPools.Reset(editor.Nodes);
        ObjectPools.UpdateNodes(editor);

        Assert.Equal(8, editor.Links.Pool[0].Id);
        Assert.Equal(int.MinValue, editor.Nodes.Pool[0].Id);
    }

    [Fact]
    public void NewNodesGoOnTopAndFreedNodesLeaveTheDepthOrder()
    {
        var editor = new EditorContext();
        ObjectPools.FindOrCreateNodeIndex(editor, 100);
        ObjectPools.FindOrCreateNodeIndex(editor, 200);
        ObjectPools.FindOrCreateNodeIndex(editor, 300);
        Assert.Equal([0, 1, 2], editor.NodeDepthOrder);

        // An existing node doesn't move.
        ObjectPools.FindOrCreateNodeIndex(editor, 100);
        Assert.Equal([0, 1, 2], editor.NodeDepthOrder);

        ObjectPools.Reset(editor.Nodes);
        ObjectPools.FindOrCreateNodeIndex(editor, 100);
        ObjectPools.FindOrCreateNodeIndex(editor, 300);
        ObjectPools.UpdateNodes(editor);
        Assert.Equal([0, 2], editor.NodeDepthOrder);

        // The freed slot is reused, on top.
        Assert.Equal(1, ObjectPools.FindOrCreateNodeIndex(editor, 400));
        Assert.Equal([0, 2, 1], editor.NodeDepthOrder);
    }

    [Fact]
    public void ANodeInUseForgetsItsPinsAndAReusedNodeStartsClean()
    {
        var editor = new EditorContext();
        NodeData kept = ObjectPools.FindOrCreateNode(editor, 1);
        NodeData dropped = ObjectPools.FindOrCreateNode(editor, 2);
        kept.PinIndices.AddRange([3, 4]);
        dropped.PinIndices.Add(5);
        dropped.Draggable = false;
        dropped.Origin = new Vector2(30, 40);

        ObjectPools.Reset(editor.Nodes);
        ObjectPools.FindOrCreateNodeIndex(editor, 1);
        ObjectPools.UpdateNodes(editor);
        Assert.Empty(kept.PinIndices);

        NodeData again = ObjectPools.FindOrCreateNode(editor, 7);
        Assert.Same(dropped, again);
        Assert.Equal((7, Vector2.Zero, true), (again.Id, again.Origin, again.Draggable));
        Assert.Empty(again.PinIndices);
    }

    /// <summary>Once warm, a frame of reset, submit and update allocates
    /// nothing (docs/frame-and-threads.md#allocation: a collection would
    /// pause an app's real-time threads).</summary>
    [Fact]
    public void AWarmFrameAllocatesNothing()
    {
        var editor = new EditorContext();
        void Frame()
        {
            ObjectPools.Reset(editor.Nodes);
            ObjectPools.Reset(editor.Pins);
            for (int n = 0; n < 20; n++)
            {
                int node = ObjectPools.FindOrCreateNodeIndex(editor, n);
                for (int p = 0; p < 4; p++)
                    editor.Nodes.Pool[node].PinIndices.Add(ObjectPools.FindOrCreateIndex(editor.Pins, n * 10 + p));
            }
            ObjectPools.UpdateNodes(editor);
            ObjectPools.Update(editor.Pins);
        }

        Frame();
        Frame();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10; i++)
            Frame();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
