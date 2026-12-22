using System.IO;
using System.Text;
using System.Text.Json;
using CodeMap.Algorithms;
using CodeMap.Models;
using CodeMap.ViewModels;

namespace CodeMap.Services;

public sealed class ReportExportService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public void ExportJson(
        string destinationPath,
        SavedProject project,
        ProjectAnalysis analysis,
        DependencyGraph graph,
        ArchitectureAnalysisViewModel architecture)
    {
        ValidateInputs(destinationPath, project, analysis, graph, architecture);
        var cycles = new TarjanCycleDetector().FindCycles(graph);
        var report = new
        {
            schemaVersion = 1,
            exportedAt = DateTimeOffset.UtcNow,
            project = new
            {
                project.ProjectName,
                project.FolderPath,
                project.ImportedAt,
                lastAnalyzedAt = analysis.AnalyzedAt,
                project.ProjectFiles
            },
            summary = new
            {
                analysis.SourceFileCount,
                componentCount = graph.Nodes.Count,
                classCount = graph.Nodes.Count(component => component.Kind == ComponentKind.Class),
                interfaceCount = graph.Nodes.Count(component => component.Kind == ComponentKind.Interface),
                structCount = graph.Nodes.Count(component => component.Kind == ComponentKind.Struct),
                enumCount = graph.Nodes.Count(component => component.Kind == ComponentKind.Enum),
                methodCount = graph.Nodes.Sum(component => component.Methods.Count),
                propertyCount = graph.Nodes.Sum(component => component.Properties.Count),
                namespaceCount = analysis.Namespaces.Count,
                dependencyCount = graph.Edges.Count,
                architecture.DependencyDensity,
                architecture.CycleGroupCount,
                architecture.IsolatedCount
            },
            sourceFiles = analysis.SourceFiles,
            namespaces = analysis.Namespaces,
            components = graph.Nodes.OrderBy(component => component.FullyQualifiedName, StringComparer.Ordinal).Select(component => new
            {
                component.Id,
                component.Name,
                component.FullyQualifiedName,
                kind = component.Kind.ToString(),
                component.Namespace,
                component.SourceFile,
                component.LineNumber,
                methods = component.Methods,
                properties = component.Properties,
                relationships = component.Relationships,
                references = component.References
            }),
            dependencies = graph.Edges.OrderBy(edge => edge.SourceComponentId, StringComparer.Ordinal)
                .ThenBy(edge => edge.TargetComponentId, StringComparer.Ordinal)
                .ThenBy(edge => edge.RelationshipType, StringComparer.Ordinal),
            architectureFindings = CreateFindings(architecture),
            cycles = cycles.Select(cycle => new
            {
                components = cycle.Components.Select(component => component.Id),
                path = cycle.CyclePath.Select(component => component.Id)
            }),
            diagnostics = analysis.Diagnostics
        };

        WriteFile(destinationPath, JsonSerializer.Serialize(report, JsonOptions));
    }

    public void ExportCsv(
        string destinationPath,
        SavedProject project,
        ProjectAnalysis analysis,
        DependencyGraph graph,
        ArchitectureAnalysisViewModel architecture)
    {
        ValidateInputs(destinationPath, project, analysis, graph, architecture);
        var rows = new List<string>
        {
            CsvRow("RecordType", "Project", "Component", "Kind", "Namespace", "SourceFile", "Line", "SourceComponent", "TargetComponent", "Relationship", "Resolution", "FindingKind", "Title", "Explanation", "AffectedComponents")
        };

        foreach (var component in graph.Nodes.OrderBy(item => item.FullyQualifiedName, StringComparer.Ordinal))
        {
            rows.Add(CsvRow(
                "Component", project.ProjectName, component.FullyQualifiedName, component.Kind.ToString(), component.Namespace,
                component.SourceFile, component.LineNumber.ToString(), "", "", "", "", "", "", "", ""));
        }

        foreach (var edge in graph.Edges.OrderBy(item => item.SourceComponentId, StringComparer.Ordinal)
                     .ThenBy(item => item.TargetComponentId, StringComparer.Ordinal)
                     .ThenBy(item => item.RelationshipType, StringComparer.Ordinal))
        {
            rows.Add(CsvRow(
                "Dependency", project.ProjectName, "", "", "", edge.SourceFile, edge.LineNumber.ToString(),
                FindName(graph, edge.SourceComponentId), FindName(graph, edge.TargetComponentId), edge.RelationshipType,
                edge.IsSemanticallyResolved ? "Roslyn resolved" : "Syntax inferred", "", "", "", ""));
        }

        foreach (var finding in CreateFindings(architecture))
        {
            rows.Add(CsvRow(
                "Finding", project.ProjectName, "", "", "", "", "", "", "", "", "",
                finding.Kind, finding.Title, finding.Explanation, string.Join("; ", finding.AffectedComponents)));
        }

        WriteFile(destinationPath, string.Join(Environment.NewLine, rows) + Environment.NewLine);
    }

    private static IReadOnlyList<ExportFinding> CreateFindings(ArchitectureAnalysisViewModel architecture)
    {
        var findings = new List<ExportFinding>();
        Add("CircularDependency", architecture.CycleFindings);
        Add("HighestIncoming", architecture.HighestIncoming);
        Add("HighestOutgoing", architecture.HighestOutgoing);
        Add("IsolatedComponent", architecture.IsolatedComponents);
        return findings;

        void Add(string kind, IEnumerable<ArchitectureFindingViewModel> items)
        {
            findings.AddRange(items.Select(item => new ExportFinding(
                kind,
                item.Title,
                item.Explanation,
                item.ComponentIds,
                item.CyclePath)));
        }
    }

    private static string FindName(DependencyGraph graph, string id) => graph.FindNode(id)?.FullyQualifiedName ?? id;

    private static string CsvRow(params string[] fields) => string.Join(",", fields.Select(EscapeCsv));

    private static string EscapeCsv(string value)
    {
        if (value.IndexOfAny([',', '"', '\r', '\n']) < 0)
        {
            return value;
        }

        return $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    private static void ValidateInputs(
        string destinationPath,
        SavedProject project,
        ProjectAnalysis analysis,
        DependencyGraph graph,
        ArchitectureAnalysisViewModel architecture)
    {
        if (string.IsNullOrWhiteSpace(destinationPath))
        {
            throw new ArgumentException("Choose a destination file for the export.", nameof(destinationPath));
        }

        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(architecture);
    }

    private static void WriteFile(string path, string content)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException($"The export destination folder does not exist: {directory}");
        }

        File.WriteAllText(fullPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    private sealed record ExportFinding(
        string Kind,
        string Title,
        string Explanation,
        IReadOnlyCollection<string> AffectedComponents,
        IReadOnlyCollection<string> CyclePath);
}
