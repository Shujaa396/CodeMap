namespace CodeMap.Models;

public sealed record CodeProperty(
    string Name,
    string TypeName,
    int LineNumber,
    bool IsSemanticallyResolved);
