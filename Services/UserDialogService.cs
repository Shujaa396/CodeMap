using System.Windows;
using Microsoft.Win32;
using CodeMap.Models;

namespace CodeMap.Services;

public sealed class UserDialogService
{
    public string? SelectExportPath(string extension, string filter, string suggestedFileName)
    {
        var dialog = new SaveFileDialog
        {
            AddExtension = true,
            DefaultExt = extension,
            Filter = filter,
            FileName = suggestedFileName,
            OverwritePrompt = true,
            Title = "Export CodeMap analysis"
        };

        var owner = Application.Current?.MainWindow;
        var selected = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        return selected == true ? dialog.FileName : null;
    }

    public bool ConfirmRemoveProject(SavedProject project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var result = MessageBox.Show(
            Application.Current?.MainWindow,
            $"Remove '{project.ProjectName}' from CodeMap history?\n\nThis only removes the saved analysis. The source folder will not be deleted.\n\n{project.FolderPath}",
            "Remove saved project",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        return result == MessageBoxResult.Yes;
    }

    public void ShowInformation(string message, string title) =>
        MessageBox.Show(Application.Current?.MainWindow, message, title, MessageBoxButton.OK, MessageBoxImage.Information);
}
