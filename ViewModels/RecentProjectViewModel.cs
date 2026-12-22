using CodeMap.Helpers;
using CodeMap.Models;

namespace CodeMap.ViewModels;

public sealed class RecentProjectViewModel
{
    public RecentProjectViewModel(
        SavedProject project,
        Action<SavedProject> open,
        Action<SavedProject> refresh,
        Action<SavedProject> remove)
    {
        Project = project;
        OpenCommand = new RelayCommand(() => open(Project));
        RefreshCommand = new RelayCommand(() => refresh(Project));
        RemoveCommand = new RelayCommand(() => remove(Project));
    }

    public SavedProject Project { get; }

    public string ProjectName => Project.ProjectName;

    public string FolderPath => Project.FolderPath;

    public string LastAnalyzedText => $"Analyzed {Project.LastAnalyzedAt.ToLocalTime():MMM d, yyyy h:mm tt}";

    public string Summary => $"{Project.ComponentCount:N0} components · {Project.DependencyCount:N0} relationships";

    public RelayCommand OpenCommand { get; }

    public RelayCommand RefreshCommand { get; }

    public RelayCommand RemoveCommand { get; }
}
