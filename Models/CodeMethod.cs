namespace CodeMap.Models;

public sealed record CodeMethod(
    string Name,
    string Signature,
    int LineNumber,
    bool IsSemanticallyResolved);
