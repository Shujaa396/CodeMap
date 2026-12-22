using CodeMap.Models;

namespace CodeMap.Algorithms;

public sealed class DepthFirstSearch
{
    public IReadOnlyList<GraphTraversalStep> Traverse(DependencyGraph graph, string startingComponentId)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(startingComponentId);

        var start = graph.FindNode(startingComponentId);
        if (start is null)
        {
            return [];
        }

        var visited = new HashSet<string>(StringComparer.Ordinal) { start.Id };
        var results = new List<GraphTraversalStep> { new(start, 0, null) };
        var stack = new Stack<TraversalFrame>();
        stack.Push(CreateFrame(start.Id, 0, graph));

        while (stack.Count > 0)
        {
            var frame = stack.Pop();
            if (frame.NextNeighborIndex >= frame.NeighborIds.Length)
            {
                continue;
            }

            var neighborId = frame.NeighborIds[frame.NextNeighborIndex];
            stack.Push(frame with { NextNeighborIndex = frame.NextNeighborIndex + 1 });
            if (!visited.Add(neighborId))
            {
                continue;
            }

            var neighbor = graph.FindNode(neighborId);
            if (neighbor is null)
            {
                continue;
            }

            var level = frame.Level + 1;
            results.Add(new GraphTraversalStep(neighbor, level, frame.ComponentId));
            stack.Push(CreateFrame(neighborId, level, graph));
        }

        return results;
    }

    private static TraversalFrame CreateFrame(string componentId, int level, DependencyGraph graph) => new(
        componentId,
        level,
        graph.GetOutgoingEdges(componentId)
            .Select(edge => edge.TargetComponentId)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToArray(),
        0);

    private sealed record TraversalFrame(string ComponentId, int Level, string[] NeighborIds, int NextNeighborIndex);
}
