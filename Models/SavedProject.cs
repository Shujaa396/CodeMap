namespace CodeMap.Models;

public sealed record SavedProject(
    long Id,
    string ProjectName,
    string FolderPath,
    DateTimeOffset ImportedAt,
    DateTimeOffset LastAnalyzedAt,
    int ComponentCount,
    int DependencyCount,
    IReadOnlyList<string> ProjectFiles);
