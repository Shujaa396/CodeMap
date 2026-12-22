using CodeMap.Models;

namespace CodeMap.Algorithms;

public sealed record DependencyCycle(
    IReadOnlyList<CodeComponent> Components,
    IReadOnlyList<CodeComponent> CyclePath);
