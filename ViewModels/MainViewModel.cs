using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using CodeMap.Data;
using CodeMap.Helpers;
using CodeMap.Models;
using CodeMap.Services;

namespace CodeMap.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly ProjectImporterService _projectImporter;
    private readonly CodeAnalyzerService _codeAnalyzer;
    private readonly DependencyAnalyzerService _dependencyAnalyzer;
    private readonly DatabaseService _database;
    private readonly ReportExportService _reportExporter;
    private readonly UserDialogService _userDialogs;
    private NavigationItem? _selectedNavigation;
    private ProjectImportResult? _importedProject;
    private ProjectAnalysis? _currentAnalysis;
    private GraphViewModel? _graphViewModel;
    private ArchitectureAnalysisViewModel? _architectureAnalysisViewModel;
    private CancellationTokenSource? _operationCancellation;
    private string _statusMessage = "Ready · No project loaded";
    private string? _errorMessage;
    private string _progressMessage = string.Empty;
    private double _progressPercent;
    private bool _isBusy;
    private string _searchText = string.Empty;
    private string _selectedComponentFilter = "All";
    private string _historyStatusMessage = "Loading saved project history...";

    public MainViewModel()
        : this(new ProjectImporterService(), new CodeAnalyzerService(), new DependencyAnalyzerService(), new DatabaseService(), new ReportExportService(), new UserDialogService())
    {
    }

    public MainViewModel(ProjectImporterService projectImporter, CodeAnalyzerService codeAnalyzer)
        : this(projectImporter, codeAnalyzer, new DependencyAnalyzerService(), new DatabaseService(), new ReportExportService(), new UserDialogService())
    {
    }

    public MainViewModel(
        ProjectImporterService projectImporter,
        CodeAnalyzerService codeAnalyzer,
        DependencyAnalyzerService dependencyAnalyzer)
        : this(projectImporter, codeAnalyzer, dependencyAnalyzer, new DatabaseService(), new ReportExportService(), new UserDialogService())
    {
    }

    public MainViewModel(
        ProjectImporterService projectImporter,
        CodeAnalyzerService codeAnalyzer,
        DependencyAnalyzerService dependencyAnalyzer,
        DatabaseService database,
        ReportExportService reportExporter,
        UserDialogService userDialogs)
    {
        _projectImporter = projectImporter ?? throw new ArgumentNullException(nameof(projectImporter));
        _codeAnalyzer = codeAnalyzer ?? throw new ArgumentNullException(nameof(codeAnalyzer));
        _dependencyAnalyzer = dependencyAnalyzer ?? throw new ArgumentNullException(nameof(dependencyAnalyzer));
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _reportExporter = reportExporter ?? throw new ArgumentNullException(nameof(reportExporter));
        _userDialogs = userDialogs ?? throw new ArgumentNullException(nameof(userDialogs));

        NavigationItems = new ObservableCollection<NavigationItem>
        {
            new("Dashboard", "\uE80F", "Your project overview", "A live overview of the most recently analyzed project.", isDashboard: true),
            new("Projects", "\uE8B7", "Project workspaces", "Import and analyze C# source projects locally."),
            new("Dependency Graph", "\uE9D9", "Explore relationships", "Explore component dependencies in an interactive architecture graph."),
            new("Code Explorer", "\uE8A5", "Find code components", "Search classes, interfaces, methods, and namespaces."),
            new("Architecture Analysis", "\uE9D2", "Review architecture signals", "Review dependency patterns and architecture findings."),
            new("Analysis History", "\uE823", "Previous analyses", "Return to saved project analyses and summaries."),
            new("Settings", "\uE713", "Application preferences", "Review CodeMap preferences and local data options.")
        };

        ComponentTypeFilters = new ObservableCollection<string> { "All", "Class", "Interface", "Struct", "Enum" };
        FilteredComponents = new ObservableCollection<CodeComponent>();
        RecentProjects = new ObservableCollection<RecentProjectViewModel>();
        OpenProjectsCommand = new RelayCommand(OpenProjects);
        OpenHistoryCommand = new RelayCommand(OpenHistory);
        ImportProjectCommand = new RelayCommand(() => _ = ImportProjectAsync(), () => !IsBusy);
        AnalyzeProjectCommand = new RelayCommand(() => _ = AnalyzeProjectAsync(), () => !IsBusy && ImportedProject is not null);
        CancelOperationCommand = new RelayCommand(CancelOperation, () => IsBusy);
        RefreshHistoryCommand = new RelayCommand(() => _ = RefreshHistoryAsync(), () => !IsBusy);
        ExportJsonCommand = new RelayCommand(() => _ = ExportCurrentAnalysisAsync("json"), () => !IsBusy && CurrentAnalysis is not null);
        ExportCsvCommand = new RelayCommand(() => _ = ExportCurrentAnalysisAsync("csv"), () => !IsBusy && CurrentAnalysis is not null);
        _selectedNavigation = NavigationItems[0];
        InitializeHistory();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ObservableCollection<NavigationItem> NavigationItems { get; }

    public ObservableCollection<string> ComponentTypeFilters { get; }

    public ObservableCollection<CodeComponent> FilteredComponents { get; }

    public ObservableCollection<RecentProjectViewModel> RecentProjects { get; }

    public RelayCommand RefreshHistoryCommand { get; }

    public RelayCommand ExportJsonCommand { get; }

    public RelayCommand ExportCsvCommand { get; }

    public RelayCommand OpenProjectsCommand { get; }

    public RelayCommand OpenHistoryCommand { get; }

    public RelayCommand ImportProjectCommand { get; }

    public RelayCommand AnalyzeProjectCommand { get; }

    public RelayCommand CancelOperationCommand { get; }

    public NavigationItem? SelectedNavigation
    {
        get => _selectedNavigation;
        set
        {
            if (ReferenceEquals(_selectedNavigation, value))
            {
                return;
            }

            _selectedNavigation = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsDashboardSelected));
            OnPropertyChanged(nameof(IsProjectsSelected));
            OnPropertyChanged(nameof(IsGraphSelected));
            OnPropertyChanged(nameof(IsExplorerSelected));
            OnPropertyChanged(nameof(IsArchitectureSelected));
            OnPropertyChanged(nameof(IsHistorySelected));
            OnPropertyChanged(nameof(IsSettingsSelected));
            OnPropertyChanged(nameof(IsGenericOtherPageSelected));
            OnPropertyChanged(nameof(SelectedPageTitle));
            OnPropertyChanged(nameof(SelectedPageDescription));
            OnPropertyChanged(nameof(SelectedPageGuidance));
        }
    }

    public ProjectImportResult? ImportedProject
    {
        get => _importedProject;
        private set
        {
            if (ReferenceEquals(_importedProject, value))
            {
                return;
            }

            _importedProject = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedProjectPath));
            OnPropertyChanged(nameof(SelectedProjectName));
            OnPropertyChanged(nameof(ProjectFilesSummary));
            OnPropertyChanged(nameof(SourceFilesSummary));
            OnPropertyChanged(nameof(ProjectIndicatorText));
            OnPropertyChanged(nameof(HasImportedProject));
            AnalyzeProjectCommand.NotifyCanExecuteChanged();
        }
    }

    public GraphViewModel? GraphViewModel
    {
        get => _graphViewModel;
        private set
        {
            if (ReferenceEquals(_graphViewModel, value))
            {
                return;
            }

            _graphViewModel = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasGraphViewModel));
        }
    }

    public string HistoryStatusMessage
    {
        get => _historyStatusMessage;
        private set => SetProperty(ref _historyStatusMessage, value);
    }

    public ArchitectureAnalysisViewModel? ArchitectureAnalysisViewModel
    {
        get => _architectureAnalysisViewModel;
        private set
        {
            if (ReferenceEquals(_architectureAnalysisViewModel, value))
            {
                return;
            }

            _architectureAnalysisViewModel = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasArchitectureAnalysisViewModel));
        }
    }

    public ProjectAnalysis? CurrentAnalysis
    {
        get => _currentAnalysis;
        private set
        {
            if (ReferenceEquals(_currentAnalysis, value))
            {
                return;
            }

            _currentAnalysis = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasAnalysis));
            OnPropertyChanged(nameof(HasNoAnalysis));
            OnPropertyChanged(nameof(SourceFileCountText));
            OnPropertyChanged(nameof(ClassCountText));
            OnPropertyChanged(nameof(InterfaceCountText));
            OnPropertyChanged(nameof(StructCountText));
            OnPropertyChanged(nameof(EnumCountText));
            OnPropertyChanged(nameof(MethodCountText));
            OnPropertyChanged(nameof(PropertyCountText));
            OnPropertyChanged(nameof(NamespaceCountText));
            OnPropertyChanged(nameof(AnalysisSummary));
            OnPropertyChanged(nameof(AnalysisWarningSummary));
            OnPropertyChanged(nameof(ProjectNameSummary));
            OnPropertyChanged(nameof(ProjectPathSummary));
            OnPropertyChanged(nameof(ProjectIndicatorText));
            OnPropertyChanged(nameof(ExplorerEmptyMessage));
            ExportJsonCommand.NotifyCanExecuteChanged();
            ExportCsvCommand.NotifyCanExecuteChanged();
            RefreshFilteredComponents();
        }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public string ProgressMessage
    {
        get => _progressMessage;
        private set => SetProperty(ref _progressMessage, value);
    }

    public double ProgressPercent
    {
        get => _progressPercent;
        private set => SetProperty(ref _progressPercent, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                ImportProjectCommand.NotifyCanExecuteChanged();
                AnalyzeProjectCommand.NotifyCanExecuteChanged();
                CancelOperationCommand.NotifyCanExecuteChanged();
                RefreshHistoryCommand.NotifyCanExecuteChanged();
                ExportJsonCommand.NotifyCanExecuteChanged();
                ExportCsvCommand.NotifyCanExecuteChanged();
                OnPropertyChanged(nameof(IsNotBusy));
            }
        }
    }

    public bool IsNotBusy => !IsBusy;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public bool HasImportedProject => ImportedProject is not null;

    public bool HasAnalysis => CurrentAnalysis is not null;

    public bool HasNoAnalysis => !HasAnalysis;

    public bool HasGraphViewModel => GraphViewModel is not null;

    public bool HasArchitectureAnalysisViewModel => ArchitectureAnalysisViewModel is not null;

    public bool HasFilteredComponents => FilteredComponents.Count > 0;

    public bool HasNoFilteredComponents => !HasFilteredComponents;

    public bool IsDashboardSelected => SelectedNavigation?.IsDashboard == true;

    public bool IsProjectsSelected => SelectedNavigation?.Title == "Projects";

    public bool IsGraphSelected => SelectedNavigation?.Title == "Dependency Graph";

    public bool IsExplorerSelected => SelectedNavigation?.Title == "Code Explorer";

    public bool IsArchitectureSelected => SelectedNavigation?.Title == "Architecture Analysis";

    public bool IsHistorySelected => SelectedNavigation?.Title == "Analysis History";

    public bool IsSettingsSelected => SelectedNavigation?.Title == "Settings";

    public bool IsGenericOtherPageSelected => !IsDashboardSelected && !IsProjectsSelected && !IsGraphSelected && !IsExplorerSelected && !IsArchitectureSelected && !IsHistorySelected;

    public bool HasSavedProjects => RecentProjects.Count > 0;

    public bool HasNoSavedProjects => !HasSavedProjects;

    public string DatabasePath => _database.DatabasePath;

    public string SelectedPageTitle => SelectedNavigation?.Title ?? "Dashboard";

    public string SelectedPageDescription => SelectedNavigation?.Description ?? string.Empty;

    public string SelectedPageGuidance => SelectedNavigation?.Guidance ?? string.Empty;

    public string SelectedProjectPath => ImportedProject?.RootPath ?? string.Empty;

    public string SelectedProjectName => ImportedProject?.ProjectName ?? string.Empty;

    public string ProjectFilesSummary => ImportedProject is null
        ? "No project or solution files discovered yet."
        : $"{ImportedProject.ProjectFiles.Count} project/solution file(s) detected";

    public string SourceFilesSummary => ImportedProject is null
        ? "Choose a folder to scan for .cs files."
        : $"{ImportedProject.SourceFiles.Count:N0} C# source file(s) found";

    public string ProjectIndicatorText => CurrentAnalysis?.ProjectName ?? ImportedProject?.ProjectName ?? "NO PROJECT LOADED";

    public string SourceFileCountText => CurrentAnalysis?.SourceFileCount.ToString("N0") ?? "—";

    public string ClassCountText => CurrentAnalysis?.ClassCount.ToString("N0") ?? "—";

    public string InterfaceCountText => CurrentAnalysis?.InterfaceCount.ToString("N0") ?? "—";

    public string StructCountText => CurrentAnalysis?.StructCount.ToString("N0") ?? "—";

    public string EnumCountText => CurrentAnalysis?.EnumCount.ToString("N0") ?? "—";

    public string MethodCountText => CurrentAnalysis?.MethodCount.ToString("N0") ?? "—";

    public string PropertyCountText => CurrentAnalysis?.PropertyCount.ToString("N0") ?? "—";

    public string NamespaceCountText => CurrentAnalysis?.Namespaces.Count.ToString("N0") ?? "—";

    public string AnalysisSummary => CurrentAnalysis is null
        ? "No project has been analyzed in this workspace yet."
        : $"Analyzed {CurrentAnalysis.AnalyzedAt:MMM d, yyyy h:mm tt} · {CurrentAnalysis.Diagnostics.Count} source diagnostic(s)";

    public string AnalysisWarningSummary
    {
        get
        {
            if (CurrentAnalysis is null)
            {
                return "Analysis results will appear here.";
            }

            var errors = CurrentAnalysis.Diagnostics.Count(diagnostic => diagnostic.Severity == "Error");
            var warnings = CurrentAnalysis.Diagnostics.Count(diagnostic => diagnostic.Severity == "Warning");
            return $"{errors:N0} syntax error(s) · {warnings:N0} warning(s). Partial results are retained when source contains errors.";
        }
    }

    public string ProjectNameSummary => CurrentAnalysis?.ProjectName ?? "No analysis yet";

    public string ProjectPathSummary => CurrentAnalysis?.ProjectPath ?? "Import and analyze a project to see its path here.";

    public string ExplorerEmptyMessage => CurrentAnalysis is null
        ? "Import and analyze a C# project to browse its components."
        : CurrentAnalysis.Components.Count == 0
            ? "No class, interface, struct, or enum declarations were found."
            : "No components match the current search and type filter.";

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                RefreshFilteredComponents();
            }
        }
    }

    public string SelectedComponentFilter
    {
        get => _selectedComponentFilter;
        set
        {
            if (SetProperty(ref _selectedComponentFilter, value))
            {
                RefreshFilteredComponents();
            }
        }
    }

    private async Task ImportProjectAsync()
    {
        try
        {
            SelectedNavigation = NavigationItems.First(item => item.Title == "Projects");
            var selectedFolder = _projectImporter.SelectProjectFolder();
            if (selectedFolder is null)
            {
                return;
            }

            BeginOperation("Scanning project folder...");
            var progress = new Progress<string>(message => ProgressMessage = message);
            var result = await _projectImporter.ImportAsync(selectedFolder, progress, _operationCancellation!.Token);

            ImportedProject = result;
            CurrentAnalysis = null;
            GraphViewModel = null;
            ArchitectureAnalysisViewModel = null;
            SearchText = string.Empty;
            StatusMessage = $"Imported {result.ProjectName}: {result.SourceFiles.Count:N0} C# source file(s) found";
            ProgressMessage = result.Warnings.Count == 0
                ? "Folder scan complete. Review the project and run analysis."
                : $"Folder scan complete with {result.Warnings.Count:N0} warning(s).";
            SelectedNavigation = NavigationItems.First(item => item.Title == "Projects");
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Project import cancelled.";
            ProgressMessage = "Import cancelled.";
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Project import failed: {exception.Message}";
            StatusMessage = "Project import failed.";
        }
        finally
        {
            EndOperation();
        }
    }

    private async Task AnalyzeProjectAsync()
    {
        if (ImportedProject is null)
        {
            return;
        }

        try
        {
            BeginOperation("Preparing Roslyn analysis...");
            ProgressPercent = 0;
            var progress = new Progress<AnalysisProgress>(report =>
            {
                ProgressMessage = report.Message;
                ProgressPercent = report.PercentComplete;
            });
            var cancellationToken = _operationCancellation!.Token;
            var result = await _codeAnalyzer.AnalyzeAsync(ImportedProject, progress, cancellationToken);
            ProgressMessage = "Building dependency graph";
            var graph = await Task.Run(() => _dependencyAnalyzer.BuildGraph(result, cancellationToken), cancellationToken);

            var architecture = new ArchitectureAnalysisViewModel(graph, NavigateToGraphComponents);
            CurrentAnalysis = result;
            GraphViewModel = new GraphViewModel(graph);
            ArchitectureAnalysisViewModel = architecture;
            try
            {
                ProgressMessage = "Saving analysis to local history...";
                await Task.Run(() => _database.SaveAnalysis(ImportedProject, result, graph, architecture), cancellationToken);
                await RefreshHistoryCoreAsync();
                StatusMessage = $"Analysis saved: {graph.Nodes.Count:N0} components and {graph.Edges.Count:N0} dependency relationships";
                ProgressMessage = "Roslyn analysis, graph, and saved history are ready.";
            }
            catch (Exception exception)
            {
                ErrorMessage = $"Analysis completed, but its history could not be saved: {exception.Message}";
                StatusMessage = "Analysis complete · local history save failed";
                ProgressMessage = "The current results remain available in this session; retry analysis to save them.";
            }

            ProgressPercent = 100;
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Analysis cancelled. Previous results, if any, are unchanged.";
            ProgressMessage = "Analysis cancelled.";
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Analysis failed: {exception.Message}";
            StatusMessage = "Analysis failed.";
        }
        finally
        {
            EndOperation();
        }
    }

    private void InitializeHistory()
    {
        try
        {
            _database.Initialize();
            PopulateRecentProjects(_database.GetSavedProjects());
            HistoryStatusMessage = RecentProjects.Count == 0
                ? $"No saved analyses yet · database: {_database.DatabasePath}"
                : $"{RecentProjects.Count:N0} saved project(s) · database: {_database.DatabasePath}";
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Could not initialize local analysis history: {exception.Message}";
            HistoryStatusMessage = "Local history is unavailable. Analysis can still run, but it will not be persisted.";
            StatusMessage = "Database initialization failed";
        }
    }

    private async Task RefreshHistoryAsync()
    {
        try
        {
            BeginOperation("Loading saved project history...");
            await RefreshHistoryCoreAsync();
            StatusMessage = $"Loaded {RecentProjects.Count:N0} saved project(s)";
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Could not load saved project history: {exception.Message}";
            HistoryStatusMessage = "Unable to read saved history. Check the local database and try again.";
        }
        finally
        {
            EndOperation();
        }
    }

    private async Task RefreshHistoryCoreAsync()
    {
        var projects = await Task.Run(_database.GetSavedProjects);
        PopulateRecentProjects(projects);
        HistoryStatusMessage = projects.Count == 0
            ? $"No saved analyses yet · database: {_database.DatabasePath}"
            : $"{projects.Count:N0} saved project(s) · database: {_database.DatabasePath}";
    }

    private void PopulateRecentProjects(IEnumerable<SavedProject> projects)
    {
        RecentProjects.Clear();
        foreach (var project in projects)
        {
            RecentProjects.Add(new RecentProjectViewModel(project, OpenSavedProject, RefreshSavedProject, RemoveSavedProject));
        }

        OnPropertyChanged(nameof(HasSavedProjects));
        OnPropertyChanged(nameof(HasNoSavedProjects));
    }

    private async void OpenSavedProject(SavedProject project)
    {
        try
        {
            BeginOperation($"Loading {project.ProjectName}...");
            var saved = await Task.Run(() => _database.LoadLatestAnalysis(project.Id));
            if (saved is null)
            {
                throw new InvalidDataException("The saved project no longer has an analysis snapshot.");
            }

            ImportedProject = new ProjectImportResult(
                saved.Project.FolderPath,
                saved.Project.ProjectName,
                saved.Project.ProjectFiles,
                saved.Analysis.SourceFiles,
                [])
            {
                ImportedAt = saved.Project.ImportedAt
            };
            CurrentAnalysis = saved.Analysis;
            GraphViewModel = new GraphViewModel(saved.Graph);
            ArchitectureAnalysisViewModel = new ArchitectureAnalysisViewModel(saved.Graph, NavigateToGraphComponents);
            SelectedNavigation = NavigationItems.First(item => item.IsDashboard);
            StatusMessage = $"Loaded saved analysis for {saved.Project.ProjectName}";
            ProgressMessage = $"Analysis from {saved.Analysis.AnalyzedAt.ToLocalTime():MMM d, yyyy h:mm tt} restored from local history.";
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Could not open saved analysis: {exception.Message}";
            StatusMessage = "Saved analysis could not be opened";
        }
        finally
        {
            EndOperation();
        }
    }

    private async void RefreshSavedProject(SavedProject project)
    {
        if (!Directory.Exists(project.FolderPath))
        {
            ErrorMessage = $"The original project folder no longer exists: {project.FolderPath}";
            StatusMessage = "Cannot re-analyze the missing project folder";
            _userDialogs.ShowInformation(ErrorMessage, "Project folder unavailable");
            return;
        }

        try
        {
            BeginOperation($"Scanning {project.ProjectName}...");
            var imported = await _projectImporter.ImportAsync(project.FolderPath, null, _operationCancellation!.Token);
            ImportedProject = imported;
            SelectedNavigation = NavigationItems.First(item => item.Title == "Projects");
            ProgressMessage = "Project rescanned. Starting analysis...";
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Could not refresh the project folder: {exception.Message}";
            StatusMessage = "Project refresh failed";
            return;
        }
        finally
        {
            EndOperation();
        }

        await AnalyzeProjectAsync();
    }

    private async void RemoveSavedProject(SavedProject project)
    {
        if (!_userDialogs.ConfirmRemoveProject(project))
        {
            return;
        }

        try
        {
            BeginOperation($"Removing {project.ProjectName} from history...");
            var removed = await Task.Run(() => _database.RemoveProject(project.Id));
            if (!removed)
            {
                throw new InvalidOperationException("The saved project was not found in the local database.");
            }

            await RefreshHistoryCoreAsync();
            StatusMessage = $"Removed {project.ProjectName} from CodeMap history; source files were not changed.";
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Could not remove saved project history: {exception.Message}";
            StatusMessage = "History removal failed";
        }
        finally
        {
            EndOperation();
        }
    }

    private async Task ExportCurrentAnalysisAsync(string format)
    {
        if (CurrentAnalysis is null || GraphViewModel is null || ArchitectureAnalysisViewModel is null)
        {
            return;
        }

        var isJson = string.Equals(format, "json", StringComparison.OrdinalIgnoreCase);
        var extension = isJson ? "json" : "csv";
        var filter = isJson ? "JSON report (*.json)|*.json" : "CSV report (*.csv)|*.csv";
        var path = _userDialogs.SelectExportPath(extension, filter, $"{CurrentAnalysis.ProjectName}-analysis.{extension}");
        if (path is null)
        {
            return;
        }

        var analysis = CurrentAnalysis;
        var graphViewModel = GraphViewModel;
        var architecture = ArchitectureAnalysisViewModel;
        var project = new SavedProject(
            0,
            analysis.ProjectName,
            analysis.ProjectPath,
            ImportedProject?.ImportedAt ?? analysis.AnalyzedAt,
            analysis.AnalyzedAt,
            graphViewModel.TotalNodeCount,
            graphViewModel.TotalEdgeCount,
            ImportedProject?.ProjectFiles ?? []);
        try
        {
            BeginOperation($"Exporting {format.ToUpperInvariant()} report...");
            await Task.Run(() =>
            {
                if (isJson)
                {
                    _reportExporter.ExportJson(path, project, analysis, graphViewModel.SourceGraph, architecture);
                }
                else
                {
                    _reportExporter.ExportCsv(path, project, analysis, graphViewModel.SourceGraph, architecture);
                }
            });
            StatusMessage = $"Exported {format.ToUpperInvariant()} report to {path}";
            ProgressMessage = "Report export complete.";
            _userDialogs.ShowInformation($"The analysis report was exported to:\n{path}", "Export complete");
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Could not export the analysis report: {exception.Message}";
            StatusMessage = "Report export failed";
            _userDialogs.ShowInformation(ErrorMessage, "Export failed");
        }
        finally
        {
            EndOperation();
        }
    }

    private void BeginOperation(string message)
    {
        _operationCancellation?.Dispose();
        _operationCancellation = new CancellationTokenSource();
        IsBusy = true;
        ErrorMessage = null;
        ProgressPercent = 0;
        ProgressMessage = message;
    }

    private void EndOperation()
    {
        IsBusy = false;
        _operationCancellation?.Dispose();
        _operationCancellation = null;
    }

    private void CancelOperation()
    {
        _operationCancellation?.Cancel();
        StatusMessage = "Cancellation requested...";
    }

    private void OpenProjects()
    {
        SelectedNavigation = NavigationItems.First(item => item.Title == "Projects");
    }

    private void OpenHistory()
    {
        SelectedNavigation = NavigationItems.First(item => item.Title == "Analysis History");
    }

    private void NavigateToGraphComponents(IReadOnlyCollection<string> componentIds)
    {
        if (GraphViewModel is null)
        {
            return;
        }

        SelectedNavigation = NavigationItems.First(item => item.Title == "Dependency Graph");
        GraphViewModel.HighlightComponents(componentIds);
    }

    private void RefreshFilteredComponents()
    {
        var components = CurrentAnalysis?.Components ?? [];
        var search = SearchText.Trim();
        var selectedType = SelectedComponentFilter;

        var matchingComponents = components
            .Where(component => selectedType == "All" || component.Kind.ToString() == selectedType)
            .Where(component => search.Length == 0 ||
                                component.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                                component.Namespace.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                                component.SourceFile.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(component => component.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(component => component.SourceFile, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        FilteredComponents.Clear();
        foreach (var component in matchingComponents)
        {
            FilteredComponents.Add(component);
        }

        OnPropertyChanged(nameof(HasFilteredComponents));
        OnPropertyChanged(nameof(HasNoFilteredComponents));
        OnPropertyChanged(nameof(ExplorerEmptyMessage));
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
