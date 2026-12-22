using CodeMap.Helpers;
using CodeMap.Models;

namespace CodeMap.ViewModels;

public sealed class RelatedComponentViewModel
{
    public RelatedComponentViewModel(CodeComponent component, string relationshipType, Action<string> select)
    {
        Component = component;
        RelationshipType = relationshipType;
        NavigateCommand = new RelayCommand(() => select(component.Id));
    }

    public CodeComponent Component { get; }

    public string RelationshipType { get; }

    public RelayCommand NavigateCommand { get; }
}
