using System.Windows;
using CodeMap.ViewModels;

namespace CodeMap;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }
}