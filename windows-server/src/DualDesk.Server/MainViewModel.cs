using System.ComponentModel;
using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using DualDesk.Host.Core;
using QRCoder;

namespace DualDesk.Server;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private const long OneGiB = 1024L * 1024 * 1024;
    private readonly HyperVVirtualMachineManager _manager;
    private readonly LocalControlServer _controlServer;
    private bool _isBusy;
    private string _vmName = "DualDesk-Workspace";
    private string _stateText = "Unknown";
    private string _cpuText = "Unavailable";
    private string _memoryText = "Unavailable";
    private string _guestIpText = "Not available";
    private string _hyperVStatus = "Not queried";
    private string _switchStatusText = "Virtual switches have not been queried.";
    private string _activityMessage = "The VM state has not been queried.";
    private string _errorMessage = string.Empty;
    private string _windowsIsoPath = string.Empty;
    private string _pairingCodeText = "Starting control service...";
    private string _controlEndpoint = "Not available";
    private string _controlServerStatus = "Starting";
    private ImageSource? _pairingQrCode;
    private int _processorCount = 4;
    private int _startupMemoryGiB = 4;
    private PairedDeviceInfo? _selectedPairedDevice;
    private VirtualSwitchInfo? _selectedVirtualSwitch;

    public MainViewModel(HyperVVirtualMachineManager manager)
    {
        _manager = manager;
        _controlServer = new LocalControlServer(manager);
        _controlServer.PairingCodeConsumed += () =>
            System.Windows.Application.Current.Dispatcher.BeginInvoke(
                new Action(() => PairingCodeText = "Paired — renew to add another device"));
        _controlServer.PairedDevicesChanged += () =>
            System.Windows.Application.Current.Dispatcher.BeginInvoke(
                new Action(RefreshPairedDevices));
        RefreshCommand = new RelayCommand(RefreshAsync);
        StartCommand = new RelayCommand(StartAsync, () => !_isBusy);
        RestartCommand = new RelayCommand(RestartAsync, () => !_isBusy);
        StopCommand = new RelayCommand(StopAsync, () => !_isBusy);
        CreateCommand = new RelayCommand(
            CreateAsync, () => !_isBusy && SelectedVirtualSwitch is not null);
        RefreshSwitchesCommand = new RelayCommand(RefreshSwitchesAsync, () => !_isBusy);
        BrowseIsoCommand = new RelayCommand(BrowseIsoAsync);
        RenewPairingCommand = new RelayCommand(RenewPairingCode);
        RevokeDeviceCommand = new RelayCommand(RevokeSelectedDeviceAsync,
            () => !_isBusy && SelectedPairedDevice is not null);
    }

    public string SwitchStatusText
    {
        get => _switchStatusText;
        private set => SetProperty(ref _switchStatusText, value);
    }

    public PairedDeviceInfo? SelectedPairedDevice
    {
        get => _selectedPairedDevice;
        set
        {
            SetProperty(ref _selectedPairedDevice, value);
            if (RevokeDeviceCommand is RelayCommand revoke)
                revoke.RaiseCanExecuteChanged();
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ICommand RefreshCommand { get; }
    public ICommand StartCommand { get; }
    public ICommand RestartCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand CreateCommand { get; }
    public ICommand RefreshSwitchesCommand { get; }
    public ICommand BrowseIsoCommand { get; }
    public ICommand RenewPairingCommand { get; }
    public ICommand RevokeDeviceCommand { get; }
    public ObservableCollection<PairedDeviceInfo> PairedDevices { get; } = [];
    public ObservableCollection<VirtualSwitchInfo> VirtualSwitches { get; } = [];

    public ImageSource? PairingQrCode
    {
        get => _pairingQrCode;
        private set => SetProperty(ref _pairingQrCode, value);
    }

    public string PairingCodeText
    {
        get => _pairingCodeText;
        private set => SetProperty(ref _pairingCodeText, value);
    }

    public string ControlEndpoint
    {
        get => _controlEndpoint;
        private set => SetProperty(ref _controlEndpoint, value);
    }

    public string ControlServerStatus
    {
        get => _controlServerStatus;
        private set => SetProperty(ref _controlServerStatus, value);
    }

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

    public string GuestIpText
    {
        get => _guestIpText;
        private set => SetProperty(ref _guestIpText, value);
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

    public VirtualSwitchInfo? SelectedVirtualSwitch
    {
        get => _selectedVirtualSwitch;
        set
        {
            if (!SetProperty(ref _selectedVirtualSwitch, value))
                return;
            if (CreateCommand is RelayCommand create)
                create.RaiseCanExecuteChanged();
        }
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

    public async Task InitializeAsync()
    {
        try
        {
            await _controlServer.StartAsync();
            PairingQrCode = CreateQrCode(_controlServer.PairingUri);
            PairingCodeText = FormatPairingCode(_controlServer.PairingCode);
            ControlEndpoint = _controlServer.PairingUri;
            ControlServerStatus = "HTTPS control listener is running";
            RefreshPairedDevices();
            await RefreshAsync();
        }
        catch (Exception exception)
        {
            ControlServerStatus = "Control listener unavailable";
            PairingCodeText = "Unavailable";
            ErrorMessage = exception.Message;
        }

        await RefreshSwitchesAsync();
    }

    public ValueTask ShutdownControlAsync() => _controlServer.DisposeAsync();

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

    private async Task RevokeSelectedDeviceAsync()
    {
        var selectedDevice = SelectedPairedDevice;
        if (selectedDevice is null)
            return;

        await RunOperationAsync(
            $"Revoking {selectedDevice.DeviceName}.",
            () =>
            {
                _controlServer.RevokePairedDevice(selectedDevice.DeviceId);
                RefreshPairedDevices();
                return Task.CompletedTask;
            });
    }

    private void RefreshPairedDevices()
    {
        var selectedDeviceId = SelectedPairedDevice?.DeviceId;
        PairedDevices.Clear();
        foreach (var device in _controlServer.GetPairedDevices())
            PairedDevices.Add(device);
        SelectedPairedDevice = PairedDevices.FirstOrDefault(
            device => device.DeviceId == selectedDeviceId) ?? PairedDevices.FirstOrDefault();
    }

    private Task RenewPairingCode()
    {
        if (string.IsNullOrEmpty(_controlServer.PairingUri))
        {
            ErrorMessage = "The secure control listener is not running.";
            return Task.CompletedTask;
        }

        _controlServer.RenewPairingCode();
        PairingCodeText = FormatPairingCode(_controlServer.PairingCode);
        ErrorMessage = string.Empty;
        ActivityMessage = "A new one-time pairing code is valid for five minutes.";
        return Task.CompletedTask;
    }

    private async Task RefreshSwitchesAsync()
    {
        _isBusy = true;
        RaiseCommandAvailability();
        try
        {
            var previousName = SelectedVirtualSwitch?.Name;
            var switches = await _manager.GetVirtualSwitchesAsync();
            VirtualSwitches.Clear();
            foreach (var virtualSwitch in switches)
                VirtualSwitches.Add(virtualSwitch);

            SelectedVirtualSwitch =
                VirtualSwitches.FirstOrDefault(item =>
                    string.Equals(item.Name, previousName, StringComparison.OrdinalIgnoreCase)) ??
                VirtualSwitches.FirstOrDefault(item =>
                    string.Equals(item.SwitchType, "External", StringComparison.OrdinalIgnoreCase)) ??
                VirtualSwitches.FirstOrDefault();

            SwitchStatusText = VirtualSwitches.Count == 0
                ? "No Hyper-V virtual switches were found. Create one before provisioning the VM."
                : $"{VirtualSwitches.Count} Hyper-V virtual switch(es) discovered. " +
                  "An external switch is usually needed for phone-to-guest LAN access.";
        }
        catch (Exception exception)
        {
            VirtualSwitches.Clear();
            SelectedVirtualSwitch = null;
            SwitchStatusText = $"Could not query Hyper-V virtual switches: {exception.Message}";
        }
        finally
        {
            _isBusy = false;
            RaiseCommandAvailability();
        }
    }

    private static ImageSource CreateQrCode(string content)
    {
        using var generator = new QRCodeGenerator();
        using var qrData = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.Q);
        var imageBytes = new PngByteQRCode(qrData).GetGraphic(8);
        using var stream = new MemoryStream(imageBytes);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static string FormatPairingCode(string code) =>
        string.IsNullOrEmpty(code) ? "Unavailable" : string.Join(" ", code.ToCharArray());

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

        var selectedSwitch = SelectedVirtualSwitch;
        if (selectedSwitch is null)
        {
            SwitchStatusText = "Select an available Hyper-V virtual switch before provisioning.";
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
                    selectedSwitch.Name,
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
        GuestIpText = status.GuestIpAddress ?? "Not available";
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
        if (RefreshSwitchesCommand is RelayCommand refreshSwitches)
            refreshSwitches.RaiseCanExecuteChanged();
        if (RevokeDeviceCommand is RelayCommand revoke)
            revoke.RaiseCanExecuteChanged();
    }

    private bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }
}
