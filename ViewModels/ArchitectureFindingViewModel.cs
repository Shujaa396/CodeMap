using CodeMap.Helpers;

namespace CodeMap.ViewModels;

public sealed class ArchitectureFindingViewModel
{
    public ArchitectureFindingViewModel(
        string title,
        string explanation,
        string affectedComponents,
        IReadOnlyCollection<string> componentIds,
        Action<IReadOnlyCollection<string>> navigate,
        IReadOnlyCollection<string>? cyclePath = null)
    {
        Title = title;
        Explanation = explanation;
        AffectedComponents = affectedComponents;
        ComponentIds = componentIds.ToArray();
        CyclePath = cyclePath?.ToArray() ?? [];
        NavigateCommand = new RelayCommand(() => navigate(ComponentIds));
    }

    public string Title { get; }

    public string Explanation { get; }

    public string AffectedComponents { get; }

    public IReadOnlyCollection<string> ComponentIds { get; }

    public IReadOnlyCollection<string> CyclePath { get; }

    public RelayCommand NavigateCommand { get; }
}
