using DualDesk.Host.Core;
using Xunit;

namespace DualDesk.Host.Core.Tests;

public sealed class HyperVProvisioningTests
{
    private const string CreatedVmJson =
        """{"Name":"DualDesk-Workspace","State":"Off","CpuUsagePercent":0,"MemoryAssignedBytes":4294967296,"Status":"Operating normally"}""";

    [Fact]
    public async Task CreateBuildsSecureGenerationTwoVmWithConfiguredResources()
    {
        var runner = new FakeCommandRunner(CreatedVmJson);
        var manager = new HyperVVirtualMachineManager("DualDesk-Workspace", runner);

        var status = await manager.CreateAsync(ValidOptions());

        Assert.Equal(VirtualMachineState.Off, status.State);
        Assert.Contains("New-VM -Name 'DualDesk-Workspace' -Generation 2", runner.Script);
        Assert.Contains("-Count 4", runner.Script);
        Assert.Contains("-DynamicMemoryEnabled $true", runner.Script);
        Assert.Contains("-SwitchName $switchName", runner.Script);
        Assert.Contains("New-Item -ItemType Directory -Path $diskDirectory", runner.Script);
        Assert.Contains("[System.IO.Path]::IsPathRooted($path)", runner.Script);
        Assert.Contains("-EnableSecureBoot On -SecureBootTemplate MicrosoftWindows", runner.Script);
        Assert.Contains("Set-VMFirmware -VMName 'DualDesk-Workspace' -FirstBootDevice $dvdDrive", runner.Script);
    }

    [Fact]
    public async Task CreateEscapesPowerShellQuotesInPathsAndSwitchName()
    {
        var runner = new FakeCommandRunner(CreatedVmJson);
        var manager = new HyperVVirtualMachineManager("DualDesk-Workspace", runner);
        var options = ValidOptions() with
        {
            WindowsIsoPath = "C:\\Images\\Windows' 11.iso",
            VirtualSwitchName = "LAN's switch"
        };

        await manager.CreateAsync(options);

        Assert.Contains("$isoPath = 'C:\\Images\\Windows'' 11.iso'", runner.Script);
        Assert.Contains("$switchName = 'LAN''s switch'", runner.Script);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65)]
    public async Task CreateRejectsInvalidProcessorCount(int processorCount)
    {
        var manager = new HyperVVirtualMachineManager(
            "DualDesk-Workspace", new FakeCommandRunner(CreatedVmJson));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => manager.CreateAsync(ValidOptions() with { ProcessorCount = processorCount }));
    }

    [Fact]
    public async Task CreateRejectsInvalidMemoryOrdering()
    {
        var manager = new HyperVVirtualMachineManager(
            "DualDesk-Workspace", new FakeCommandRunner(CreatedVmJson));

        await Assert.ThrowsAsync<ArgumentException>(
            () => manager.CreateAsync(ValidOptions() with
            {
                StartupMemoryBytes = 2L * 1024 * 1024 * 1024,
                MinimumMemoryBytes = 3L * 1024 * 1024 * 1024
            }));
    }

    [Fact]
    public async Task CreateRejectsVirtualDiskSmallerThan32GiB()
    {
        var manager = new HyperVVirtualMachineManager(
            "DualDesk-Workspace", new FakeCommandRunner(CreatedVmJson));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => manager.CreateAsync(ValidOptions() with { VirtualDiskSizeBytes = 31L * 1024 * 1024 * 1024 }));
    }

    private static VirtualMachineProvisioningOptions ValidOptions() =>
        new(
            WindowsIsoPath: "C:\\Images\\Windows.iso",
            VirtualMachineDirectory: "C:\\DualDesk\\VM",
            VirtualDiskPath: "C:\\DualDesk\\VM\\workspace.vhdx",
            VirtualSwitchName: "Default Switch",
            ProcessorCount: 4,
            StartupMemoryBytes: 4L * 1024 * 1024 * 1024,
            MinimumMemoryBytes: 2L * 1024 * 1024 * 1024,
            MaximumMemoryBytes: 8L * 1024 * 1024 * 1024,
            VirtualDiskSizeBytes: 64L * 1024 * 1024 * 1024);

    private sealed class FakeCommandRunner(string result) : IHyperVCommandRunner
    {
        public string Script { get; private set; } = string.Empty;

        public Task<string> ExecuteAsync(string script, CancellationToken cancellationToken)
        {
            Script = script;
            return Task.FromResult(result);
        }
    }
}
