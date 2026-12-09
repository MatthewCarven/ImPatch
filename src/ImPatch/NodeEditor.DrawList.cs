// Ported from imnodes (commit b2ec254): the draw list helpers that give each
// node its own draw channels and sort them by depth, imnodes.cpp "[SECTION]
// draw list helper". imnodes is MIT-licensed, Copyright (c) 2019 Johann
// Muszynski: see LICENSE-imnodes.md beside this file.

using Hexa.NET.ImGui;

namespace CSharpSynthRack.Nodes;

public static partial class NodeEditor
{
    private static void DrawListSet(ImDrawListPtr windowDrawList)
    {
        NodesContext g = G;
        g.CanvasDrawList = windowDrawList;
        g.NodeIdxToSubmissionIdx.Clear();
        g.NodeIdxSubmissionOrder.Clear();
    }

    // The draw list channels are structured as follows. First we have our base channel, the canvas grid
    // on which we render the grid lines in BeginNodeEditor(). The base channel is the reason
    // draw_list_submission_idx_to_background_channel_idx offsets the index by one. Each BeginNode()
    // call appends two new draw channels, for the node background and foreground. The node foreground
    // is the channel into which the node's ImGui content is rendered. Finally, in EndNodeEditor() we
    // append one last draw channel for rendering the selection box and the incomplete link on top of
    // everything else.
    //
    // +----------+----------+----------+----------+----------+----------+
    // |          |          |          |          |          |          |
    // |canvas    |node      |node      |...       |...       |click     |
    // |grid      |background|foreground|          |          |interaction
    // |          |          |          |          |          |          |
    // +----------+----------+----------+----------+----------+----------+
    //            |                     |
    //            |   submission idx    |
    //            |                     |
    //            -----------------------

    private static void DrawListAddNode(int nodeIdx)
    {
        NodesContext g = G;
        g.NodeIdxToSubmissionIdx[nodeIdx] = g.NodeIdxSubmissionOrder.Count;
        g.NodeIdxSubmissionOrder.Add(nodeIdx);
        DrawListChannels.Grow(g.CanvasDrawList, 2);
    }

    private static void DrawListAppendClickInteractionChannel()
    {
        // NOTE: don't use this function outside of EndNodeEditor. Using this before all nodes have been
        // added will screw up the node draw order.
        DrawListChannels.Grow(G.CanvasDrawList, 1);
    }

    internal static int DrawListSubmissionIdxToBackgroundChannelIdx(int submissionIdx)
    {
        // NOTE: the first channel is the canvas background, i.e. the grid
        return 1 + 2 * submissionIdx;
    }

    internal static int DrawListSubmissionIdxToForegroundChannelIdx(int submissionIdx) =>
        DrawListSubmissionIdxToBackgroundChannelIdx(submissionIdx) + 1;

    private static void DrawListActivateClickInteractionChannel()
    {
        ImDrawListPtr drawList = G.CanvasDrawList;
        DrawListChannels.SetCurrent(drawList, DrawListChannels.Count(drawList) - 1);
    }

    private static void DrawListActivateCurrentNodeForeground()
    {
        NodesContext g = G;
        int foregroundChannelIdx = DrawListSubmissionIdxToForegroundChannelIdx(g.NodeIdxSubmissionOrder.Count - 1);
        DrawListChannels.SetCurrent(g.CanvasDrawList, foregroundChannelIdx);
    }

    private static void DrawListActivateNodeBackground(int nodeIdx)
    {
        NodesContext g = G;
        int submissionIdx = g.NodeIdxToSubmissionIdx.TryGetValue(nodeIdx, out int found) ? found : -1;
        // There is a discrepancy in the submitted node count and the rendered node count! Did you call
        // one of the following functions
        // * EditorContextMoveToNode
        // * SetNodeScreenSpacePos
        // * SetNodeGridSpacePos
        // * SetNodeDraggable
        // after the BeginNode/EndNode function calls?
        Check.Assert(submissionIdx != -1, "a node in use was not submitted this frame (was it positioned after EndNode?)");
        int backgroundChannelIdx = DrawListSubmissionIdxToBackgroundChannelIdx(submissionIdx);
        DrawListChannels.SetCurrent(g.CanvasDrawList, backgroundChannelIdx);
    }

    private static void DrawListSwapSubmissionIndices(int lhsIdx, int rhsIdx)
    {
        Check.Assert(lhsIdx != rhsIdx, "swapping a submission with itself");

        int lhsForegroundChannelIdx = DrawListSubmissionIdxToForegroundChannelIdx(lhsIdx);
        int lhsBackgroundChannelIdx = DrawListSubmissionIdxToBackgroundChannelIdx(lhsIdx);
        int rhsForegroundChannelIdx = DrawListSubmissionIdxToForegroundChannelIdx(rhsIdx);
        int rhsBackgroundChannelIdx = DrawListSubmissionIdxToBackgroundChannelIdx(rhsIdx);

        ImDrawListPtr drawList = G.CanvasDrawList;
        DrawListChannels.Swap(drawList, lhsBackgroundChannelIdx, rhsBackgroundChannelIdx);
        DrawListChannels.Swap(drawList, lhsForegroundChannelIdx, rhsForegroundChannelIdx);
    }

    /// <summary>Moves each node's two channels to its place in the depth
    /// order, bottom first, so the merged draw list stacks the nodes in that
    /// order whatever order they were submitted in.</summary>
    private static void DrawListSortChannelsByDepth(List<int> nodeIdxDepthOrder)
    {
        NodesContext g = G;
        if (g.NodeIdxToSubmissionIdx.Count < 2)
        {
            return;
        }

        Check.Assert(nodeIdxDepthOrder.Count == g.NodeIdxSubmissionOrder.Count,
            "the depth order and the submitted nodes differ (a node was positioned but not submitted?)");

        int startIdx = nodeIdxDepthOrder.Count - 1;

        while (nodeIdxDepthOrder[startIdx] == g.NodeIdxSubmissionOrder[startIdx])
        {
            if (--startIdx == 0)
            {
                // early out if submission order and depth order are the same
                return;
            }
        }

        // TODO: this is an O(N^2) algorithm. It might be worthwhile revisiting this to see if the time
        // complexity can be reduced.

        List<int> submissionOrder = g.NodeIdxSubmissionOrder;
        for (int depthIdx = startIdx; depthIdx > 0; --depthIdx)
        {
            int nodeIdx = nodeIdxDepthOrder[depthIdx];

            // Find the current index of the node_idx in the submission order array
            int submissionIdx = -1;
            for (int i = 0; i < submissionOrder.Count; ++i)
            {
                if (submissionOrder[i] == nodeIdx)
                {
                    submissionIdx = i;
                    break;
                }
            }
            Check.Assert(submissionIdx >= 0, "a node in the depth order was not submitted");

            if (submissionIdx == depthIdx)
            {
                continue;
            }

            for (int j = submissionIdx; j < depthIdx; ++j)
            {
                DrawListSwapSubmissionIndices(j, j + 1);
                (submissionOrder[j], submissionOrder[j + 1]) = (submissionOrder[j + 1], submissionOrder[j]);
            }
        }
    }
}
