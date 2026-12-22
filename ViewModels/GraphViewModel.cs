using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using CodeMap.Algorithms;
using CodeMap.Helpers;
using CodeMap.Models;

namespace CodeMap.ViewModels;

public sealed class GraphViewModel : INotifyPropertyChanged
{
    private readonly DependencyGraph _graph;
    private readonly Dictionary<string, GraphNodeViewModel> _nodesById;
    private GraphNodeViewModel? _selectedNode;
    private string _searchText = string.Empty;
    private bool _includeClasses = true;
    private bool _includeInterfaces = true;
    private bool _includeStructs = true;
    private bool _includeEnums = true;
    private bool _includeInheritance = true;
    private bool _includeImplementations = true;
    private bool _includeUsages = true;
    private bool _focusOnSelected;
    private bool _suspendFilterRefresh;
    private readonly BreadthFirstSearch _breadthFirstSearch = new();
    private readonly DepthFirstSearch _depthFirstSearch = new();
    private readonly TarjanCycleDetector _cycleDetector = new();
    private readonly HashSet<string> _algorithmHighlightedIds = new(StringComparer.Ordinal);
    private readonly HashSet<(string SourceId, string TargetId)> _algorithmHighlightedEdges = [];
    private string _explorationTitle = "Dependency exploration";
    private string _explorationSummary = "Select a component, then run BFS, DFS, or cycle detection.";

    public GraphViewModel(DependencyGraph graph)
    {
        _graph = graph ?? throw new ArgumentNullException(nameof(graph));
        GraphEdges = new ObservableCollection<DependencyEdge>();
        VisibleNodes = new ObservableCollection<GraphNodeViewModel>();
        DependsOn = new ObservableCollection<RelatedComponentViewModel>();
        DependedOnBy = new ObservableCollection<RelatedComponentViewModel>();
        ResetFiltersCommand = new RelayCommand(ResetFilters);
        FocusSelectionCommand = new RelayCommand(FocusOnSelection, () => SelectedNode is not null);
        ResetViewCommand = new RelayCommand(() => ResetViewRequested?.Invoke(this, EventArgs.Empty));
        BreadthFirstSearchCommand = new RelayCommand(RunBreadthFirstSearch, () => SelectedNode is not null);
        DepthFirstSearchCommand = new RelayCommand(RunDepthFirstSearch, () => SelectedNode is not null);
        DetectCyclesCommand = new RelayCommand(RunCycleDetection);
        ExplorationResults = new ObservableCollection<GraphExplorationResultViewModel>();

        var components = _graph.Nodes.OrderBy(node => node.Namespace, StringComparer.OrdinalIgnoreCase)
            .ThenBy(node => node.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        var columns = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(components.Length)));
        CanvasWidth = Math.Max(820, columns * 220 + 100);
        CanvasHeight = Math.Max(620, (int)Math.Ceiling((double)components.Length / columns) * 112 + 90);
        _nodesById = components.Select((component, index) => new GraphNodeViewModel(
                component,
                40 + (index % columns) * 220,
                35 + (index / columns) * 112,
                SelectNode))
            .ToDictionary(node => node.Id, StringComparer.Ordinal);

        RebuildVisibleGraph();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public event EventHandler? GraphUpdated;

    public event EventHandler? ResetViewRequested;

    public DependencyGraph SourceGraph => _graph;

    public ObservableCollection<GraphNodeViewModel> VisibleNodes { get; }

    public ObservableCollection<DependencyEdge> GraphEdges { get; }

    public ObservableCollection<RelatedComponentViewModel> DependsOn { get; }

    public ObservableCollection<RelatedComponentViewModel> DependedOnBy { get; }

    public RelayCommand ResetFiltersCommand { get; }

    public RelayCommand FocusSelectionCommand { get; }

    public RelayCommand ResetViewCommand { get; }

    public RelayCommand BreadthFirstSearchCommand { get; }

    public RelayCommand DepthFirstSearchCommand { get; }

    public RelayCommand DetectCyclesCommand { get; }

    public ObservableCollection<GraphExplorationResultViewModel> ExplorationResults { get; }

    public string ExplorationTitle
    {
        get => _explorationTitle;
        private set => SetProperty(ref _explorationTitle, value);
    }

    public string ExplorationSummary
    {
        get => _explorationSummary;
        private set => SetProperty(ref _explorationSummary, value);
    }

    public bool HasExplorationResults => ExplorationResults.Count > 0;

    public double CanvasWidth { get; }

    public double CanvasHeight { get; }

    public GraphNodeViewModel? SelectedNode
    {
        get => _selectedNode;
        private set
        {
            if (ReferenceEquals(_selectedNode, value))
            {
                return;
            }

            _selectedNode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(HasNoSelection));
            OnPropertyChanged(nameof(SelectedName));
            OnPropertyChanged(nameof(SelectedKind));
            OnPropertyChanged(nameof(SelectedNamespace));
            OnPropertyChanged(nameof(SelectedSourceLocation));
            OnPropertyChanged(nameof(SelectedIncomingCount));
            OnPropertyChanged(nameof(SelectedOutgoingCount));
            FocusSelectionCommand.NotifyCanExecuteChanged();
            BreadthFirstSearchCommand.NotifyCanExecuteChanged();
            DepthFirstSearchCommand.NotifyCanExecuteChanged();
            RefreshSelectionDetails();
            UpdateHighlights();
        }
    }

    public bool HasSelection => SelectedNode is not null;

    public string SelectedName => SelectedNode?.FullyQualifiedName ?? "Select a graph node";

    public string SelectedKind => SelectedNode?.Kind.ToString() ?? "Component details";

    public string SelectedNamespace => SelectedNode is null || string.IsNullOrWhiteSpace(SelectedNode.Namespace)
        ? "(global namespace)"
        : SelectedNode.Namespace;

    public string SelectedSourceLocation => SelectedNode is null
        ? "Click a node to inspect its relationships."
        : $"{SelectedNode.SourceFile} · line {SelectedNode.LineNumber}";

    public int SelectedIncomingCount => SelectedNode is null ? 0 : _graph.GetIncomingEdges(SelectedNode.Id).Count;

    public int SelectedOutgoingCount => SelectedNode is null ? 0 : _graph.GetOutgoingEdges(SelectedNode.Id).Count;

    public int TotalNodeCount => _graph.Nodes.Count;

    public int TotalEdgeCount => _graph.Edges.Count;

    public int ClassDependencyCount => _graph.Edges.Count(edge =>
        _graph.FindNode(edge.SourceComponentId)?.Kind == ComponentKind.Class &&
        _graph.FindNode(edge.TargetComponentId)?.Kind == ComponentKind.Class);

    public int InterfaceDependencyCount => _graph.Edges.Count(edge =>
        _graph.FindNode(edge.TargetComponentId)?.Kind == ComponentKind.Interface);

    public int InheritanceCount => _graph.Edges.Count(edge => edge.RelationshipType == "Inheritance");

    public int ImplementationCount => _graph.Edges.Count(edge => edge.RelationshipType == "Implementation");

    public string InheritanceImplementationSummary => $"{InheritanceCount} / {ImplementationCount}";

    public int IsolatedNodeCount => _graph.Nodes.Count(node =>
        _graph.GetIncomingEdges(node.Id).Count == 0 && _graph.GetOutgoingEdges(node.Id).Count == 0);

    public bool HasNodes => TotalNodeCount > 0;

    public bool HasVisibleNodes => VisibleNodes.Count > 0;

    public bool HasNoVisibleNodes => !HasVisibleNodes;

    public bool HasNoSelection => !HasSelection;

    public bool IsAlgorithmEdgeHighlighted(DependencyEdge edge) =>
        _algorithmHighlightedEdges.Contains((edge.SourceComponentId, edge.TargetComponentId));

    public string EmptyGraphMessage => !HasNodes
        ? "No source components are available. Analyze a C# project to populate the graph."
        : "No components match the current graph filters.";

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value) && !_suspendFilterRefresh)
            {
                RebuildVisibleGraph();
            }
        }
    }

    public bool IncludeClasses
    {
        get => _includeClasses;
        set => SetFilter(ref _includeClasses, value);
    }

    public bool IncludeInterfaces
    {
        get => _includeInterfaces;
        set => SetFilter(ref _includeInterfaces, value);
    }

    public bool IncludeStructs
    {
        get => _includeStructs;
        set => SetFilter(ref _includeStructs, value);
    }

    public bool IncludeEnums
    {
        get => _includeEnums;
        set => SetFilter(ref _includeEnums, value);
    }

    public bool IncludeInheritance
    {
        get => _includeInheritance;
        set => SetFilter(ref _includeInheritance, value);
    }

    public bool IncludeImplementations
    {
        get => _includeImplementations;
        set => SetFilter(ref _includeImplementations, value);
    }

    public bool IncludeUsages
    {
        get => _includeUsages;
        set => SetFilter(ref _includeUsages, value);
    }

    public bool IsFocusOnSelected
    {
        get => _focusOnSelected;
        private set
        {
            if (SetProperty(ref _focusOnSelected, value))
            {
                OnPropertyChanged(nameof(FocusButtonText));
            }
        }
    }

    public string FocusButtonText => IsFocusOnSelected ? "Show all nodes" : "Focus selected";

    public void HighlightComponents(IReadOnlyCollection<string> componentIds)
    {
        ArgumentNullException.ThrowIfNull(componentIds);
        var ids = componentIds.Where(_nodesById.ContainsKey).Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0)
        {
            return;
        }

        _suspendFilterRefresh = true;
        try
        {
            SearchText = string.Empty;
            IncludeClasses = true;
            IncludeInterfaces = true;
            IncludeStructs = true;
            IncludeEnums = true;
            IncludeInheritance = true;
            IncludeImplementations = true;
            IncludeUsages = true;
            IsFocusOnSelected = false;
        }
        finally
        {
            _suspendFilterRefresh = false;
        }

        RebuildVisibleGraph();
        SelectedNode = _nodesById[ids[0]];
        var selectedIds = ids.ToHashSet(StringComparer.Ordinal);
        SetAlgorithmHighlights(
            selectedIds,
            _graph.Edges.Where(edge => selectedIds.Contains(edge.SourceComponentId) && selectedIds.Contains(edge.TargetComponentId))
                .Select(edge => (edge.SourceComponentId, edge.TargetComponentId)));
        ResetViewCommand.Execute(null);
    }

    private void RunBreadthFirstSearch()
    {
        if (SelectedNode is null)
        {
            return;
        }

        var steps = _breadthFirstSearch.Traverse(_graph, SelectedNode.Id);
        SetTraversalResults(
            "Breadth-first search",
            $"Reached {steps.Count} component(s), visiting dependencies level by level.",
            steps);
    }

    private void RunDepthFirstSearch()
    {
        if (SelectedNode is null)
        {
            return;
        }

        var steps = _depthFirstSearch.Traverse(_graph, SelectedNode.Id);
        SetTraversalResults(
            "Depth-first search",
            $"Visited {steps.Count} reachable component(s), following each dependency branch before backtracking.",
            steps);
    }

    private void RunCycleDetection()
    {
        var cycles = _cycleDetector.FindCycles(_graph);
        ExplorationResults.Clear();
        for (var index = 0; index < cycles.Count; index++)
        {
            var cycle = cycles[index];
            var path = string.Join(" → ", cycle.CyclePath.Select(component => component.FullyQualifiedName));
            ExplorationResults.Add(new GraphExplorationResultViewModel(
                cycle.Components[0],
                $"Cycle {index + 1}: {path}",
                _ => HighlightComponents(cycle.Components.Select(component => component.Id).ToArray())));
        }

        ExplorationTitle = "Circular dependency detection";
        ExplorationSummary = cycles.Count == 0
            ? "No directed cycles were found in the analyzed dependency graph."
            : $"Found {cycles.Count} circular dependency group(s). Select a path to highlight its components and edges.";
        OnPropertyChanged(nameof(HasExplorationResults));

        if (cycles.Count > 0)
        {
            HighlightComponents(cycles[0].Components.Select(component => component.Id).ToArray());
        }
        else
        {
            SetAlgorithmHighlights([], []);
        }
    }

    private void SetTraversalResults(string title, string summary, IReadOnlyList<GraphTraversalStep> steps)
    {
        ExplorationResults.Clear();
        foreach (var (step, index) in steps.Select((step, index) => (step, index + 1)))
        {
            ExplorationResults.Add(new GraphExplorationResultViewModel(
                step.Component,
                $"{index}. Level {step.Level} · {step.Component.Kind}",
                NavigateToResult));
        }

        ExplorationTitle = title;
        ExplorationSummary = summary;
        OnPropertyChanged(nameof(HasExplorationResults));
        SetAlgorithmHighlights(
            steps.Select(step => step.Component.Id),
            steps.Where(step => step.ParentComponentId is not null)
                .Select(step => (step.ParentComponentId!, step.Component.Id)));
    }

    private void NavigateToResult(string componentId) => HighlightComponents([componentId]);

    private void SetAlgorithmHighlights(
        IEnumerable<string> componentIds,
        IEnumerable<(string SourceId, string TargetId)> edgeIds)
    {
        _algorithmHighlightedIds.Clear();
        _algorithmHighlightedIds.UnionWith(componentIds);
        _algorithmHighlightedEdges.Clear();
        _algorithmHighlightedEdges.UnionWith(edgeIds);
        UpdateHighlights();
    }

    private void SetFilter(ref bool field, bool value, [CallerMemberName] string? propertyName = null)
    {
        if (SetProperty(ref field, value, propertyName) && !_suspendFilterRefresh)
        {
            RebuildVisibleGraph();
        }
    }

    private void SelectNode(string componentId)
    {
        if (!_nodesById.TryGetValue(componentId, out var node))
        {
            return;
        }

        SelectedNode = node;
        if (IsFocusOnSelected)
        {
            RebuildVisibleGraph();
        }
    }

    private void FocusOnSelection()
    {
        if (SelectedNode is null)
        {
            return;
        }

        IsFocusOnSelected = !IsFocusOnSelected;
        RebuildVisibleGraph();
    }

    private void ResetFilters()
    {
        _suspendFilterRefresh = true;
        try
        {
            SearchText = string.Empty;
            IncludeClasses = true;
            IncludeInterfaces = true;
            IncludeStructs = true;
            IncludeEnums = true;
            IncludeInheritance = true;
            IncludeImplementations = true;
            IncludeUsages = true;
            IsFocusOnSelected = false;
        }
        finally
        {
            _suspendFilterRefresh = false;
        }

        RebuildVisibleGraph();
        ResetViewCommand.Execute(null);
    }

    private void RebuildVisibleGraph()
    {
        var query = SearchText.Trim();
        var typeFilteredNodes = _graph.Nodes
            .Where(node => IsKindIncluded(node.Kind))
            .ToDictionary(node => node.Id, StringComparer.Ordinal);
        var matchingIds = typeFilteredNodes.Values
            .Where(node => query.Length == 0 || node.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                           node.FullyQualifiedName.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(node => node.Id)
            .ToHashSet(StringComparer.Ordinal);
        var typeFilteredEdges = _graph.Edges.Where(IsRelationshipIncluded)
            .Where(edge => typeFilteredNodes.ContainsKey(edge.SourceComponentId) &&
                           typeFilteredNodes.ContainsKey(edge.TargetComponentId)).ToArray();

        if (query.Length > 0)
        {
            foreach (var edge in typeFilteredEdges.Where(edge => matchingIds.Contains(edge.SourceComponentId) ||
                                                                  matchingIds.Contains(edge.TargetComponentId)))
            {
                matchingIds.Add(edge.SourceComponentId);
                matchingIds.Add(edge.TargetComponentId);
            }
        }

        var includedNodes = typeFilteredNodes.Where(pair => matchingIds.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var includedEdges = typeFilteredEdges
            .Where(edge => includedNodes.ContainsKey(edge.SourceComponentId) && includedNodes.ContainsKey(edge.TargetComponentId))
            .ToArray();

        if (IsFocusOnSelected && SelectedNode is not null)
        {
            var focusedIds = new HashSet<string>(StringComparer.Ordinal) { SelectedNode.Id };
            foreach (var edge in _graph.GetIncomingEdges(SelectedNode.Id).Concat(_graph.GetOutgoingEdges(SelectedNode.Id)))
            {
                if (includedNodes.ContainsKey(edge.SourceComponentId))
                {
                    focusedIds.Add(edge.SourceComponentId);
                }

                if (includedNodes.ContainsKey(edge.TargetComponentId))
                {
                    focusedIds.Add(edge.TargetComponentId);
                }
            }

            includedNodes = includedNodes.Where(pair => focusedIds.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            includedEdges = includedEdges.Where(edge => includedNodes.ContainsKey(edge.SourceComponentId) &&
                                                        includedNodes.ContainsKey(edge.TargetComponentId)).ToArray();
        }

        VisibleNodes.Clear();
        foreach (var node in _nodesById.Values.Where(node => includedNodes.ContainsKey(node.Id)))
        {
            VisibleNodes.Add(node);
        }

        GraphEdges.Clear();
        foreach (var edge in includedEdges)
        {
            GraphEdges.Add(edge);
        }

        OnPropertyChanged(nameof(HasVisibleNodes));
        OnPropertyChanged(nameof(HasNoVisibleNodes));
        OnPropertyChanged(nameof(EmptyGraphMessage));
        UpdateHighlights();
        GraphUpdated?.Invoke(this, EventArgs.Empty);
    }

    private bool IsKindIncluded(ComponentKind kind) => kind switch
    {
        ComponentKind.Class => IncludeClasses,
        ComponentKind.Interface => IncludeInterfaces,
        ComponentKind.Struct => IncludeStructs,
        ComponentKind.Enum => IncludeEnums,
        _ => false
    };

    private bool IsRelationshipIncluded(DependencyEdge edge) => edge.RelationshipType switch
    {
        "Inheritance" => IncludeInheritance,
        "Implementation" => IncludeImplementations,
        _ => IncludeUsages
    };

    private void UpdateHighlights()
    {
        var adjacentIds = new HashSet<string>(StringComparer.Ordinal);
        if (SelectedNode is not null)
        {
            foreach (var edge in _graph.GetIncomingEdges(SelectedNode.Id).Concat(_graph.GetOutgoingEdges(SelectedNode.Id)))
            {
                adjacentIds.Add(edge.SourceComponentId);
                adjacentIds.Add(edge.TargetComponentId);
            }
        }

        var incomingIds = SelectedNode is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : _graph.GetIncomingEdges(SelectedNode.Id).Select(edge => edge.SourceComponentId).ToHashSet(StringComparer.Ordinal);
        var outgoingIds = SelectedNode is null
            ? new HashSet<string>(StringComparer.Ordinal)
            : _graph.GetOutgoingEdges(SelectedNode.Id).Select(edge => edge.TargetComponentId).ToHashSet(StringComparer.Ordinal);

        foreach (var node in _nodesById.Values)
        {
            node.IsSelected = node.Id == SelectedNode?.Id;
            node.IsIncomingHighlighted = incomingIds.Contains(node.Id);
            node.IsOutgoingHighlighted = outgoingIds.Contains(node.Id);
            node.IsAlgorithmHighlighted = _algorithmHighlightedIds.Contains(node.Id);
            node.IsHighlighted = SelectedNode is not null && adjacentIds.Contains(node.Id) && node.Id != SelectedNode.Id;
        }

        OnPropertyChanged(nameof(SelectedIncomingCount));
        OnPropertyChanged(nameof(SelectedOutgoingCount));
        GraphUpdated?.Invoke(this, EventArgs.Empty);
    }

    private void RefreshSelectionDetails()
    {
        DependsOn.Clear();
        DependedOnBy.Clear();
        if (SelectedNode is null)
        {
            return;
        }

        foreach (var group in _graph.GetOutgoingEdges(SelectedNode.Id).GroupBy(edge => edge.TargetComponentId))
        {
            var target = _graph.FindNode(group.Key);
            if (target is not null)
            {
                var relationshipTypes = string.Join(", ", group.Select(edge => edge.RelationshipType).Distinct());
                DependsOn.Add(new RelatedComponentViewModel(target, relationshipTypes, SelectNode));
            }
        }

        foreach (var group in _graph.GetIncomingEdges(SelectedNode.Id).GroupBy(edge => edge.SourceComponentId))
        {
            var source = _graph.FindNode(group.Key);
            if (source is not null)
            {
                var relationshipTypes = string.Join(", ", group.Select(edge => edge.RelationshipType).Distinct());
                DependedOnBy.Add(new RelatedComponentViewModel(source, relationshipTypes, SelectNode));
            }
        }
    }

    private bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
