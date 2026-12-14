using System.Text.Json;
using System.Text.RegularExpressions;

namespace DualDesk.Host.Core;

public sealed class HyperVVirtualMachineManager
{
    private const long OneGigabyte = 1024L * 1024 * 1024;
    private const long MinimumDiskSize = 32L * OneGigabyte;
    private static readonly Regex ValidVmName = new(
        "^[A-Za-z0-9][A-Za-z0-9 ._-]{0,99}$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly string _vmName;
    private readonly IHyperVCommandRunner _commandRunner;

    public HyperVVirtualMachineManager(string vmName, IHyperVCommandRunner commandRunner)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(vmName);
        ArgumentNullException.ThrowIfNull(commandRunner);

        if (!ValidVmName.IsMatch(vmName))
        {
            throw new ArgumentException(
                "VM names may contain only letters, numbers, spaces, dots, underscores, and hyphens.",
                nameof(vmName));
        }

        _vmName = vmName;
        _commandRunner = commandRunner;
    }

    public Task<VirtualMachineStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
        ExecuteAndReadStatusAsync("", cancellationToken);

    public async Task<IReadOnlyList<VirtualSwitchInfo>> GetVirtualSwitchesAsync(
        CancellationToken cancellationToken = default)
    {
        const string script = """
            $ErrorActionPreference = 'Stop'
            Import-Module Hyper-V -ErrorAction Stop
            $switches = @(Get-VMSwitch -ErrorAction Stop | Select-Object Name, SwitchType)
            ConvertTo-Json -InputObject $switches -Compress
            """;

        var json = await _commandRunner.ExecuteAsync(script, cancellationToken)
            .ConfigureAwait(false);
        return ParseVirtualSwitches(json);
    }

    public Task<VirtualMachineStatus> StartAsync(CancellationToken cancellationToken = default) =>
        ExecuteAndReadStatusAsync(
            $"Start-VM -Name '{_vmName}' -ErrorAction Stop | Out-Null",
            cancellationToken);

    public Task<VirtualMachineStatus> StopAsync(CancellationToken cancellationToken = default) =>
        ExecuteAndReadStatusAsync(
            $"Stop-VM -Name '{_vmName}' -Confirm:$false -ErrorAction Stop | Out-Null",
            cancellationToken);

    public Task<VirtualMachineStatus> RestartAsync(CancellationToken cancellationToken = default) =>
        ExecuteAndReadStatusAsync(
            $"Restart-VM -Name '{_vmName}' -Confirm:$false -ErrorAction Stop | Out-Null",
            cancellationToken);

    public Task<VirtualMachineStatus> CreateAsync(
        VirtualMachineProvisioningOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateProvisioningOptions(options);

        var isoPath = PowerShellLiteral(options.WindowsIsoPath);
        var vmDirectory = PowerShellLiteral(options.VirtualMachineDirectory);
        var diskPath = PowerShellLiteral(options.VirtualDiskPath);
        var switchName = PowerShellLiteral(options.VirtualSwitchName);
        var memoryStartup = options.StartupMemoryBytes;
        var memoryMinimum = options.MinimumMemoryBytes;
        var memoryMaximum = options.MaximumMemoryBytes;
        var diskSize = options.VirtualDiskSizeBytes;
        var processorCount = options.ProcessorCount;

        var operation = $$"""
            $isoPath = '{{isoPath}}'
            $vmDirectory = '{{vmDirectory}}'
            $diskPath = '{{diskPath}}'
            $diskDirectory = Split-Path -Parent $diskPath
            $switchName = '{{switchName}}'
            foreach ($path in @($isoPath, $vmDirectory, $diskPath)) {
                if (-not [System.IO.Path]::IsPathRooted($path)) {
                    throw "Provisioning paths must be fully qualified: $path"
                }
            }
            if (-not (Test-Path -LiteralPath $isoPath -PathType Leaf)) {
                throw "Windows installation ISO was not found: $isoPath"
            }
            if (Get-VM -Name '{{_vmName}}' -ErrorAction SilentlyContinue) {
                throw "A Hyper-V VM named '{{_vmName}}' already exists."
            }
            if (Test-Path -LiteralPath $diskPath) {
                throw "The target virtual disk already exists: $diskPath"
            }
            Get-VMSwitch -Name $switchName -ErrorAction Stop | Out-Null

            $createdVm = $null
            try {
                New-Item -ItemType Directory -Path $vmDirectory -Force -ErrorAction Stop | Out-Null
                New-Item -ItemType Directory -Path $diskDirectory -Force -ErrorAction Stop | Out-Null
                $createdVm = New-VM -Name '{{_vmName}}' -Generation 2 `
                    -MemoryStartupBytes {{memoryStartup}} -Path $vmDirectory `
                    -NewVHDPath $diskPath -NewVHDSizeBytes {{diskSize}} -ErrorAction Stop
                Set-VMProcessor -VMName '{{_vmName}}' -Count {{processorCount}} -ErrorAction Stop | Out-Null
                Set-VMMemory -VMName '{{_vmName}}' -DynamicMemoryEnabled $true `
                    -StartupBytes {{memoryStartup}} -MinimumBytes {{memoryMinimum}} `
                    -MaximumBytes {{memoryMaximum}} -ErrorAction Stop | Out-Null
                $networkAdapter = Get-VMNetworkAdapter -VMName '{{_vmName}}' -ErrorAction Stop
                Connect-VMNetworkAdapter -VMNetworkAdapter $networkAdapter `
                    -SwitchName $switchName -ErrorAction Stop | Out-Null
                $dvdDrive = Get-VMDvdDrive -VMName '{{_vmName}}' -ErrorAction SilentlyContinue
                if (-not $dvdDrive) {
                    $dvdDrive = Add-VMDvdDrive -VMName '{{_vmName}}' -ErrorAction Stop
                }
                Set-VMDvdDrive -VMDvdDrive $dvdDrive -Path $isoPath -ErrorAction Stop | Out-Null
                Set-VMFirmware -VMName '{{_vmName}}' -FirstBootDevice $dvdDrive `
                    -EnableSecureBoot On -SecureBootTemplate MicrosoftWindows -ErrorAction Stop | Out-Null
            }
            catch {
                if ($createdVm) {
                    Remove-VM -VM $createdVm -Force -ErrorAction SilentlyContinue
                }
                if (Test-Path -LiteralPath $diskPath) {
                    Remove-Item -LiteralPath $diskPath -Force -ErrorAction SilentlyContinue
                }
                throw
            }
            """;

        return ExecuteAndReadStatusAsync(operation, cancellationToken);
    }

    private async Task<VirtualMachineStatus> ExecuteAndReadStatusAsync(
        string operation,
        CancellationToken cancellationToken)
    {
        var script = $$"""
            $ErrorActionPreference = 'Stop'
            Import-Module Hyper-V -ErrorAction Stop
            {{operation}}
            $vm = Get-VM -Name '{{_vmName}}' -ErrorAction Stop
            $guestIpAddress = Get-VMNetworkAdapter -VMName $vm.Name -ErrorAction SilentlyContinue |
                ForEach-Object { $_.IPAddresses } |
                Where-Object {
                    $_ -match '^(?:(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9]?[0-9])\.){3}(?:25[0-5]|2[0-4][0-9]|1[0-9]{2}|[1-9]?[0-9])$' -and
                    $_ -notlike '169.254.*' -and $_ -notlike '127.*'
                } |
                Select-Object -First 1
            [pscustomobject]@{
                Name = [string]$vm.Name
                State = [string]$vm.State
                CpuUsagePercent = [int]$vm.CPUUsage
                MemoryAssignedBytes = [long]$vm.MemoryAssigned
                Status = [string]$vm.Status
                GuestIpAddress = [string]$guestIpAddress
            } | ConvertTo-Json -Compress
            """;

        var json = await _commandRunner.ExecuteAsync(script, cancellationToken)
            .ConfigureAwait(false);
        var result = JsonSerializer.Deserialize<HyperVStatusDto>(json, JsonOptions)
            ?? throw new InvalidOperationException("Hyper-V returned an empty VM status.");

        if (string.IsNullOrWhiteSpace(result.Name))
        {
            throw new InvalidOperationException("Hyper-V returned a VM status without a name.");
        }

        return new VirtualMachineStatus(
            result.Name,
            ParseState(result.State),
            result.CpuUsagePercent,
            result.MemoryAssignedBytes,
            result.Status ?? string.Empty,
            ParseGuestIpAddress(result.GuestIpAddress));
    }

    private static void ValidateProvisioningOptions(VirtualMachineProvisioningOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(options.WindowsIsoPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.VirtualMachineDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.VirtualDiskPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.VirtualSwitchName);

        if (options.ProcessorCount is < 1 or > 64)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options), "Processor count must be between 1 and 64.");
        }

        if (options.MinimumMemoryBytes < OneGigabyte ||
            options.StartupMemoryBytes < options.MinimumMemoryBytes ||
            options.MaximumMemoryBytes < options.StartupMemoryBytes)
        {
            throw new ArgumentException(
                "Memory must be at least 1 GiB and satisfy minimum <= startup <= maximum.",
                nameof(options));
        }

        if (options.VirtualDiskSizeBytes < MinimumDiskSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options), "The virtual disk must be at least 32 GiB.");
        }
    }

    private static string PowerShellLiteral(string value) => value.Replace("'", "''");

    private static IReadOnlyList<VirtualSwitchInfo> ParseVirtualSwitches(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        VirtualSwitchDto[] switches = root.ValueKind switch
        {
            JsonValueKind.Array =>
                JsonSerializer.Deserialize<VirtualSwitchDto[]>(json, JsonOptions) ?? [],
            JsonValueKind.Object =>
                [JsonSerializer.Deserialize<VirtualSwitchDto>(json, JsonOptions)
                 ?? throw new InvalidOperationException("Hyper-V returned an empty virtual switch.")],
            JsonValueKind.Null => [],
            _ => throw new InvalidOperationException(
                "Hyper-V returned virtual switches in an unsupported JSON format.")
        };

        return switches
            .Select(item => item ?? throw new InvalidOperationException(
                "Hyper-V returned a null virtual switch entry."))
            .Select(item =>
            {
                if (string.IsNullOrWhiteSpace(item.Name) ||
                    string.IsNullOrWhiteSpace(item.SwitchType))
                {
                    throw new InvalidOperationException(
                        "Hyper-V returned a virtual switch without a name or switch type.");
                }

                return new VirtualSwitchInfo(item.Name, item.SwitchType);
            })
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string? ParseGuestIpAddress(string? address) =>
        System.Net.IPAddress.TryParse(address, out var parsed) &&
        parsed.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
        !System.Net.IPAddress.IsLoopback(parsed) &&
        !parsed.ToString().StartsWith("169.254.", StringComparison.Ordinal)
            ? parsed.ToString()
            : null;

    private static VirtualMachineState ParseState(string? state) =>
        Enum.TryParse<VirtualMachineState>(state, ignoreCase: true, out var parsed)
            ? parsed
            : VirtualMachineState.Unknown;

    private sealed class HyperVStatusDto
    {
        public string? Name { get; init; }
        public string? State { get; init; }
        public int CpuUsagePercent { get; init; }
        public long MemoryAssignedBytes { get; init; }
        public string? Status { get; init; }
        public string? GuestIpAddress { get; init; }
    }

    private sealed class VirtualSwitchDto
    {
        public string? Name { get; init; }
        public string? SwitchType { get; init; }
    }
}
