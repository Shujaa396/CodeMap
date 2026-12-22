namespace CodeMap.Models;

public sealed record ComponentReference(
    string TargetTypeName,
    string RelationshipType,
    string SourceFile,
    int LineNumber,
    bool IsSemanticallyResolved);
