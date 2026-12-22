namespace CodeMap.Models;

public sealed record AnalysisDiagnostic(
    string Severity,
    string Message,
    string? SourceFile,
    int? LineNumber);
