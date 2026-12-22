namespace CodeMap.Models;

public sealed class DependencyGraph
{
    private readonly Dictionary<string, CodeComponent> _nodes = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Source, string Target, string Relationship), DependencyEdge> _edges = new();

    public IReadOnlyCollection<CodeComponent> Nodes => _nodes.Values;

    public IReadOnlyCollection<DependencyEdge> Edges => _edges.Values;

    public bool AddNode(CodeComponent component)
    {
        ArgumentNullException.ThrowIfNull(component);
        return _nodes.TryAdd(component.Id, component);
    }

    public bool AddEdge(DependencyEdge edge)
    {
        ArgumentNullException.ThrowIfNull(edge);
        if (!_nodes.ContainsKey(edge.SourceComponentId))
        {
            throw new ArgumentException($"Source node '{edge.SourceComponentId}' is not in the graph.", nameof(edge));
        }

        if (!_nodes.ContainsKey(edge.TargetComponentId))
        {
            throw new ArgumentException($"Target node '{edge.TargetComponentId}' is not in the graph.", nameof(edge));
        }

        var key = (edge.SourceComponentId, edge.TargetComponentId, edge.RelationshipType);
        if (_edges.TryGetValue(key, out var existing))
        {
            if (!existing.IsSemanticallyResolved && edge.IsSemanticallyResolved)
            {
                _edges[key] = edge;
            }

            return false;
        }

        _edges.Add(key, edge);
        return true;
    }

    public bool RemoveNode(string componentId)
    {
        if (!_nodes.Remove(componentId))
        {
            return false;
        }

        foreach (var key in _edges.Keys
                     .Where(key => key.Source == componentId || key.Target == componentId)
                     .ToArray())
        {
            _edges.Remove(key);
        }

        return true;
    }

    public CodeComponent? FindNode(string componentId) => _nodes.GetValueOrDefault(componentId);

    public IReadOnlyList<DependencyEdge> GetIncomingEdges(string componentId) =>
        _edges.Values.Where(edge => edge.TargetComponentId == componentId).ToArray();

    public IReadOnlyList<DependencyEdge> GetOutgoingEdges(string componentId) =>
        _edges.Values.Where(edge => edge.SourceComponentId == componentId).ToArray();

    public IReadOnlyList<CodeComponent> GetNeighbors(string componentId) =>
        _edges.Values
            .Where(edge => edge.SourceComponentId == componentId || edge.TargetComponentId == componentId)
            .Select(edge => edge.SourceComponentId == componentId ? edge.TargetComponentId : edge.SourceComponentId)
            .Distinct(StringComparer.Ordinal)
            .Select(id => _nodes[id])
            .ToArray();
}
