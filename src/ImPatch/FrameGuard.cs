// Not from imnodes: whether a finished frame looks any different from the
// last one shown (docs/frame-and-threads.md#a-frame-that-looks-like-the-last).
//
// ImGui is immediate mode: the app and ImPatch build every frame's draw lists
// afresh, so neither can leave a frame out and keep its picture. Once a frame
// is built, though, its draw data is all a renderer reads. When that is byte
// for byte the last shown frame's, drawing it again gives the picture already
// on the screen, and the app can skip the renderer and the present, which is
// where a still window's GPU time goes.
//
// The bytes themselves are kept and compared, not a hash of them, so two
// different pictures are never taken for one.

using System.Numerics;
using Hexa.NET.ImGui;

namespace ImPatch;

/// <summary>
/// Tells an app when a finished frame is the picture already on the screen,
/// so it can skip drawing and presenting it. Make one for each window, ask
/// <see cref="HasChanged"/> after <c>ImGui.Render()</c>, and when it says no,
/// don't call the renderer or swap buffers: wait a moment for input instead
/// (presenting is what paced the loop). It looks at everything ImGui drew,
/// the app's own windows included, not only the node editor. Not in imnodes.
/// </summary>
/// <remarks>
/// <para>What it can't see, the app tells it with <see cref="Invalidate"/>:
/// the window needing its picture again (exposed, resized, restored), a
/// texture of the app's own whose pixels changed, and anything the app draws
/// outside ImGui. A frame with a draw callback always counts as changed, as
/// a callback may draw anything.</para>
/// <para>It keeps a copy of the last shown frame's draw data, which grows to
/// the largest frame it has seen; after that it allocates nothing. Use it
/// from the thread that draws ImGui.</para>
/// </remarks>
public sealed unsafe class FrameGuard
{
    /// <summary>What a frame's bytes begin with: where it is drawn.</summary>
    private readonly record struct FrameHeader(Vector2 DisplayPos, Vector2 DisplaySize, Vector2 FramebufferScale, int Lists);

    /// <summary>What each draw list's bytes begin with, so the same bytes
    /// shared out differently between its buffers are a different
    /// list.</summary>
    private readonly record struct ListHeader(int Commands, int Vertices, int Indices);

    /// <summary>The last shown frame's bytes: its header, then each list's
    /// header, commands, vertices and indices.</summary>
    private byte[] _shown = [];

    /// <summary>How many of <see cref="_shown"/> are that frame's, or -1:
    /// nothing to compare with, so the next frame counts as changed.</summary>
    private int _length = -1;

    /// <summary>
    /// Whether <paramref name="drawData"/> (<c>ImGui.GetDrawData()</c>, after
    /// <c>ImGui.Render()</c>) would give a picture other than the last one
    /// this returned true for. True: draw it and present it, as the next
    /// frame is compared with this one. False: the screen shows it already.
    /// Ask once for each frame built. The first frame counts as changed, as
    /// does any with a texture waiting for the renderer (new glyphs, say) or
    /// a draw callback.
    /// </summary>
    public bool HasChanged(ImDrawDataPtr drawData)
    {
        ImDrawData* data = drawData.Handle;
        if (data is null || data->Valid == 0)
        {
            _length = -1;
            return true;
        }

        long bytes = sizeof(FrameHeader);
        for (int i = 0; i < data->CmdListsCount; ++i)
        {
            bytes += Bytes(data->CmdLists.Data[i].Handle);
        }
        int length = checked((int)bytes);
        var frame = new Comparison(length != _length || TextureWaits(data));
        if (_shown.Length < length)
        {
            _shown = new byte[Math.Max(length, 2 * _shown.Length)];
            frame.Changed = true;
        }

        var header = new FrameHeader(data->DisplayPos, data->DisplaySize, data->FramebufferScale, data->CmdListsCount);
        Take(ref frame, &header, sizeof(FrameHeader));
        for (int i = 0; i < data->CmdListsCount; ++i)
        {
            ImDrawList* list = data->CmdLists.Data[i].Handle;
            var sizes = new ListHeader(list->CmdBuffer.Size, list->VtxBuffer.Size, list->IdxBuffer.Size);
            Take(ref frame, &sizes, sizeof(ListHeader));
            Take(ref frame, list->CmdBuffer.Data, sizes.Commands * sizeof(ImDrawCmd));
            Take(ref frame, list->VtxBuffer.Data, sizes.Vertices * sizeof(ImDrawVert));
            Take(ref frame, list->IdxBuffer.Data, sizes.Indices * sizeof(ushort));
            frame.CallsBack |= CallsBack(list);
        }
        _length = length;
        return frame.Changed || frame.CallsBack;
    }

    /// <summary>
    /// The screen no longer shows the last frame, or shows more than ImGui
    /// drew: the next frame counts as changed, whatever it holds. Call it
    /// when the window is exposed, resized or restored, when the pixels of a
    /// texture the app draws changed, or when anything drawn outside ImGui
    /// did.
    /// </summary>
    public void Invalidate() => _length = -1;

    /// <summary>One frame's comparison as it goes: how far it has come, and
    /// whether anything differed yet.</summary>
    private struct Comparison(bool changed)
    {
        public int At;
        public bool Changed = changed;
        public bool CallsBack;
    }

    /// <summary>The next bytes of the frame, against the shown frame's in the
    /// same place. From the first difference on they are copied over
    /// them; until then the shown frame holds them already.</summary>
    private void Take(ref Comparison frame, void* from, int count)
    {
        var now = new ReadOnlySpan<byte>(from, count);
        Span<byte> shown = _shown.AsSpan(frame.At, count);
        if (!frame.Changed && !now.SequenceEqual(shown))
        {
            frame.Changed = true;
        }
        if (frame.Changed)
        {
            now.CopyTo(shown);
        }
        frame.At += count;
    }

    private static long Bytes(ImDrawList* list) =>
        sizeof(ListHeader) +
        (long)list->CmdBuffer.Size * sizeof(ImDrawCmd) +
        (long)list->VtxBuffer.Size * sizeof(ImDrawVert) +
        (long)list->IdxBuffer.Size * sizeof(ushort);

    private static bool CallsBack(ImDrawList* list)
    {
        for (int i = 0; i < list->CmdBuffer.Size; ++i)
        {
            if (list->CmdBuffer.Data[i].UserCallback is not null)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A texture ImGui keeps (its fonts') waits for the renderer to
    /// make, update or destroy it, which it does as it draws a frame.</summary>
    private static bool TextureWaits(ImDrawData* data)
    {
        if (data->Textures is null)
        {
            return false;
        }
        for (int i = 0; i < data->Textures->Size; ++i)
        {
            if (data->Textures->Data[i].Handle->Status is not (ImTextureStatus.Ok or ImTextureStatus.Destroyed))
            {
                return true;
            }
        }
        return false;
    }
}
