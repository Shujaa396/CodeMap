using CodeMap.Models;

namespace CodeMap.Services;

public sealed class DependencyAnalyzerService
{
    public DependencyGraph BuildGraph(ProjectAnalysis analysis, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        cancellationToken.ThrowIfCancellationRequested();
        var graph = new DependencyGraph();
        var components = analysis.Components
            .GroupBy(component => component.Id, StringComparer.Ordinal)
            .Select(MergePartialDeclarations)
            .ToArray();

        foreach (var component in components)
        {
            cancellationToken.ThrowIfCancellationRequested();
            graph.AddNode(component);
        }

        var byFullyQualifiedName = components
            .GroupBy(component => component.FullyQualifiedName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var bySimpleName = components
            .GroupBy(component => component.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);

        foreach (var component in components)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var relationship in component.Relationships)
            {
                var relationshipType = NormalizeRelationship(relationship.RelationshipKind);
                if (component.Kind == ComponentKind.Interface && relationshipType == "Implementation")
                {
                    relationshipType = "Inheritance";
                }

                var reference = new ComponentReference(
                    relationship.TypeName,
                    relationshipType,
                    relationship.SourceFile ?? component.SourceFile,
                    relationship.LineNumber,
                    relationship.IsSemanticallyResolved);
                TryAddDependency(component, reference, graph, byFullyQualifiedName, bySimpleName);
            }

            foreach (var reference in component.References)
            {
                cancellationToken.ThrowIfCancellationRequested();
                TryAddDependency(component, reference, graph, byFullyQualifiedName, bySimpleName);
            }
        }

        return graph;
    }

    private static CodeComponent MergePartialDeclarations(IGrouping<string, CodeComponent> declarations)
    {
        var first = declarations.First();
        return first with
        {
            Methods = declarations.SelectMany(component => component.Methods)
                .DistinctBy(method => method.Signature, StringComparer.Ordinal).ToArray(),
            Properties = declarations.SelectMany(component => component.Properties)
                .DistinctBy(property => property.Name, StringComparer.Ordinal).ToArray(),
            Relationships = declarations.SelectMany(component => component.Relationships)
                .Distinct().ToArray(),
            References = declarations.SelectMany(component => component.References)
                .Distinct().ToArray()
        };
    }

    private static void TryAddDependency(
        CodeComponent source,
        ComponentReference reference,
        DependencyGraph graph,
        IReadOnlyDictionary<string, CodeComponent> byFullyQualifiedName,
        IReadOnlyDictionary<string, CodeComponent[]> bySimpleName)
    {
        if (!TryResolveTarget(reference.TargetTypeName, byFullyQualifiedName, bySimpleName, out var target))
        {
            return;
        }

        graph.AddEdge(new DependencyEdge(
            source.Id,
            target.Id,
            NormalizeRelationship(reference.RelationshipType),
            reference.SourceFile,
            reference.LineNumber,
            reference.IsSemanticallyResolved));
    }

    private static bool TryResolveTarget(
        string name,
        IReadOnlyDictionary<string, CodeComponent> byFullyQualifiedName,
        IReadOnlyDictionary<string, CodeComponent[]> bySimpleName,
        out CodeComponent target)
    {
        var normalized = name.Trim().Replace("global::", string.Empty, StringComparison.Ordinal);
        if (byFullyQualifiedName.TryGetValue(normalized, out target!))
        {
            return true;
        }

        var simpleName = normalized.Split(['.', '+'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        if (simpleName is not null && bySimpleName.TryGetValue(simpleName, out var candidates) && candidates.Length == 1)
        {
            target = candidates[0];
            return true;
        }

        target = null!;
        return false;
    }

    private static string NormalizeRelationship(string relationshipType)
    {
        if (relationshipType.StartsWith("Implemented interface", StringComparison.OrdinalIgnoreCase) ||
            relationshipType.Equals("Implementation", StringComparison.OrdinalIgnoreCase))
        {
            return "Implementation";
        }

        if (relationshipType.StartsWith("Base class", StringComparison.OrdinalIgnoreCase) ||
            relationshipType.StartsWith("Base type", StringComparison.OrdinalIgnoreCase) ||
            relationshipType.Equals("Inheritance", StringComparison.OrdinalIgnoreCase))
        {
            return "Inheritance";
        }

        if (relationshipType.StartsWith("Method call", StringComparison.OrdinalIgnoreCase))
        {
            return "Method call";
        }

        return "Type usage";
    }
}
