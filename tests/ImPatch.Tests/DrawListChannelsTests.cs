using System.Numerics;
using CSharpSynthRack.Nodes;
using CSharpSynthRack.Tests.App;
using Hexa.NET.ImGui;

namespace CSharpSynthRack.Tests.Nodes;

/// <summary>
/// imnodes' two edits to ImGui's draw-list splitter, ported to C# (plan step
/// N1.1's check that the route works): adding channels to an open split, and
/// swapping two channels, which is how imnodes draws nodes in depth order.
/// Each test draws a real frame in a headless ImGui context and reads the
/// merged draw list.
/// </summary>
[Collection(ImGuiContextCollection.Name)]
public class DrawListChannelsTests
{
    private const uint Red = 0xFF0000FF;
    private const uint Green = 0xFF00FF00;

    /// <summary>Runs <paramref name="frame"/> inside a window, for
    /// <paramref name="frames"/> frames, with the window's draw list.</summary>
    private static void InFrames(int frames, Action<ImDrawListPtr, int> frame)
    {
        var context = HeadlessImGui.Create(new Vector2(640, 480));
        try
        {
            for (int i = 0; i < frames; i++)
            {
                ImGui.NewFrame();
                ImGui.SetNextWindowPos(new Vector2(10, 10));
                ImGui.SetNextWindowSize(new Vector2(300, 200));
                ImGui.Begin("canvas");
                frame(ImGui.GetWindowDrawList(), i);
                ImGui.End();
                ImGui.Render();
            }
        }
        finally
        {
            ImGui.DestroyContext(context);
        }
    }

    /// <summary>Where in the merged index buffer a colour's first vertex is
    /// drawn, or -1.</summary>
    private static int FirstDrawn(ImDrawListPtr drawList, uint colour)
    {
        var indices = drawList.IdxBuffer;
        var vertices = drawList.VtxBuffer;
        for (int i = 0; i < indices.Size; i++)
        {
            if (vertices[indices[i]].Col == colour)
                return i;
        }
        return -1;
    }

    [Fact]
    public void GrowingSplitsThenAddsChannelsAfterTheOpenOnes() => InFrames(1, (drawList, _) =>
    {
        Assert.Equal(1, DrawListChannels.Count(drawList));
        DrawListChannels.Grow(drawList, 2);
        Assert.Equal((3, 0), (DrawListChannels.Count(drawList), DrawListChannels.Current(drawList)));

        DrawListChannels.Grow(drawList, 2);
        DrawListChannels.Grow(drawList, 1);
        Assert.Equal((6, 0), (DrawListChannels.Count(drawList), DrawListChannels.Current(drawList)));

        // Each new channel starts with one command clipped as the draw list is.
        var clips = drawList.ClipRectStack;
        Vector4 clip = clips[clips.Size - 1];
        for (int channel = 3; channel < 6; channel++)
        {
            Assert.Equal(1, DrawListChannels.CommandCount(drawList, channel));
            Assert.Equal(clip, DrawListChannels.FirstClipRect(drawList, channel));
        }
        drawList.ChannelsMerge();
        Assert.Equal(1, DrawListChannels.Count(drawList));
    });

    [Fact]
    public void ChannelsMergeInOrder() => InFrames(1, (drawList, _) =>
    {
        DrawListChannels.Grow(drawList, 2);
        drawList.ChannelsSetCurrent(1);
        drawList.AddRectFilled(new Vector2(20, 20), new Vector2(40, 40), Red);
        drawList.ChannelsSetCurrent(2);
        drawList.AddRectFilled(new Vector2(30, 30), new Vector2(50, 50), Green);
        drawList.ChannelsMerge();
        Assert.True(FirstDrawn(drawList, Red) < FirstDrawn(drawList, Green));
    });

    /// <summary>A swap reorders what merges, and the current channel moves
    /// with the content being drawn, whichever side of the swap it is on:
    /// drawing after the swap lands beside the content drawn before it.</summary>
    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public void ASwapReordersTheChannelsAndKeepsTheCurrentOne(int lhs, int rhs) => InFrames(1, (drawList, _) =>
    {
        const uint Blue = 0xFFFF0000;
        DrawListChannels.Grow(drawList, 2);
        drawList.ChannelsSetCurrent(1);
        drawList.AddRectFilled(new Vector2(20, 20), new Vector2(40, 40), Red);
        drawList.ChannelsSetCurrent(2);
        drawList.AddRectFilled(new Vector2(30, 30), new Vector2(50, 50), Green);

        DrawListChannels.Swap(drawList, lhs, rhs);
        Assert.Equal(1, DrawListChannels.Current(drawList));
        drawList.AddRectFilled(new Vector2(60, 60), new Vector2(70, 70), Blue);
        drawList.ChannelsMerge();

        int green = FirstDrawn(drawList, Green), blue = FirstDrawn(drawList, Blue), red = FirstDrawn(drawList, Red);
        Assert.True(green >= 0 && blue >= 0 && red >= 0);
        Assert.True(green < blue && blue < red, $"green {green}, blue {blue}, red {red}");
    });

    /// <summary>On a later frame the splitter's old channels are reused:
    /// growing into them empties them, and growing past them makes new
    /// ones.</summary>
    [Fact]
    public void ALaterFrameReusesTheChannelsEmpty() => InFrames(2, (drawList, frame) =>
    {
        DrawListChannels.Grow(drawList, 2);
        DrawListChannels.Grow(drawList, 2);
        if (frame == 0)
        {
            drawList.ChannelsSetCurrent(3);
            drawList.AddRectFilled(new Vector2(20, 20), new Vector2(40, 40), Red);
            drawList.ChannelsSetCurrent(4);
            drawList.AddRectFilled(new Vector2(20, 20), new Vector2(40, 40), Green);
            drawList.ChannelsSetCurrent(0);
            Assert.Equal(6, DrawListChannels.IndexCount(drawList, 3));
        }
        else
        {
            Assert.Equal((1, 0), (DrawListChannels.CommandCount(drawList, 3), DrawListChannels.IndexCount(drawList, 3)));
            Assert.Equal((1, 0), (DrawListChannels.CommandCount(drawList, 4), DrawListChannels.IndexCount(drawList, 4)));
            DrawListChannels.Grow(drawList, 3);
            Assert.Equal(8, DrawListChannels.Count(drawList));
            Assert.Equal((1, 0), (DrawListChannels.CommandCount(drawList, 7), DrawListChannels.IndexCount(drawList, 7)));
        }
        drawList.ChannelsMerge();
    });
}
