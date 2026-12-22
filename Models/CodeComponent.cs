namespace CodeMap.Models;

public sealed record CodeComponent(
    string Name,
    string FullyQualifiedName,
    ComponentKind Kind,
    string Namespace,
    string SourceFile,
    int LineNumber,
    IReadOnlyList<CodeMethod> Methods,
    IReadOnlyList<CodeProperty> Properties,
    IReadOnlyList<TypeRelationship> Relationships)
{
    public string Id => $"{Kind}:{FullyQualifiedName}";

    public IReadOnlyList<ComponentReference> References { get; init; } = [];
}
