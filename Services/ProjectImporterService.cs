using System.IO;
using System.Windows;
using CodeMap.Models;
using Microsoft.Win32;

namespace CodeMap.Services;

public sealed class ProjectImporterService
{
    private static readonly HashSet<string> ExcludedDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", ".git", ".vs", ".idea", ".vscode", "packages", "node_modules",
        "TestResults", "artifacts", "coverage", "publish", "dist", "out", ".nuget"
    };

    public string? SelectProjectFolder()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select a C# project folder",
            Multiselect = false
        };

        var owner = Application.Current?.MainWindow;
        var selected = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        return selected == true ? dialog.FolderName : null;
    }

    public Task<ProjectImportResult> ImportAsync(
        string folderPath,
        IProgress<string>? progress,
        CancellationToken cancellationToken) =>
        Task.Run(() => DiscoverProject(folderPath, progress, cancellationToken), cancellationToken);

    private static ProjectImportResult DiscoverProject(
        string folderPath,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(folderPath))
        {
            throw new ArgumentException("Select a project folder before importing.", nameof(folderPath));
        }

        var rootPath = Path.GetFullPath(folderPath);
        if (!Directory.Exists(rootPath))
        {
            throw new DirectoryNotFoundException($"The selected folder does not exist: {rootPath}");
        }

        var sourceFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var projectFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var warnings = new List<string>();
        var pendingDirectories = new Stack<string>();
        pendingDirectories.Push(rootPath);

        while (pendingDirectories.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = pendingDirectories.Pop();
            progress?.Report($"Scanning {Path.GetRelativePath(rootPath, directory)}");

            try
            {
                foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var extension = Path.GetExtension(file);
                    if (extension.Equals(".cs", StringComparison.OrdinalIgnoreCase))
                    {
                        sourceFiles.Add(Path.GetFullPath(file));
                    }
                    else if (extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase) ||
                             extension.Equals(".sln", StringComparison.OrdinalIgnoreCase) ||
                             extension.Equals(".slnx", StringComparison.OrdinalIgnoreCase))
                    {
                        projectFiles.Add(Path.GetFullPath(file));
                    }
                }
            }
            catch (UnauthorizedAccessException exception)
            {
                warnings.Add($"Access denied while reading '{directory}': {exception.Message}");
            }
            catch (IOException exception)
            {
                warnings.Add($"Could not read '{directory}': {exception.Message}");
            }

            try
            {
                foreach (var childDirectory in Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var name = Path.GetFileName(childDirectory);
                    if (ExcludedDirectoryNames.Contains(name))
                    {
                        continue;
                    }

                    try
                    {
                        if ((File.GetAttributes(childDirectory) & FileAttributes.ReparsePoint) == 0)
                        {
                            pendingDirectories.Push(childDirectory);
                        }
                    }
                    catch (UnauthorizedAccessException exception)
                    {
                        warnings.Add($"Access denied while inspecting '{childDirectory}': {exception.Message}");
                    }
                    catch (IOException exception)
                    {
                        warnings.Add($"Could not inspect '{childDirectory}': {exception.Message}");
                    }
                }
            }
            catch (UnauthorizedAccessException exception)
            {
                warnings.Add($"Access denied while listing folders in '{directory}': {exception.Message}");
            }
            catch (IOException exception)
            {
                warnings.Add($"Could not list folders in '{directory}': {exception.Message}");
            }
        }

        if (sourceFiles.Count == 0)
        {
            warnings.Add("No C# source files were found in the selected folder.");
        }

        return new ProjectImportResult(
            rootPath,
            new DirectoryInfo(rootPath).Name,
            projectFiles.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray(),
            sourceFiles.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray(),
            warnings);
    }
}
