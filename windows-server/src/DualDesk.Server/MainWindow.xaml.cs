using System.Windows;
using DualDesk.Host.Core;

namespace DualDesk.Server;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel(
            new HyperVVirtualMachineManager(
                "DualDesk-Workspace",
                new HyperVPowerShellRunner()));
    }
}
