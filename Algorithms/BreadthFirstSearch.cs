using CodeMap.Models;

namespace CodeMap.Algorithms;

public sealed class BreadthFirstSearch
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
        var queue = new Queue<GraphTraversalStep>();
        var results = new List<GraphTraversalStep>();
        queue.Enqueue(new GraphTraversalStep(start, 0, null));

        while (queue.TryDequeue(out var current))
        {
            results.Add(current);
            foreach (var edge in graph.GetOutgoingEdges(current.Component.Id)
                         .OrderBy(edge => edge.TargetComponentId, StringComparer.Ordinal))
            {
                if (!visited.Add(edge.TargetComponentId))
                {
                    continue;
                }

                var target = graph.FindNode(edge.TargetComponentId);
                if (target is not null)
                {
                    queue.Enqueue(new GraphTraversalStep(target, current.Level + 1, current.Component.Id));
                }
            }
        }

        return results;
    }
}
