using System.Globalization;
using System.IO;
using System.Text.Json;
using CodeMap.Models;
using CodeMap.ViewModels;
using Microsoft.Data.Sqlite;

namespace CodeMap.Data;

public sealed class DatabaseService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly string _connectionString;

    public DatabaseService(string? databasePath = null)
    {
        DatabasePath = databasePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CodeMap",
            "codemap.db");
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true
        }.ToString();
    }

    public string DatabasePath { get; }

    public void Initialize()
    {
        var directory = Path.GetDirectoryName(DatabasePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS Projects (
                ProjectId INTEGER PRIMARY KEY AUTOINCREMENT,
                ProjectName TEXT NOT NULL,
                FolderPath TEXT NOT NULL COLLATE NOCASE UNIQUE,
                ImportedAt TEXT NOT NULL,
                ProjectFilesJson TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS Analyses (
                AnalysisId INTEGER PRIMARY KEY AUTOINCREMENT,
                ProjectId INTEGER NOT NULL REFERENCES Projects(ProjectId) ON DELETE CASCADE,
                AnalyzedAt TEXT NOT NULL,
                NamespacesJson TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS AnalysisSources (
                AnalysisId INTEGER NOT NULL REFERENCES Analyses(AnalysisId) ON DELETE CASCADE,
                SourceFile TEXT NOT NULL,
                PRIMARY KEY (AnalysisId, SourceFile)
            );
            CREATE TABLE IF NOT EXISTS Components (
                AnalysisId INTEGER NOT NULL REFERENCES Analyses(AnalysisId) ON DELETE CASCADE,
                ComponentId TEXT NOT NULL,
                Name TEXT NOT NULL,
                FullyQualifiedName TEXT NOT NULL,
                Kind TEXT NOT NULL,
                Namespace TEXT NOT NULL,
                SourceFile TEXT NOT NULL,
                LineNumber INTEGER NOT NULL,
                PRIMARY KEY (AnalysisId, ComponentId)
            );
            CREATE TABLE IF NOT EXISTS Methods (
                AnalysisId INTEGER NOT NULL,
                ComponentId TEXT NOT NULL,
                Name TEXT NOT NULL,
                Signature TEXT NOT NULL,
                LineNumber INTEGER NOT NULL,
                IsSemanticallyResolved INTEGER NOT NULL,
                FOREIGN KEY (AnalysisId, ComponentId) REFERENCES Components(AnalysisId, ComponentId) ON DELETE CASCADE
            );
            CREATE TABLE IF NOT EXISTS Properties (
                AnalysisId INTEGER NOT NULL,
                ComponentId TEXT NOT NULL,
                Name TEXT NOT NULL,
                TypeName TEXT NOT NULL,
                LineNumber INTEGER NOT NULL,
                IsSemanticallyResolved INTEGER NOT NULL,
                FOREIGN KEY (AnalysisId, ComponentId) REFERENCES Components(AnalysisId, ComponentId) ON DELETE CASCADE
            );
            CREATE TABLE IF NOT EXISTS TypeRelationships (
                AnalysisId INTEGER NOT NULL,
                ComponentId TEXT NOT NULL,
                TypeName TEXT NOT NULL,
                RelationshipKind TEXT NOT NULL,
                SourceFile TEXT,
                LineNumber INTEGER NOT NULL,
                IsSemanticallyResolved INTEGER NOT NULL,
                FOREIGN KEY (AnalysisId, ComponentId) REFERENCES Components(AnalysisId, ComponentId) ON DELETE CASCADE
            );
            CREATE TABLE IF NOT EXISTS ComponentReferences (
                AnalysisId INTEGER NOT NULL,
                ComponentId TEXT NOT NULL,
                TargetTypeName TEXT NOT NULL,
                RelationshipType TEXT NOT NULL,
                SourceFile TEXT NOT NULL,
                LineNumber INTEGER NOT NULL,
                IsSemanticallyResolved INTEGER NOT NULL,
                FOREIGN KEY (AnalysisId, ComponentId) REFERENCES Components(AnalysisId, ComponentId) ON DELETE CASCADE
            );
            CREATE TABLE IF NOT EXISTS Dependencies (
                AnalysisId INTEGER NOT NULL,
                SourceComponentId TEXT NOT NULL,
                TargetComponentId TEXT NOT NULL,
                RelationshipType TEXT NOT NULL,
                SourceFile TEXT NOT NULL,
                LineNumber INTEGER NOT NULL,
                IsSemanticallyResolved INTEGER NOT NULL,
                PRIMARY KEY (AnalysisId, SourceComponentId, TargetComponentId, RelationshipType),
                FOREIGN KEY (AnalysisId, SourceComponentId) REFERENCES Components(AnalysisId, ComponentId) ON DELETE CASCADE,
                FOREIGN KEY (AnalysisId, TargetComponentId) REFERENCES Components(AnalysisId, ComponentId) ON DELETE CASCADE
            );
            CREATE TABLE IF NOT EXISTS Findings (
                FindingId INTEGER PRIMARY KEY AUTOINCREMENT,
                AnalysisId INTEGER NOT NULL REFERENCES Analyses(AnalysisId) ON DELETE CASCADE,
                Kind TEXT NOT NULL,
                Title TEXT NOT NULL,
                Explanation TEXT NOT NULL,
                AffectedComponentIdsJson TEXT NOT NULL,
                CyclePathJson TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS Diagnostics (
                DiagnosticId INTEGER PRIMARY KEY AUTOINCREMENT,
                AnalysisId INTEGER NOT NULL REFERENCES Analyses(AnalysisId) ON DELETE CASCADE,
                Severity TEXT NOT NULL,
                Message TEXT NOT NULL,
                SourceFile TEXT,
                LineNumber INTEGER
            );
            CREATE INDEX IF NOT EXISTS IX_Analyses_ProjectDate ON Analyses(ProjectId, AnalyzedAt DESC);
            CREATE INDEX IF NOT EXISTS IX_Components_AnalysisName ON Components(AnalysisId, FullyQualifiedName);
            CREATE INDEX IF NOT EXISTS IX_Dependencies_Target ON Dependencies(AnalysisId, TargetComponentId);
            CREATE INDEX IF NOT EXISTS IX_Dependencies_Source ON Dependencies(AnalysisId, SourceComponentId);
            CREATE INDEX IF NOT EXISTS IX_Findings_AnalysisKind ON Findings(AnalysisId, Kind);
            """;
        command.ExecuteNonQuery();
    }

    public void SaveAnalysis(
        ProjectImportResult importedProject,
        ProjectAnalysis analysis,
        DependencyGraph graph,
        ArchitectureAnalysisViewModel architecture)
    {
        ArgumentNullException.ThrowIfNull(importedProject);
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(architecture);
        if (!string.Equals(Path.GetFullPath(importedProject.RootPath), Path.GetFullPath(analysis.ProjectPath), StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The imported folder and analysis folder must match.", nameof(analysis));
        }

        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        var projectId = UpsertProject(connection, transaction, importedProject);
        var analysisId = InsertAnalysis(connection, transaction, projectId, analysis);

        foreach (var sourceFile in analysis.SourceFiles.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            using var command = CreateCommand(connection, transaction,
                "INSERT INTO AnalysisSources (AnalysisId, SourceFile) VALUES ($analysisId, $sourceFile);");
            command.Parameters.AddWithValue("$analysisId", analysisId);
            command.Parameters.AddWithValue("$sourceFile", sourceFile);
            command.ExecuteNonQuery();
        }

        foreach (var component in graph.Nodes)
        {
            using (var command = CreateCommand(connection, transaction, """
                       INSERT INTO Components (AnalysisId, ComponentId, Name, FullyQualifiedName, Kind, Namespace, SourceFile, LineNumber)
                       VALUES ($analysisId, $componentId, $name, $fullyQualifiedName, $kind, $namespace, $sourceFile, $lineNumber);
                       """))
            {
                command.Parameters.AddWithValue("$analysisId", analysisId);
                command.Parameters.AddWithValue("$componentId", component.Id);
                command.Parameters.AddWithValue("$name", component.Name);
                command.Parameters.AddWithValue("$fullyQualifiedName", component.FullyQualifiedName);
                command.Parameters.AddWithValue("$kind", component.Kind.ToString());
                command.Parameters.AddWithValue("$namespace", component.Namespace);
                command.Parameters.AddWithValue("$sourceFile", component.SourceFile);
                command.Parameters.AddWithValue("$lineNumber", component.LineNumber);
                command.ExecuteNonQuery();
            }

            foreach (var method in component.Methods)
            {
                using var command = CreateCommand(connection, transaction, """
                    INSERT INTO Methods (AnalysisId, ComponentId, Name, Signature, LineNumber, IsSemanticallyResolved)
                    VALUES ($analysisId, $componentId, $name, $signature, $line, $resolved);
                    """);
                command.Parameters.AddWithValue("$analysisId", analysisId);
                command.Parameters.AddWithValue("$componentId", component.Id);
                command.Parameters.AddWithValue("$name", method.Name);
                command.Parameters.AddWithValue("$signature", method.Signature);
                command.Parameters.AddWithValue("$line", method.LineNumber);
                command.Parameters.AddWithValue("$resolved", method.IsSemanticallyResolved ? 1 : 0);
                command.ExecuteNonQuery();
            }

            foreach (var property in component.Properties)
            {
                using var command = CreateCommand(connection, transaction, """
                    INSERT INTO Properties (AnalysisId, ComponentId, Name, TypeName, LineNumber, IsSemanticallyResolved)
                    VALUES ($analysisId, $componentId, $name, $typeName, $line, $resolved);
                    """);
                command.Parameters.AddWithValue("$analysisId", analysisId);
                command.Parameters.AddWithValue("$componentId", component.Id);
                command.Parameters.AddWithValue("$name", property.Name);
                command.Parameters.AddWithValue("$typeName", property.TypeName);
                command.Parameters.AddWithValue("$line", property.LineNumber);
                command.Parameters.AddWithValue("$resolved", property.IsSemanticallyResolved ? 1 : 0);
                command.ExecuteNonQuery();
            }

            foreach (var relationship in component.Relationships)
            {
                using var command = CreateCommand(connection, transaction, """
                    INSERT INTO TypeRelationships (AnalysisId, ComponentId, TypeName, RelationshipKind, SourceFile, LineNumber, IsSemanticallyResolved)
                    VALUES ($analysisId, $componentId, $typeName, $kind, $sourceFile, $line, $resolved);
                    """);
                command.Parameters.AddWithValue("$analysisId", analysisId);
                command.Parameters.AddWithValue("$componentId", component.Id);
                command.Parameters.AddWithValue("$typeName", relationship.TypeName);
                command.Parameters.AddWithValue("$kind", relationship.RelationshipKind);
                AddNullable(command, "$sourceFile", relationship.SourceFile);
                command.Parameters.AddWithValue("$line", relationship.LineNumber);
                command.Parameters.AddWithValue("$resolved", relationship.IsSemanticallyResolved ? 1 : 0);
                command.ExecuteNonQuery();
            }

            foreach (var reference in component.References)
            {
                using var command = CreateCommand(connection, transaction, """
                    INSERT INTO ComponentReferences (AnalysisId, ComponentId, TargetTypeName, RelationshipType, SourceFile, LineNumber, IsSemanticallyResolved)
                    VALUES ($analysisId, $componentId, $target, $relationship, $sourceFile, $line, $resolved);
                    """);
                command.Parameters.AddWithValue("$analysisId", analysisId);
                command.Parameters.AddWithValue("$componentId", component.Id);
                command.Parameters.AddWithValue("$target", reference.TargetTypeName);
                command.Parameters.AddWithValue("$relationship", reference.RelationshipType);
                command.Parameters.AddWithValue("$sourceFile", reference.SourceFile);
                command.Parameters.AddWithValue("$line", reference.LineNumber);
                command.Parameters.AddWithValue("$resolved", reference.IsSemanticallyResolved ? 1 : 0);
                command.ExecuteNonQuery();
            }
        }

        foreach (var edge in graph.Edges)
        {
            using var command = CreateCommand(connection, transaction, """
                INSERT INTO Dependencies (AnalysisId, SourceComponentId, TargetComponentId, RelationshipType, SourceFile, LineNumber, IsSemanticallyResolved)
                VALUES ($analysisId, $source, $target, $relationship, $sourceFile, $line, $resolved);
                """);
            command.Parameters.AddWithValue("$analysisId", analysisId);
            command.Parameters.AddWithValue("$source", edge.SourceComponentId);
            command.Parameters.AddWithValue("$target", edge.TargetComponentId);
            command.Parameters.AddWithValue("$relationship", edge.RelationshipType);
            command.Parameters.AddWithValue("$sourceFile", edge.SourceFile);
            command.Parameters.AddWithValue("$line", edge.LineNumber);
            command.Parameters.AddWithValue("$resolved", edge.IsSemanticallyResolved ? 1 : 0);
            command.ExecuteNonQuery();
        }

        SaveFindingCollection(connection, transaction, analysisId, "CircularDependency", architecture.CycleFindings);
        SaveFindingCollection(connection, transaction, analysisId, "HighestIncoming", architecture.HighestIncoming);
        SaveFindingCollection(connection, transaction, analysisId, "HighestOutgoing", architecture.HighestOutgoing);
        SaveFindingCollection(connection, transaction, analysisId, "IsolatedComponent", architecture.IsolatedComponents);

        foreach (var diagnostic in analysis.Diagnostics)
        {
            using var command = CreateCommand(connection, transaction, """
                INSERT INTO Diagnostics (AnalysisId, Severity, Message, SourceFile, LineNumber)
                VALUES ($analysisId, $severity, $message, $sourceFile, $lineNumber);
                """);
            command.Parameters.AddWithValue("$analysisId", analysisId);
            command.Parameters.AddWithValue("$severity", diagnostic.Severity);
            command.Parameters.AddWithValue("$message", diagnostic.Message);
            AddNullable(command, "$sourceFile", diagnostic.SourceFile);
            AddNullable(command, "$lineNumber", diagnostic.LineNumber);
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public IReadOnlyList<SavedProject> GetSavedProjects()
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT p.ProjectId, p.ProjectName, p.FolderPath, p.ImportedAt, p.ProjectFilesJson,
                   a.AnalyzedAt,
                   (SELECT COUNT(*) FROM Components c WHERE c.AnalysisId = a.AnalysisId),
                   (SELECT COUNT(*) FROM Dependencies d WHERE d.AnalysisId = a.AnalysisId)
            FROM Projects p
            JOIN Analyses a ON a.AnalysisId = (SELECT MAX(a2.AnalysisId) FROM Analyses a2 WHERE a2.ProjectId = p.ProjectId)
            ORDER BY a.AnalyzedAt DESC;
            """;
        using var reader = command.ExecuteReader();
        var projects = new List<SavedProject>();
        while (reader.Read())
        {
            projects.Add(new SavedProject(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                ParseDate(reader.GetString(3)),
                ParseDate(reader.GetString(5)),
                reader.GetInt32(6),
                reader.GetInt32(7),
                DeserializeList<string>(reader.GetString(4))));
        }

        return projects;
    }

    public SavedProjectAnalysis? LoadLatestAnalysis(long projectId)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT p.ProjectId, p.ProjectName, p.FolderPath, p.ImportedAt, p.ProjectFilesJson,
                   a.AnalysisId, a.AnalyzedAt, a.NamespacesJson
            FROM Projects p
            JOIN Analyses a ON a.AnalysisId = (SELECT MAX(a2.AnalysisId) FROM Analyses a2 WHERE a2.ProjectId = p.ProjectId)
            WHERE p.ProjectId = $projectId;
            """;
        command.Parameters.AddWithValue("$projectId", projectId);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        var projectFiles = DeserializeList<string>(reader.GetString(4));
        var analysisId = reader.GetInt64(5);
        var analyzedAt = ParseDate(reader.GetString(6));
        var namespaces = DeserializeList<string>(reader.GetString(7));
        var projectName = reader.GetString(1);
        var projectPath = reader.GetString(2);
        var savedProject = new SavedProject(
            reader.GetInt64(0), projectName, projectPath, ParseDate(reader.GetString(3)), analyzedAt, 0, 0, projectFiles);
        reader.Close();

        var components = LoadComponents(connection, analysisId);
        var sourceFiles = LoadStrings(connection, "SELECT SourceFile FROM AnalysisSources WHERE AnalysisId = $analysisId ORDER BY SourceFile;", analysisId);
        var diagnostics = LoadDiagnostics(connection, analysisId);
        var dependencies = LoadDependencies(connection, analysisId);
        var graph = new DependencyGraph();
        foreach (var component in components)
        {
            graph.AddNode(component);
        }

        foreach (var edge in dependencies)
        {
            graph.AddEdge(edge);
        }

        var findings = LoadFindings(connection, analysisId);
        var analysis = new ProjectAnalysis(projectName, projectPath, analyzedAt, sourceFiles, components, namespaces, diagnostics);
        savedProject = savedProject with { ComponentCount = components.Count, DependencyCount = dependencies.Count };
        return new SavedProjectAnalysis(savedProject, analysis, graph, findings);
    }

    public bool RemoveProject(long projectId)
    {
        using var connection = OpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Projects WHERE ProjectId = $projectId;";
        command.Parameters.AddWithValue("$projectId", projectId);
        return command.ExecuteNonQuery() > 0;
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys = ON;";
        command.ExecuteNonQuery();
        return connection;
    }

    private static long UpsertProject(SqliteConnection connection, SqliteTransaction transaction, ProjectImportResult imported)
    {
        using (var query = CreateCommand(connection, transaction, "SELECT ProjectId FROM Projects WHERE FolderPath = $path COLLATE NOCASE;"))
        {
            query.Parameters.AddWithValue("$path", Path.GetFullPath(imported.RootPath));
            var existing = query.ExecuteScalar();
            if (existing is not null && existing != DBNull.Value)
            {
                var projectId = Convert.ToInt64(existing, CultureInfo.InvariantCulture);
                using var update = CreateCommand(connection, transaction, "UPDATE Projects SET ProjectName = $name, ProjectFilesJson = $files WHERE ProjectId = $id;");
                update.Parameters.AddWithValue("$name", imported.ProjectName);
                update.Parameters.AddWithValue("$files", JsonSerializer.Serialize(imported.ProjectFiles, JsonOptions));
                update.Parameters.AddWithValue("$id", projectId);
                update.ExecuteNonQuery();
                return projectId;
            }
        }

        using var insert = CreateCommand(connection, transaction, """
            INSERT INTO Projects (ProjectName, FolderPath, ImportedAt, ProjectFilesJson)
            VALUES ($name, $path, $importedAt, $files);
            SELECT last_insert_rowid();
            """);
        insert.Parameters.AddWithValue("$name", imported.ProjectName);
        insert.Parameters.AddWithValue("$path", Path.GetFullPath(imported.RootPath));
        insert.Parameters.AddWithValue("$importedAt", FormatDate(imported.ImportedAt));
        insert.Parameters.AddWithValue("$files", JsonSerializer.Serialize(imported.ProjectFiles, JsonOptions));
        return Convert.ToInt64(insert.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static long InsertAnalysis(SqliteConnection connection, SqliteTransaction transaction, long projectId, ProjectAnalysis analysis)
    {
        using var command = CreateCommand(connection, transaction, """
            INSERT INTO Analyses (ProjectId, AnalyzedAt, NamespacesJson) VALUES ($projectId, $analyzedAt, $namespaces);
            SELECT last_insert_rowid();
            """);
        command.Parameters.AddWithValue("$projectId", projectId);
        command.Parameters.AddWithValue("$analyzedAt", FormatDate(analysis.AnalyzedAt));
        command.Parameters.AddWithValue("$namespaces", JsonSerializer.Serialize(analysis.Namespaces, JsonOptions));
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static void SaveFindingCollection(
        SqliteConnection connection,
        SqliteTransaction transaction,
        long analysisId,
        string kind,
        IEnumerable<ArchitectureFindingViewModel> findings)
    {
        foreach (var finding in findings)
        {
            using var command = CreateCommand(connection, transaction, """
                INSERT INTO Findings (AnalysisId, Kind, Title, Explanation, AffectedComponentIdsJson, CyclePathJson)
                VALUES ($analysisId, $kind, $title, $explanation, $affectedIds, $cyclePath);
                """);
            command.Parameters.AddWithValue("$analysisId", analysisId);
            command.Parameters.AddWithValue("$kind", kind);
            command.Parameters.AddWithValue("$title", finding.Title);
            command.Parameters.AddWithValue("$explanation", finding.Explanation);
            command.Parameters.AddWithValue("$affectedIds", JsonSerializer.Serialize(finding.ComponentIds, JsonOptions));
            command.Parameters.AddWithValue("$cyclePath", JsonSerializer.Serialize(finding.CyclePath, JsonOptions));
            command.ExecuteNonQuery();
        }
    }

    private static IReadOnlyList<CodeComponent> LoadComponents(SqliteConnection connection, long analysisId)
    {
        var components = new List<CodeComponent>();
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT ComponentId, Name, FullyQualifiedName, Kind, Namespace, SourceFile, LineNumber FROM Components WHERE AnalysisId = $analysisId ORDER BY FullyQualifiedName;";
            command.Parameters.AddWithValue("$analysisId", analysisId);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var id = reader.GetString(0);
                var methods = new List<CodeMethod>();
                var properties = new List<CodeProperty>();
                var relationships = new List<TypeRelationship>();
                var references = new List<ComponentReference>();
                LoadComponentChildren(connection, analysisId, id, methods, properties, relationships, references);
                components.Add(new CodeComponent(
                    reader.GetString(1), reader.GetString(2), Enum.Parse<ComponentKind>(reader.GetString(3)),
                    reader.GetString(4), reader.GetString(5), reader.GetInt32(6), methods, properties, relationships)
                {
                    References = references
                });
            }
        }

        return components;
    }

    private static void LoadComponentChildren(
        SqliteConnection connection,
        long analysisId,
        string componentId,
        ICollection<CodeMethod> methods,
        ICollection<CodeProperty> properties,
        ICollection<TypeRelationship> relationships,
        ICollection<ComponentReference> references)
    {
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Name, Signature, LineNumber, IsSemanticallyResolved FROM Methods WHERE AnalysisId = $analysisId AND ComponentId = $componentId;";
            command.Parameters.AddWithValue("$analysisId", analysisId);
            command.Parameters.AddWithValue("$componentId", componentId);
            using var reader = command.ExecuteReader();
            while (reader.Read()) methods.Add(new CodeMethod(reader.GetString(0), reader.GetString(1), reader.GetInt32(2), reader.GetInt32(3) != 0));
        }

        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Name, TypeName, LineNumber, IsSemanticallyResolved FROM Properties WHERE AnalysisId = $analysisId AND ComponentId = $componentId;";
            command.Parameters.AddWithValue("$analysisId", analysisId);
            command.Parameters.AddWithValue("$componentId", componentId);
            using var reader = command.ExecuteReader();
            while (reader.Read()) properties.Add(new CodeProperty(reader.GetString(0), reader.GetString(1), reader.GetInt32(2), reader.GetInt32(3) != 0));
        }

        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT TypeName, RelationshipKind, SourceFile, LineNumber, IsSemanticallyResolved FROM TypeRelationships WHERE AnalysisId = $analysisId AND ComponentId = $componentId;";
            command.Parameters.AddWithValue("$analysisId", analysisId);
            command.Parameters.AddWithValue("$componentId", componentId);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                relationships.Add(new TypeRelationship(reader.GetString(0), reader.GetString(1), reader.GetInt32(3), reader.GetInt32(4) != 0)
                {
                    SourceFile = reader.IsDBNull(2) ? null : reader.GetString(2)
                });
            }
        }

        using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT TargetTypeName, RelationshipType, SourceFile, LineNumber, IsSemanticallyResolved FROM ComponentReferences WHERE AnalysisId = $analysisId AND ComponentId = $componentId;";
            command.Parameters.AddWithValue("$analysisId", analysisId);
            command.Parameters.AddWithValue("$componentId", componentId);
            using var reader = command.ExecuteReader();
            while (reader.Read()) references.Add(new ComponentReference(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetInt32(3), reader.GetInt32(4) != 0));
        }
    }

    private static IReadOnlyList<DependencyEdge> LoadDependencies(SqliteConnection connection, long analysisId)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT SourceComponentId, TargetComponentId, RelationshipType, SourceFile, LineNumber, IsSemanticallyResolved FROM Dependencies WHERE AnalysisId = $analysisId;";
        command.Parameters.AddWithValue("$analysisId", analysisId);
        using var reader = command.ExecuteReader();
        var edges = new List<DependencyEdge>();
        while (reader.Read()) edges.Add(new DependencyEdge(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetInt32(4), reader.GetInt32(5) != 0));
        return edges;
    }

    private static IReadOnlyList<SavedArchitectureFinding> LoadFindings(SqliteConnection connection, long analysisId)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Kind, Title, Explanation, AffectedComponentIdsJson, CyclePathJson FROM Findings WHERE AnalysisId = $analysisId ORDER BY FindingId;";
        command.Parameters.AddWithValue("$analysisId", analysisId);
        using var reader = command.ExecuteReader();
        var findings = new List<SavedArchitectureFinding>();
        while (reader.Read())
        {
            findings.Add(new SavedArchitectureFinding(
                reader.GetString(0), reader.GetString(1), reader.GetString(2),
                DeserializeList<string>(reader.GetString(3)), DeserializeList<string>(reader.GetString(4))));
        }

        return findings;
    }

    private static IReadOnlyList<AnalysisDiagnostic> LoadDiagnostics(SqliteConnection connection, long analysisId)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Severity, Message, SourceFile, LineNumber FROM Diagnostics WHERE AnalysisId = $analysisId ORDER BY DiagnosticId;";
        command.Parameters.AddWithValue("$analysisId", analysisId);
        using var reader = command.ExecuteReader();
        var diagnostics = new List<AnalysisDiagnostic>();
        while (reader.Read()) diagnostics.Add(new AnalysisDiagnostic(
            reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetInt32(3)));
        return diagnostics;
    }

    private static IReadOnlyList<string> LoadStrings(SqliteConnection connection, string sql, long analysisId)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$analysisId", analysisId);
        using var reader = command.ExecuteReader();
        var values = new List<string>();
        while (reader.Read()) values.Add(reader.GetString(0));
        return values;
    }

    private static SqliteCommand CreateCommand(SqliteConnection connection, SqliteTransaction transaction, string sql)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return command;
    }

    private static void AddNullable(SqliteCommand command, string name, object? value) =>
        command.Parameters.AddWithValue(name, value ?? DBNull.Value);

    private static string FormatDate(DateTimeOffset date) => date.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseDate(string date) => DateTimeOffset.Parse(date, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static IReadOnlyList<T> DeserializeList<T>(string json) =>
        JsonSerializer.Deserialize<List<T>>(json, JsonOptions) ?? [];
}
