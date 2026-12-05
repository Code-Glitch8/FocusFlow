namespace FocusFlow.Desktop.Views;

using System.Windows;
using FocusFlow.Desktop.ViewModels;
using Microsoft.Extensions.DependencyInjection;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    public MainWindow(MainWindowViewModel viewModel) : this()
    {
        DataContext = viewModel;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Initialize any window-specific logic
        if (DataContext is MainWindowViewModel vm)
        {
            vm.InitializeWindow(this);
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (DataContext is IDisposable disposable)
        {
            disposable.Dispose();
        }
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized && DataContext is MainWindowViewModel vm)
        {
            vm.OnMinimized();
        }
    }
}