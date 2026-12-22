namespace CodeMap.Models;

public sealed record DependencyEdge(
    string SourceComponentId,
    string TargetComponentId,
    string RelationshipType,
    string SourceFile,
    int LineNumber,
    bool IsSemanticallyResolved);
