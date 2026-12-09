// Ported from imnodes (commit b2ec254): ImDrawListGrowChannels and
// ImDrawListSplitterSwapChannels, imnodes.cpp. imnodes is MIT-licensed,
// Copyright (c) 2019 Johann Muszynski: see LICENSE-imnodes.md beside this
// file.

using System.Runtime.InteropServices;
using Hexa.NET.ImGui;

namespace CSharpSynthRack.Nodes;

/// <summary>
/// imnodes' two edits to Dear ImGui's draw-list splitter: adding channels to a
/// split that is already open, and swapping two channels, which is how it
/// draws nodes in depth order. Both reach into the splitter's fields, as
/// imnodes does in C++.
/// </summary>
/// <remarks>
/// ImGui grows its vectors with its own allocator, and the splitter frees
/// them with it, so <see cref="Reserve"/> does the same as <c>ImVector</c>:
/// <c>ImGui::MemAlloc</c>, a copy, <c>ImGui::MemFree</c>, and the same growth
/// rule. Hexa's <c>ImVector&lt;T&gt;</c> keeps its fields private, so
/// <see cref="RawVector"/> reads the same layout.
/// </remarks>
internal static unsafe class DrawListChannels
{
    /// <summary>The layout of Dear ImGui's <c>ImVector</c> (and of Hexa's
    /// <c>ImVector&lt;T&gt;</c>): size, capacity, data.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct RawVector
    {
        public int Size;
        public int Capacity;
        public void* Data;
    }

    /// <summary>Adds <paramref name="numChannels"/> channels after the open
    /// ones (imnodes' <c>ImDrawListGrowChannels</c>). With no split open, it
    /// splits into <paramref name="numChannels"/> + 1: the existing content
    /// stays in channel 0.</summary>
    public static void Grow(ImDrawListPtr drawList, int numChannels)
    {
        ImDrawList* list = drawList.Handle;
        ImDrawListSplitter* splitter = &list->Splitter;

        if (splitter->Count == 1)
        {
            splitter->Split(drawList, numChannels + 1);
            return;
        }

        // NOTE: this logic has been lifted from ImDrawListSplitter::Split with
        // slight modifications to allow nested splits. The main modification
        // is that we only create new ImDrawChannel instances after
        // splitter._Count, instead of over the whole splitter._Channels array
        // like the regular ImDrawListSplitter::Split method does.

        var channels = (RawVector*)&splitter->Channels;
        // NOTE: _Channels is not resized down, and therefore
        // _Count <= _Channels.size()! (imnodes calls this size the capacity.)
        int oldChannelCapacity = channels->Size;
        int oldChannelCount = splitter->Count;
        int requestedChannelCount = oldChannelCount + numChannels;
        if (oldChannelCapacity < requestedChannelCount)
            Resize<ImDrawChannel>(channels, requestedChannelCount);

        splitter->Count = requestedChannelCount;

        var clipRects = (RawVector*)&list->ClipRectStack;
        var textures = (RawVector*)&list->TextureStack;
        for (int i = oldChannelCount; i < requestedChannelCount; ++i)
        {
            ImDrawChannel* channel = (ImDrawChannel*)channels->Data + i;

            // If we're inside the old capacity region of the array, we need to
            // reuse the existing memory of the command and index buffers.
            if (i < oldChannelCapacity)
            {
                ((RawVector*)&channel->CmdBuffer)->Size = 0;
                ((RawVector*)&channel->IdxBuffer)->Size = 0;
            }
            // Else, we need to construct new draw channels.
            else
            {
                *channel = default;
            }

            ImDrawCmd drawCmd = default;
            drawCmd.ClipRect = Back<System.Numerics.Vector4>(clipRects);
            drawCmd.TexRef = Back<ImTextureRef>(textures);
            PushBack((RawVector*)&channel->CmdBuffer, drawCmd);
        }
    }

    /// <summary>Swaps two channels' contents (imnodes'
    /// <c>ImDrawListSplitterSwapChannels</c>). The current channel's content
    /// lives in the draw list itself while it is current, so the current index
    /// follows the swap.</summary>
    public static void Swap(ImDrawListPtr drawList, int lhsIdx, int rhsIdx)
    {
        if (lhsIdx == rhsIdx)
            return;

        ImDrawListSplitter* splitter = &drawList.Handle->Splitter;
        Check.Assert(lhsIdx >= 0 && lhsIdx < splitter->Count, "channel out of range");
        Check.Assert(rhsIdx >= 0 && rhsIdx < splitter->Count, "channel out of range");

        var channels = (ImDrawChannel*)((RawVector*)&splitter->Channels)->Data;
        (channels[lhsIdx], channels[rhsIdx]) = (channels[rhsIdx], channels[lhsIdx]);

        int currentChannel = splitter->Current;

        if (currentChannel == lhsIdx)
            splitter->Current = rhsIdx;
        else if (currentChannel == rhsIdx)
            splitter->Current = lhsIdx;
    }

    /// <summary>Makes a channel current (the splitter's
    /// <c>SetCurrentChannel</c>, which imnodes calls on the splitter
    /// directly).</summary>
    public static void SetCurrent(ImDrawListPtr drawList, int channel) =>
        drawList.Handle->Splitter.SetCurrentChannel(drawList, channel);

    /// <summary>The number of open channels (the splitter's <c>_Count</c>).</summary>
    public static int Count(ImDrawListPtr drawList) => drawList.Handle->Splitter.Count;

    /// <summary>The channel being drawn into (the splitter's <c>_Current</c>).</summary>
    public static int Current(ImDrawListPtr drawList) => drawList.Handle->Splitter.Current;

    /// <summary>A channel's first draw command's clip rectangle, as
    /// <see cref="Grow"/> set it (for the tests).</summary>
    public static System.Numerics.Vector4 FirstClipRect(ImDrawListPtr drawList, int channel)
    {
        ImDrawListSplitter* splitter = &drawList.Handle->Splitter;
        var ch = (ImDrawChannel*)((RawVector*)&splitter->Channels)->Data + channel;
        var cmds = (RawVector*)&ch->CmdBuffer;
        return cmds->Size == 0 ? default : ((ImDrawCmd*)cmds->Data)->ClipRect;
    }

    /// <summary>A channel's number of draw commands (for the tests).</summary>
    public static int CommandCount(ImDrawListPtr drawList, int channel)
    {
        ImDrawListSplitter* splitter = &drawList.Handle->Splitter;
        var ch = (ImDrawChannel*)((RawVector*)&splitter->Channels)->Data + channel;
        return ((RawVector*)&ch->CmdBuffer)->Size;
    }

    /// <summary>A channel's number of indices (for the tests).</summary>
    public static int IndexCount(ImDrawListPtr drawList, int channel)
    {
        ImDrawListSplitter* splitter = &drawList.Handle->Splitter;
        var ch = (ImDrawChannel*)((RawVector*)&splitter->Channels)->Data + channel;
        return ((RawVector*)&ch->IdxBuffer)->Size;
    }

    private static T Back<T>(RawVector* vector) where T : unmanaged
    {
        Check.Assert(vector->Size > 0, "back of an empty vector");
        return ((T*)vector->Data)[vector->Size - 1];
    }

    private static void PushBack<T>(RawVector* vector, T value) where T : unmanaged
    {
        if (vector->Size == vector->Capacity)
            Reserve<T>(vector, GrowCapacity(vector, vector->Size + 1));
        ((T*)vector->Data)[vector->Size] = value;
        vector->Size++;
    }

    /// <summary><c>ImVector::resize</c>: new elements are left as they are.</summary>
    private static void Resize<T>(RawVector* vector, int newSize) where T : unmanaged
    {
        if (newSize > vector->Capacity)
            Reserve<T>(vector, GrowCapacity(vector, newSize));
        vector->Size = newSize;
    }

    /// <summary><c>ImVector::_grow_capacity</c>.</summary>
    private static int GrowCapacity(RawVector* vector, int size)
    {
        int newCapacity = vector->Capacity != 0 ? vector->Capacity + vector->Capacity / 2 : 8;
        return newCapacity > size ? newCapacity : size;
    }

    /// <summary><c>ImVector::reserve</c>.</summary>
    private static void Reserve<T>(RawVector* vector, int newCapacity) where T : unmanaged
    {
        if (newCapacity <= vector->Capacity)
            return;
        var newData = ImGui.MemAlloc((nuint)(newCapacity * sizeof(T)));
        if (vector->Data != null)
        {
            Buffer.MemoryCopy(vector->Data, newData, (long)newCapacity * sizeof(T), (long)vector->Size * sizeof(T));
            ImGui.MemFree(vector->Data);
        }
        vector->Data = newData;
        vector->Capacity = newCapacity;
    }
}
