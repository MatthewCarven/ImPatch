using System.Numerics;
using Hexa.NET.ImGui;

namespace ImPatch.Tests;

/// <summary>
/// README.md's "A frame" runs as written: two nodes, a link between them and
/// the minimap, with the queries after <see cref="NodeEditor.EndNodeEditor"/>
/// (plan step W10). If this test has to change, change the README with it.
/// </summary>
[Collection(ImGuiContextCollection.Name)]
public sealed class ReadmeExampleTests
{
    private sealed record LinkRecord(int Id, int From, int To);

    [Fact]
    public void TheReadmesFrameRuns()
    {
        var imgui = HeadlessImGui.Create(new Vector2(800, 600));
        try
        {
            var links = new List<LinkRecord> { new(5, 2, 4) };
            int nextId = 6;
            NodeEditor.CreateContext();
            NodeEditor.SetNodeGridSpacePos(3, new Vector2(200, 40));
            for (int frame = 0; frame < 3; frame++)
            {
                ImGui.NewFrame();
                ImGui.SetNextWindowPos(Vector2.Zero);
                ImGui.SetNextWindowSize(new Vector2(800, 600));
                ImGui.Begin("canvas");

                // ----- README.md, "A frame", from here
                NodeEditor.BeginNodeEditor();

                NodeEditor.BeginNode(1);
                NodeEditor.BeginNodeTitleBar();
                ImGui.TextUnformatted("Oscillator");
                NodeEditor.EndNodeTitleBar();
                NodeEditor.BeginOutputAttribute(2);
                ImGui.TextUnformatted("out");
                NodeEditor.EndOutputAttribute();
                NodeEditor.EndNode();

                NodeEditor.BeginNode(3);
                NodeEditor.BeginNodeTitleBar();
                ImGui.TextUnformatted("Filter");
                NodeEditor.EndNodeTitleBar();
                NodeEditor.BeginInputAttribute(4);
                ImGui.TextUnformatted("in");
                NodeEditor.EndInputAttribute();
                NodeEditor.EndNode();

                foreach (var link in links)
                    NodeEditor.Link(link.Id, link.From, link.To);

                NodeEditor.MiniMap();
                NodeEditor.EndNodeEditor();

                if (NodeEditor.IsLinkCreated(out int from, out int to))
                    links.Add(new(nextId++, from, to));
                if (NodeEditor.IsLinkDestroyed(out int id))
                    links.RemoveAll(l => l.Id == id);
                // ----- to here

                ImGui.End();
                ImGui.Render();
            }

            Assert.Equal([new LinkRecord(5, 2, 4)], links);
            Assert.True(NodeEditor.GetNodeDimensions(1).X > 0);
            Assert.True(NodeEditor.GetNodeDimensions(3).X > 0);
            Assert.True(ImGui.GetDrawData().TotalVtxCount > 0);
        }
        finally
        {
            // README.md: "At exit".
            NodeEditor.DestroyContext();
            NodeEditor.SetCurrentContext(null);
            ImGui.DestroyContext(imgui);
        }
    }
}
