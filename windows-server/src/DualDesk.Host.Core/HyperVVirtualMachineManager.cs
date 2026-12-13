using System.Text.Json;
using System.Text.RegularExpressions;

namespace DualDesk.Host.Core;

public sealed class HyperVVirtualMachineManager
{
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

    public Task<VirtualMachineStatus> StartAsync(CancellationToken cancellationToken = default) =>
        ExecuteAndReadStatusAsync(
            $"Start-VM -Name '{_vmName}' -ErrorAction Stop | Out-Null",
            cancellationToken);

    public Task<VirtualMachineStatus> StopAsync(CancellationToken cancellationToken = default) =>
        ExecuteAndReadStatusAsync(
            $"Stop-VM -Name '{_vmName}' -Confirm:$false -ErrorAction Stop | Out-Null",
            cancellationToken);

    private async Task<VirtualMachineStatus> ExecuteAndReadStatusAsync(
        string operation,
        CancellationToken cancellationToken)
    {
        var script = $$"""
            $ErrorActionPreference = 'Stop'
            Import-Module Hyper-V -ErrorAction Stop
            {{operation}}
            $vm = Get-VM -Name '{{_vmName}}' -ErrorAction Stop
            [pscustomobject]@{
                Name = [string]$vm.Name
                State = [string]$vm.State
                CpuUsagePercent = [int]$vm.CPUUsage
                MemoryAssignedBytes = [long]$vm.MemoryAssigned
                Status = [string]$vm.Status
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
            result.Status ?? string.Empty);
    }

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
    }
}
