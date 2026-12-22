using System.IO;
using CodeMap.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CodeMap.Services;

public sealed class CodeAnalyzerService
{
    public Task<ProjectAnalysis> AnalyzeAsync(
        ProjectImportResult project,
        IProgress<AnalysisProgress>? progress,
        CancellationToken cancellationToken) =>
        Task.Run(() => Analyze(project, progress, cancellationToken), cancellationToken);

    private static ProjectAnalysis Analyze(
        ProjectImportResult project,
        IProgress<AnalysisProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(project);

        var diagnostics = project.Warnings
            .Select(warning => new AnalysisDiagnostic("Warning", warning, null, null))
            .ToList();
        var trees = new List<SyntaxTree>();
        var sourceFiles = new List<string>();
        var parseOptions = new CSharpParseOptions(LanguageVersion.Latest, DocumentationMode.Parse);
        var total = project.SourceFiles.Count;

        for (var index = 0; index < total; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var filePath = project.SourceFiles[index];
            progress?.Report(new AnalysisProgress($"Reading {Path.GetFileName(filePath)}", index, total));

            try
            {
                var source = File.ReadAllText(filePath);
                var tree = CSharpSyntaxTree.ParseText(source, parseOptions, filePath, cancellationToken: cancellationToken);
                trees.Add(tree);
                sourceFiles.Add(filePath);

                foreach (var diagnostic in tree.GetDiagnostics(cancellationToken))
                {
                    if (diagnostic.Severity == DiagnosticSeverity.Error)
                    {
                        diagnostics.Add(ToAnalysisDiagnostic(diagnostic));
                    }
                }
            }
            catch (UnauthorizedAccessException exception)
            {
                diagnostics.Add(new AnalysisDiagnostic("Warning", $"Access denied; this source file was skipped. {exception.Message}", filePath, null));
            }
            catch (IOException exception)
            {
                diagnostics.Add(new AnalysisDiagnostic("Warning", $"This source file could not be read and was skipped. {exception.Message}", filePath, null));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report(new AnalysisProgress("Resolving source symbols", total, total));
        var compilation = CSharpCompilation.Create(
            assemblyName: "CodeMap.InMemoryAnalysis",
            syntaxTrees: trees,
            references: GetPlatformReferences(),
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var components = new List<CodeComponent>();
        var namespaces = new HashSet<string>(StringComparer.Ordinal);

        foreach (var tree in trees)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var root = tree.GetRoot(cancellationToken);
            var semanticModel = compilation.GetSemanticModel(tree, ignoreAccessibility: true);

            foreach (var namespaceNode in root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>())
            {
                var namespaceName = namespaceNode.Name.ToString();
                if (!string.IsNullOrWhiteSpace(namespaceName))
                {
                    namespaces.Add(namespaceName);
                }
            }

            foreach (var typeNode in root.DescendantNodes().OfType<MemberDeclarationSyntax>().Where(IsSupportedType))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var name = GetTypeName(typeNode);
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                var sourceLocation = typeNode.GetLocation().GetLineSpan();
                var lineNumber = sourceLocation.StartLinePosition.Line + 1;
                var sourceFile = tree.FilePath;
                var containingNamespace = GetNamespace(typeNode);
                var typeSymbol = semanticModel.GetDeclaredSymbol(typeNode, cancellationToken) as INamedTypeSymbol;
                var fullyQualifiedName = typeSymbol?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)
                    ?? (string.IsNullOrEmpty(containingNamespace) ? name : $"{containingNamespace}.{name}");
                var relationships = GetRelationships(typeNode, semanticModel, cancellationToken);
                var methods = GetMethods(typeNode, semanticModel, cancellationToken);
                var properties = GetProperties(typeNode, semanticModel, cancellationToken);

                components.Add(new CodeComponent(
                    name,
                    fullyQualifiedName,
                    GetComponentKind(typeNode),
                    containingNamespace,
                    sourceFile,
                    lineNumber,
                    methods,
                    properties,
                    relationships)
                {
                    References = GetComponentReferences(typeNode, semanticModel, tree.FilePath, cancellationToken)
                });

                if (!string.IsNullOrWhiteSpace(containingNamespace))
                {
                    namespaces.Add(containingNamespace);
                }
            }
        }

        progress?.Report(new AnalysisProgress("Analysis complete", total, total));
        return new ProjectAnalysis(
            project.ProjectName,
            project.RootPath,
            DateTimeOffset.Now,
            sourceFiles,
            components,
            namespaces.OrderBy(value => value, StringComparer.Ordinal).ToArray(),
            diagnostics);
    }

    private static IEnumerable<MetadataReference> GetPlatformReferences()
    {
        var trustedAssemblies = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
        if (string.IsNullOrWhiteSpace(trustedAssemblies))
        {
            yield return MetadataReference.CreateFromFile(typeof(object).Assembly.Location);
            yield return MetadataReference.CreateFromFile(typeof(Enumerable).Assembly.Location);
            yield break;
        }

        foreach (var path in trustedAssemblies.Split(Path.PathSeparator).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (File.Exists(path))
            {
                yield return MetadataReference.CreateFromFile(path);
            }
        }
    }

    private static bool IsSupportedType(MemberDeclarationSyntax member) => member is
        ClassDeclarationSyntax or InterfaceDeclarationSyntax or StructDeclarationSyntax or
        EnumDeclarationSyntax or RecordDeclarationSyntax;

    private static string GetTypeName(MemberDeclarationSyntax member) => member switch
    {
        ClassDeclarationSyntax node => node.Identifier.ValueText,
        InterfaceDeclarationSyntax node => node.Identifier.ValueText,
        StructDeclarationSyntax node => node.Identifier.ValueText,
        EnumDeclarationSyntax node => node.Identifier.ValueText,
        RecordDeclarationSyntax node => node.Identifier.ValueText,
        _ => string.Empty
    };

    private static ComponentKind GetComponentKind(MemberDeclarationSyntax member) => member switch
    {
        InterfaceDeclarationSyntax => ComponentKind.Interface,
        StructDeclarationSyntax => ComponentKind.Struct,
        EnumDeclarationSyntax => ComponentKind.Enum,
        RecordDeclarationSyntax { ClassOrStructKeyword.RawKind: (int)SyntaxKind.StructKeyword } => ComponentKind.Struct,
        _ => ComponentKind.Class
    };

    private static string GetNamespace(MemberDeclarationSyntax member) => string.Join(".",
        member.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(node => node.Name.ToString()));

    private static IReadOnlyList<CodeMethod> GetMethods(
        MemberDeclarationSyntax typeNode,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        return GetMembers(typeNode)
            .OfType<MethodDeclarationSyntax>()
            .Select(method =>
            {
                var symbol = semanticModel.GetDeclaredSymbol(method, cancellationToken);
                var signature = symbol?.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat)
                    ?? $"{method.ReturnType} {method.Identifier.ValueText}({string.Join(", ", method.ParameterList.Parameters.Select(parameter => parameter.ToString()))})";
                return new CodeMethod(
                    method.Identifier.ValueText,
                    signature,
                    method.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                    symbol is not null);
            })
            .ToArray();
    }

    private static IReadOnlyList<CodeProperty> GetProperties(
        MemberDeclarationSyntax typeNode,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        return GetMembers(typeNode)
            .OfType<PropertyDeclarationSyntax>()
            .Select(property =>
            {
                var symbol = semanticModel.GetDeclaredSymbol(property, cancellationToken);
                return new CodeProperty(
                    property.Identifier.ValueText,
                    symbol?.Type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat) ?? property.Type.ToString(),
                    property.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                    symbol is not null);
            })
            .ToArray();
    }

    private static IEnumerable<MemberDeclarationSyntax> GetMembers(MemberDeclarationSyntax typeNode) => typeNode switch
    {
        TypeDeclarationSyntax declaration => declaration.Members,
        EnumDeclarationSyntax declaration => declaration.Members,
        _ => []
    };

    private static IReadOnlyList<TypeRelationship> GetRelationships(
        MemberDeclarationSyntax typeNode,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        if (typeNode is not TypeDeclarationSyntax { BaseList: not null } declaration)
        {
            return [];
        }

        var relationships = new List<TypeRelationship>();
        foreach (var baseType in declaration.BaseList.Types)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var resolvedSymbol = semanticModel.GetSymbolInfo(baseType.Type, cancellationToken).Symbol as INamedTypeSymbol;
            if (resolvedSymbol is not null)
            {
                relationships.Add(new TypeRelationship(
                    resolvedSymbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
                    resolvedSymbol.TypeKind == TypeKind.Interface ? "Implemented interface" : "Base class",
                    baseType.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                    true)
                {
                    SourceFile = baseType.GetLocation().GetLineSpan().Path
                });
                continue;
            }

            var isKnownInterfaceList = typeNode is InterfaceDeclarationSyntax or StructDeclarationSyntax ||
                                       typeNode is RecordDeclarationSyntax { ClassOrStructKeyword.RawKind: (int)SyntaxKind.StructKeyword };
            relationships.Add(new TypeRelationship(
                baseType.Type.ToString(),
                isKnownInterfaceList ? "Implemented interface (syntax only)" : "Base type (syntax only)",
                baseType.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                false)
            {
                SourceFile = baseType.GetLocation().GetLineSpan().Path
            });
        }

        return relationships;
    }

    private static IReadOnlyList<ComponentReference> GetComponentReferences(
        MemberDeclarationSyntax typeNode,
        SemanticModel semanticModel,
        string sourceFile,
        CancellationToken cancellationToken)
    {
        var references = new HashSet<ComponentReference>();
        var members = typeNode switch
        {
            TypeDeclarationSyntax declaration => declaration.Members,
            _ => default
        };

        void AddTypeReference(ITypeSymbol? typeSymbol, TypeSyntax syntax, string relationshipType, Location location)
        {
            var lineNumber = location.GetLineSpan().StartLinePosition.Line + 1;
            var resolvedTypes = typeSymbol is not null && typeSymbol.TypeKind != TypeKind.Error
                ? GetReferencedNamedTypes(typeSymbol).ToArray()
                : [];
            if (resolvedTypes.Length > 0)
            {
                foreach (var referencedType in resolvedTypes)
                {
                    references.Add(new ComponentReference(
                        referencedType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
                        relationshipType,
                        sourceFile,
                        lineNumber,
                        true));
                }
            }
            else
            {
                references.Add(new ComponentReference(syntax.ToString(), relationshipType, sourceFile, lineNumber, false));
            }
        }

        if (members.Count > 0)
        {
            foreach (var field in members.OfType<FieldDeclarationSyntax>())
            {
                foreach (var variable in field.Declaration.Variables)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var symbol = semanticModel.GetDeclaredSymbol(variable, cancellationToken) as IFieldSymbol;
                    AddTypeReference(symbol?.Type, field.Declaration.Type, "Type usage", variable.GetLocation());
                }
            }

            foreach (var property in members.OfType<PropertyDeclarationSyntax>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var symbol = semanticModel.GetDeclaredSymbol(property, cancellationToken) as IPropertySymbol;
                AddTypeReference(symbol?.Type, property.Type, "Type usage", property.GetLocation());
            }

            foreach (var method in members.OfType<MethodDeclarationSyntax>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var symbol = semanticModel.GetDeclaredSymbol(method, cancellationToken);
                AddTypeReference(symbol?.ReturnType, method.ReturnType, "Type usage", method.ReturnType.GetLocation());
                foreach (var parameter in method.ParameterList.Parameters)
                {
                    if (parameter.Type is null)
                    {
                        continue;
                    }

                    var parameterSymbol = symbol?.Parameters.FirstOrDefault(item => item.Name == parameter.Identifier.ValueText);
                    AddTypeReference(parameterSymbol?.Type, parameter.Type, "Type usage", parameter.Type.GetLocation());
                }
            }
        }

        foreach (var variable in typeNode.DescendantNodes().OfType<VariableDeclarationSyntax>()
                     .Where(node => node.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault(IsSupportedType) == typeNode))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (variable.Parent is FieldDeclarationSyntax)
            {
                continue;
            }

            AddTypeReference(semanticModel.GetTypeInfo(variable.Type, cancellationToken).Type,
                variable.Type, "Type usage", variable.Type.GetLocation());
        }

        foreach (var invocation in typeNode.DescendantNodes().OfType<InvocationExpressionSyntax>()
                     .Where(node => node.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault(IsSupportedType) == typeNode))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (semanticModel.GetSymbolInfo(invocation, cancellationToken).Symbol is IMethodSymbol methodSymbol)
            {
                AddNamedTypeReference(methodSymbol.ContainingType, "Method call", invocation.GetLocation());
            }
        }

        foreach (var creation in typeNode.DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
                     .Where(node => node.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault(IsSupportedType) == typeNode))
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddTypeReference(semanticModel.GetTypeInfo(creation, cancellationToken).Type,
                creation.Type, "Type usage", creation.GetLocation());
        }

        return references.ToArray();

        void AddNamedTypeReference(INamedTypeSymbol typeSymbol, string relationshipType, Location location)
        {
            var lineNumber = location.GetLineSpan().StartLinePosition.Line + 1;
            foreach (var referencedType in GetReferencedNamedTypes(typeSymbol))
            {
                references.Add(new ComponentReference(
                    referencedType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
                    relationshipType,
                    sourceFile,
                    lineNumber,
                    true));
            }
        }
    }

    private static IEnumerable<INamedTypeSymbol> GetReferencedNamedTypes(ITypeSymbol typeSymbol)
    {
        switch (typeSymbol)
        {
            case IArrayTypeSymbol arrayType:
                return GetReferencedNamedTypes(arrayType.ElementType);
            case IPointerTypeSymbol pointerType:
                return GetReferencedNamedTypes(pointerType.PointedAtType);
            case INamedTypeSymbol namedType when namedType.TypeKind != TypeKind.Error:
                return new[] { namedType.OriginalDefinition }
                    .Concat(namedType.TypeArguments.SelectMany(GetReferencedNamedTypes))
                    .Concat(namedType.ContainingType is null ? [] : GetReferencedNamedTypes(namedType.ContainingType));
            case INamedTypeSymbol:
            default:
                return [];
        }
    }

    private static AnalysisDiagnostic ToAnalysisDiagnostic(Diagnostic diagnostic)
    {
        var location = diagnostic.Location;
        var sourceFile = location.IsInSource ? location.GetLineSpan().Path : null;
        int? lineNumber = location.IsInSource ? location.GetLineSpan().StartLinePosition.Line + 1 : null;
        return new AnalysisDiagnostic("Error", diagnostic.GetMessage(), sourceFile, lineNumber);
    }
}
