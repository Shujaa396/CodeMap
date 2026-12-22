namespace CodeMap.Models;

public sealed record TypeRelationship(
    string TypeName,
    string RelationshipKind,
    int LineNumber,
    bool IsSemanticallyResolved)
{
    public string? SourceFile { get; init; }
}
