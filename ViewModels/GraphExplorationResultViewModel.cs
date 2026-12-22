using CodeMap.Helpers;
using CodeMap.Models;

namespace CodeMap.ViewModels;

public sealed class GraphExplorationResultViewModel
{
    public GraphExplorationResultViewModel(CodeComponent component, string description, Action<string> navigate)
    {
        Component = component;
        Description = description;
        NavigateCommand = new RelayCommand(() => navigate(component.Id));
    }

    public CodeComponent Component { get; }

    public string Description { get; }

    public RelayCommand NavigateCommand { get; }
}
