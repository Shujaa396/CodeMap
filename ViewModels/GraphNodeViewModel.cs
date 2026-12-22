using System.ComponentModel;
using System.Runtime.CompilerServices;
using CodeMap.Helpers;
using CodeMap.Models;

namespace CodeMap.ViewModels;

public sealed class GraphNodeViewModel : INotifyPropertyChanged
{
    private bool _isSelected;
    private bool _isHighlighted;
    private bool _isIncomingHighlighted;
    private bool _isOutgoingHighlighted;
    private bool _isAlgorithmHighlighted;

    public GraphNodeViewModel(CodeComponent component, double x, double y, Action<string> select)
    {
        Component = component;
        X = x;
        Y = y;
        SelectCommand = new RelayCommand(() => select(Component.Id));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public CodeComponent Component { get; }

    public string Id => Component.Id;

    public string Name => Component.Name;

    public string FullyQualifiedName => Component.FullyQualifiedName;

    public ComponentKind Kind => Component.Kind;

    public string Namespace => Component.Namespace;

    public string SourceFile => Component.SourceFile;

    public int LineNumber => Component.LineNumber;

    public double X { get; }

    public double Y { get; }

    public RelayCommand SelectCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool IsHighlighted
    {
        get => _isHighlighted;
        set => SetProperty(ref _isHighlighted, value);
    }

    public bool IsIncomingHighlighted
    {
        get => _isIncomingHighlighted;
        set => SetProperty(ref _isIncomingHighlighted, value);
    }

    public bool IsOutgoingHighlighted
    {
        get => _isOutgoingHighlighted;
        set => SetProperty(ref _isOutgoingHighlighted, value);
    }

    public bool IsAlgorithmHighlighted
    {
        get => _isAlgorithmHighlighted;
        set => SetProperty(ref _isAlgorithmHighlighted, value);
    }

    private void SetProperty(ref bool field, bool value, [CallerMemberName] string? propertyName = null)
    {
        if (field == value)
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
