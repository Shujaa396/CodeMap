namespace CodeMap.Models;

public sealed record ProjectAnalysis(
    string ProjectName,
    string ProjectPath,
    DateTimeOffset AnalyzedAt,
    IReadOnlyList<string> SourceFiles,
    IReadOnlyList<CodeComponent> Components,
    IReadOnlyList<string> Namespaces,
    IReadOnlyList<AnalysisDiagnostic> Diagnostics)
{
    public int SourceFileCount => SourceFiles.Count;

    public int ClassCount => Components.Count(component => component.Kind == ComponentKind.Class);

    public int InterfaceCount => Components.Count(component => component.Kind == ComponentKind.Interface);

    public int StructCount => Components.Count(component => component.Kind == ComponentKind.Struct);

    public int EnumCount => Components.Count(component => component.Kind == ComponentKind.Enum);

    public int MethodCount => Components.Sum(component => component.Methods.Count);

    public int PropertyCount => Components.Sum(component => component.Properties.Count);

    public int ComponentCount => Components.Count;
}
