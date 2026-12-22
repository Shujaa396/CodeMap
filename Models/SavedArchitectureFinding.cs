namespace CodeMap.Models;

public sealed record SavedArchitectureFinding(
    string Kind,
    string Title,
    string Explanation,
    IReadOnlyList<string> AffectedComponentIds,
    IReadOnlyList<string> CyclePath);
