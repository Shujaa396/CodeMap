namespace CodeMap.Models;

public sealed record ProjectImportResult(
    string RootPath,
    string ProjectName,
    IReadOnlyList<string> ProjectFiles,
    IReadOnlyList<string> SourceFiles,
    IReadOnlyList<string> Warnings)
{
    public DateTimeOffset ImportedAt { get; init; } = DateTimeOffset.UtcNow;
}
