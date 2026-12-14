using System.Windows;
using DualDesk.Host.Core;

namespace DualDesk.Server;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        var viewModel = new MainViewModel(
            new HyperVVirtualMachineManager(
                "DualDesk-Workspace",
                new HyperVPowerShellRunner()));
        DataContext = viewModel;
        Loaded += async (_, _) => await viewModel.InitializeAsync();
        Closed += async (_, _) => await viewModel.ShutdownControlAsync();
    }
}
