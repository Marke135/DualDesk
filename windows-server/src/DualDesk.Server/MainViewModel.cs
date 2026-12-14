using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.Win32;
using DualDesk.Host.Core;

namespace DualDesk.Server;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private const long OneGiB = 1024L * 1024 * 1024;
    private readonly HyperVVirtualMachineManager _manager;
    private bool _isBusy;
    private string _vmName = "DualDesk-Workspace";
    private string _stateText = "Unknown";
    private string _cpuText = "Unavailable";
    private string _memoryText = "Unavailable";
    private string _hyperVStatus = "Not queried";
    private string _activityMessage = "The VM state has not been queried.";
    private string _errorMessage = string.Empty;
    private string _windowsIsoPath = string.Empty;
    private string _virtualSwitchName = "Default Switch";
    private int _processorCount = 4;
    private int _startupMemoryGiB = 4;

    public MainViewModel(HyperVVirtualMachineManager manager)
    {
        _manager = manager;
        RefreshCommand = new RelayCommand(RefreshAsync);
        StartCommand = new RelayCommand(StartAsync, () => !_isBusy);
        RestartCommand = new RelayCommand(RestartAsync, () => !_isBusy);
        StopCommand = new RelayCommand(StopAsync, () => !_isBusy);
        CreateCommand = new RelayCommand(CreateAsync, () => !_isBusy);
        BrowseIsoCommand = new RelayCommand(BrowseIsoAsync);
        _ = RefreshAsync();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ICommand RefreshCommand { get; }
    public ICommand StartCommand { get; }
    public ICommand RestartCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand CreateCommand { get; }
    public ICommand BrowseIsoCommand { get; }

    public string VmName
    {
        get => _vmName;
        private set => SetProperty(ref _vmName, value);
    }

    public string StateText
    {
        get => _stateText;
        private set => SetProperty(ref _stateText, value);
    }

    public string CpuText
    {
        get => _cpuText;
        private set => SetProperty(ref _cpuText, value);
    }

    public string MemoryText
    {
        get => _memoryText;
        private set => SetProperty(ref _memoryText, value);
    }

    public string HyperVStatus
    {
        get => _hyperVStatus;
        private set => SetProperty(ref _hyperVStatus, value);
    }

    public string ActivityMessage
    {
        get => _activityMessage;
        private set => SetProperty(ref _activityMessage, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public string WindowsIsoPath
    {
        get => _windowsIsoPath;
        set => SetProperty(ref _windowsIsoPath, value);
    }

    public string VirtualSwitchName
    {
        get => _virtualSwitchName;
        set => SetProperty(ref _virtualSwitchName, value);
    }

    public int ProcessorCount
    {
        get => _processorCount;
        set => SetProperty(ref _processorCount, value);
    }

    public int StartupMemoryGiB
    {
        get => _startupMemoryGiB;
        set => SetProperty(ref _startupMemoryGiB, value);
    }

    private Task BrowseIsoAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select a licensed Windows installation ISO",
            Filter = "Windows ISO (*.iso)|*.iso",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() == true)
            WindowsIsoPath = dialog.FileName;
        return Task.CompletedTask;
    }

    private async Task RefreshAsync()
    {
        await RunOperationAsync(
            "Refreshing VM state.",
            async () => ApplyStatus(await _manager.GetStatusAsync()));
    }

    private async Task StartAsync()
    {
        await RunOperationAsync(
            "Starting VM.",
            async () => ApplyStatus(await _manager.StartAsync()));
    }

    private async Task StopAsync()
    {
        await RunOperationAsync(
            "Requesting graceful VM shutdown.",
            async () => ApplyStatus(await _manager.StopAsync()));
    }

    private async Task RestartAsync()
    {
        await RunOperationAsync(
            "Restarting VM.",
            async () => ApplyStatus(await _manager.RestartAsync()));
    }

    private async Task CreateAsync()
    {
        if (string.IsNullOrWhiteSpace(WindowsIsoPath))
        {
            ErrorMessage = "Select a Windows installation ISO first.";
            return;
        }

        if (_processorCount is < 1 or > 64)
        {
            ErrorMessage = "Processor count must be between 1 and 64.";
            return;
        }

        if (_startupMemoryGiB < 2)
        {
            ErrorMessage = "Startup memory must be at least 2 GiB.";
            return;
        }

        var vmDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "DualDesk",
            "VM");
        var diskPath = Path.Combine(vmDirectory, "workspace.vhdx");

        await RunOperationAsync(
            "Creating the DualDesk Gen-2 VM. Windows installation will start after the VM is defined.",
            async () => ApplyStatus(await _manager.CreateAsync(
                new VirtualMachineProvisioningOptions(
                    WindowsIsoPath,
                    vmDirectory,
                    diskPath,
                    VirtualSwitchName,
                    ProcessorCount,
                    (long)StartupMemoryGiB * OneGiB,
                    2L * OneGiB,
                    Math.Max((long)StartupMemoryGiB, 8L) * OneGiB,
                    64L * OneGiB))));
    }

    private async Task RunOperationAsync(string activity, Func<Task> operation)
    {
        _isBusy = true;
        RaiseCommandAvailability();
        ErrorMessage = string.Empty;
        ActivityMessage = activity;
        try
        {
            await operation();
            if (string.IsNullOrEmpty(ErrorMessage))
                ActivityMessage = "Last operation completed. " + activity;
        }
        catch (Exception exception)
        {
            ErrorMessage = exception.Message;
            ActivityMessage = "Operation failed.";
        }
        finally
        {
            _isBusy = false;
            RaiseCommandAvailability();
        }
    }

    private void ApplyStatus(VirtualMachineStatus status)
    {
        VmName = status.Name;
        StateText = status.State.ToString();
        CpuText = status.CpuUsagePercent + "%";
        MemoryText = status.MemoryAssignedBytes > 0
            ? $"{status.MemoryAssignedBytes / OneGiB:F1} GiB"
            : "0 GiB";
        HyperVStatus = string.IsNullOrWhiteSpace(status.Status)
            ? "No Hyper-V status"
            : status.Status;
    }

    private void RaiseCommandAvailability()
    {
        if (RefreshCommand is RelayCommand refresh)
            refresh.RaiseCanExecuteChanged();
        if (StartCommand is RelayCommand start)
            start.RaiseCanExecuteChanged();
        if (RestartCommand is RelayCommand restart)
            restart.RaiseCanExecuteChanged();
        if (StopCommand is RelayCommand stop)
            stop.RaiseCanExecuteChanged();
        if (CreateCommand is RelayCommand create)
            create.RaiseCanExecuteChanged();
    }

    private void SetProperty<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
