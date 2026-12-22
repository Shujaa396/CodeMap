namespace CodeMap.Models;

public sealed record SavedProjectAnalysis(
    SavedProject Project,
    ProjectAnalysis Analysis,
    DependencyGraph Graph,
    IReadOnlyList<SavedArchitectureFinding> Findings);
