using CodeMap.Models;

namespace CodeMap.Algorithms;

public sealed class TarjanCycleDetector
{
    public IReadOnlyList<DependencyCycle> FindCycles(DependencyGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);

        var nodes = graph.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        var adjacency = nodes.Keys.ToDictionary(
            id => id,
            id => graph.GetOutgoingEdges(id)
                .Select(edge => edge.TargetComponentId)
                .Where(nodes.ContainsKey)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(target => target, StringComparer.Ordinal)
                .ToArray(),
            StringComparer.Ordinal);
        var nextIndex = 0;
        var indices = new Dictionary<string, int>(StringComparer.Ordinal);
        var lowLinks = new Dictionary<string, int>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        var onStack = new HashSet<string>(StringComparer.Ordinal);
        var cycles = new List<DependencyCycle>();

        foreach (var nodeId in nodes.Keys.OrderBy(id => id, StringComparer.Ordinal))
        {
            if (!indices.ContainsKey(nodeId))
            {
                Visit(nodeId);
            }
        }

        return cycles
            .OrderBy(cycle => cycle.Components[0].FullyQualifiedName, StringComparer.Ordinal)
            .ThenBy(cycle => cycle.Components[0].Id, StringComparer.Ordinal)
            .ToArray();

        void Visit(string nodeId)
        {
            indices[nodeId] = nextIndex;
            lowLinks[nodeId] = nextIndex;
            nextIndex++;
            stack.Push(nodeId);
            onStack.Add(nodeId);

            foreach (var targetId in adjacency[nodeId])
            {
                if (!indices.ContainsKey(targetId))
                {
                    Visit(targetId);
                    lowLinks[nodeId] = Math.Min(lowLinks[nodeId], lowLinks[targetId]);
                }
                else if (onStack.Contains(targetId))
                {
                    lowLinks[nodeId] = Math.Min(lowLinks[nodeId], indices[targetId]);
                }
            }

            if (lowLinks[nodeId] != indices[nodeId])
            {
                return;
            }

            var memberIds = new List<string>();
            string memberId;
            do
            {
                memberId = stack.Pop();
                onStack.Remove(memberId);
                memberIds.Add(memberId);
            } while (!string.Equals(memberId, nodeId, StringComparison.Ordinal));

            var isSelfLoop = memberIds.Count == 1 && adjacency[memberIds[0]].Contains(memberIds[0], StringComparer.Ordinal);
            if (memberIds.Count == 1 && !isSelfLoop)
            {
                return;
            }

            var orderedMembers = memberIds
                .Select(id => nodes[id])
                .OrderBy(component => component.FullyQualifiedName, StringComparer.Ordinal)
                .ThenBy(component => component.Id, StringComparer.Ordinal)
                .ToArray();
            var memberSet = memberIds.ToHashSet(StringComparer.Ordinal);
            var cyclePath = FindCyclePath(orderedMembers[0].Id, memberSet, adjacency)
                .Select(id => nodes[id])
                .ToArray();
            cycles.Add(new DependencyCycle(orderedMembers, cyclePath));
        }
    }

    private static IReadOnlyList<string> FindCyclePath(
        string startId,
        IReadOnlySet<string> memberIds,
        IReadOnlyDictionary<string, string[]> adjacency)
    {
        if (adjacency[startId].Contains(startId, StringComparer.Ordinal))
        {
            return [startId, startId];
        }

        var firstStep = adjacency[startId].FirstOrDefault(memberIds.Contains);
        if (firstStep is null)
        {
            throw new InvalidOperationException("A strongly connected component did not yield a directed cycle path.");
        }

        var previous = new Dictionary<string, string?>(StringComparer.Ordinal) { [firstStep] = null };
        var queue = new Queue<string>();
        queue.Enqueue(firstStep);
        while (queue.TryDequeue(out var currentId))
        {
            foreach (var targetId in adjacency[currentId].Where(memberIds.Contains))
            {
                if (string.Equals(targetId, startId, StringComparison.Ordinal))
                {
                    var route = new List<string>();
                    string? routeId = currentId;
                    while (routeId is not null)
                    {
                        route.Add(routeId);
                        routeId = previous[routeId];
                    }

                    route.Reverse();
                    route.Insert(0, startId);
                    route.Add(startId);
                    return route;
                }

                if (previous.TryAdd(targetId, currentId))
                {
                    queue.Enqueue(targetId);
                }
            }
        }

        throw new InvalidOperationException("A strongly connected component did not yield a directed cycle path.");
    }
}
