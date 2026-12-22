using System.Collections.ObjectModel;
using CodeMap.Algorithms;
using CodeMap.Models;

namespace CodeMap.ViewModels;

public sealed class ArchitectureAnalysisViewModel
{
    private const int RankingLimit = 5;

    public ArchitectureAnalysisViewModel(DependencyGraph graph, Action<IReadOnlyCollection<string>> navigateToGraph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(navigateToGraph);

        CycleFindings = new ObservableCollection<ArchitectureFindingViewModel>();
        HighestIncoming = new ObservableCollection<ArchitectureFindingViewModel>();
        HighestOutgoing = new ObservableCollection<ArchitectureFindingViewModel>();
        IsolatedComponents = new ObservableCollection<ArchitectureFindingViewModel>();

        var nodesById = graph.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        var cycles = new TarjanCycleDetector().FindCycles(graph);
        foreach (var (cycle, index) in cycles.Select((cycle, index) => (cycle, index + 1)))
        {
            var path = string.Join(" → ", cycle.CyclePath.Select(component => component.FullyQualifiedName));
            CycleFindings.Add(new ArchitectureFindingViewModel(
                $"Circular group {index} · {cycle.Components.Count} components",
                $"Directed cycle path: {path}. A change in one component can propagate through this dependency loop.",
                string.Join(", ", cycle.Components.Select(component => component.FullyQualifiedName)),
                cycle.Components.Select(component => component.Id).ToArray(),
                navigateToGraph,
                cycle.CyclePath.Select(component => component.Id).ToArray()));
        }

        foreach (var node in graph.Nodes
                     .Select(component => (Component: component, Count: graph.GetIncomingEdges(component.Id)
                         .Select(edge => edge.SourceComponentId).Distinct(StringComparer.Ordinal).Count()))
                     .Where(item => item.Count > 0)
                     .OrderByDescending(item => item.Count)
                     .ThenBy(item => item.Component.FullyQualifiedName, StringComparer.Ordinal)
                     .Take(RankingLimit))
        {
            HighestIncoming.Add(CreateFinding(
                node.Component,
                $"{node.Count} distinct components depend on this component. Changes here may affect multiple callers.",
                node.Count,
                navigateToGraph));
        }

        foreach (var node in graph.Nodes
                     .Select(component => (Component: component, Count: graph.GetOutgoingEdges(component.Id)
                         .Select(edge => edge.TargetComponentId).Distinct(StringComparer.Ordinal).Count()))
                     .Where(item => item.Count > 0)
                     .OrderByDescending(item => item.Count)
                     .ThenBy(item => item.Component.FullyQualifiedName, StringComparer.Ordinal)
                     .Take(RankingLimit))
        {
            HighestOutgoing.Add(CreateFinding(
                node.Component,
                $"This component depends on {node.Count} distinct components, indicating comparatively broad coupling.",
                node.Count,
                navigateToGraph));
        }

        foreach (var component in graph.Nodes
                     .Where(node => graph.GetIncomingEdges(node.Id).Count == 0 && graph.GetOutgoingEdges(node.Id).Count == 0)
                     .OrderBy(node => node.FullyQualifiedName, StringComparer.Ordinal))
        {
            IsolatedComponents.Add(new ArchitectureFindingViewModel(
                component.FullyQualifiedName,
                "No incoming or outgoing dependency was discovered in the analyzed source. This may be intentional or indicate code not connected through statically visible references.",
                component.SourceFile,
                [component.Id],
                navigateToGraph));
        }

        NodeCount = nodesById.Count;
        EdgeCount = graph.Edges.Count;
        UniqueDependencyCount = graph.Edges
            .Where(edge => edge.SourceComponentId != edge.TargetComponentId)
            .Select(edge => (edge.SourceComponentId, edge.TargetComponentId))
            .Distinct()
            .Count();
        CycleGroupCount = cycles.Count;
        IsolatedCount = IsolatedComponents.Count;
        DependencyDensity = NodeCount < 2 ? 0 : (double)UniqueDependencyCount / (NodeCount * (NodeCount - 1));
        DensitySummary = NodeCount < 2
            ? "Density is undefined for fewer than two components; shown as 0%."
            : $"{DependencyDensity:P1} of possible directed component pairs have a dependency edge (relationship types are counted once per pair).";
    }

    public ObservableCollection<ArchitectureFindingViewModel> CycleFindings { get; }

    public ObservableCollection<ArchitectureFindingViewModel> HighestIncoming { get; }

    public ObservableCollection<ArchitectureFindingViewModel> HighestOutgoing { get; }

    public ObservableCollection<ArchitectureFindingViewModel> IsolatedComponents { get; }

    public int NodeCount { get; }

    public int EdgeCount { get; }

    public int UniqueDependencyCount { get; }

    public int CycleGroupCount { get; }

    public int IsolatedCount { get; }

    public double DependencyDensity { get; }

    public string DensitySummary { get; }

    public bool HasCycles => CycleFindings.Count > 0;

    public bool HasNoCycles => !HasCycles;

    public bool HasHighestIncoming => HighestIncoming.Count > 0;

    public bool HasHighestOutgoing => HighestOutgoing.Count > 0;

    public bool HasIsolatedComponents => IsolatedComponents.Count > 0;

    private static ArchitectureFindingViewModel CreateFinding(
        CodeComponent component,
        string explanation,
        int count,
        Action<IReadOnlyCollection<string>> navigateToGraph) => new(
        $"{component.FullyQualifiedName} · {count} distinct component(s)",
        explanation,
        component.SourceFile,
        [component.Id],
        navigateToGraph);
}
