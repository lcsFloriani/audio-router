using System.Windows;
using AudioRouter.ViewModels;

namespace AudioRouter;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Closing += OnClosing;
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // Dispose the ViewModel to clean up audio resources
        if (DataContext is MainViewModel vm)
        {
            vm.Dispose();
        }
    }
}
