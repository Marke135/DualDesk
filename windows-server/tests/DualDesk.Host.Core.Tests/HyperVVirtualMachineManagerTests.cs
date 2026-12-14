using DualDesk.Host.Core;
using Xunit;

namespace DualDesk.Host.Core.Tests;

public sealed class HyperVVirtualMachineManagerTests
{
    private const string RunningVmJson =
        """{"Name":"DualDesk-Workspace","State":"Running","CpuUsagePercent":12,"MemoryAssignedBytes":4294967296,"Status":"Operating normally","GuestIpAddress":"192.168.1.24"}""";

    [Fact]
    public async Task GetStatusMapsHyperVStatus()
    {
        var runner = new FakeCommandRunner(RunningVmJson);
        var manager = new HyperVVirtualMachineManager("DualDesk-Workspace", runner);

        var status = await manager.GetStatusAsync();

        Assert.Equal("DualDesk-Workspace", status.Name);
        Assert.Equal(VirtualMachineState.Running, status.State);
        Assert.Equal(12, status.CpuUsagePercent);
        Assert.Equal(4294967296, status.MemoryAssignedBytes);
        Assert.Equal("192.168.1.24", status.GuestIpAddress);
        Assert.Contains("Get-VMNetworkAdapter", runner.Script);
    }

    [Fact]
    public async Task GetVirtualSwitchesReturnsDiscoveredNamesAndTypes()
    {
        var runner = new FakeCommandRunner(
            """[{"Name":"Private Lab","SwitchType":"Private"},{"Name":"LAN","SwitchType":"External"}]""");
        var manager = new HyperVVirtualMachineManager("DualDesk-Workspace", runner);

        var switches = await manager.GetVirtualSwitchesAsync();

        Assert.Equal(new[] { "LAN", "Private Lab" }, switches.Select(item => item.Name));
        Assert.Equal("External", switches[0].SwitchType);
        Assert.Contains("Get-VMSwitch", runner.Script);
    }

    [Fact]
    public async Task GetVirtualSwitchesHandlesOneAndNoResults()
    {
        var singleRunner = new FakeCommandRunner(
            """{"Name":"Default Switch","SwitchType":"Internal"}""");
        var manager = new HyperVVirtualMachineManager("DualDesk-Workspace", singleRunner);
        var single = await manager.GetVirtualSwitchesAsync();

        Assert.Single(single);
        Assert.Equal("Default Switch", single[0].Name);

        var emptyRunner = new FakeCommandRunner("[]");
        var emptyManager = new HyperVVirtualMachineManager("DualDesk-Workspace", emptyRunner);
        Assert.Empty(await emptyManager.GetVirtualSwitchesAsync());
    }

    [Fact]
    public async Task StartRunsTheNamedVmAndReturnsItsStatus()
    {
        var runner = new FakeCommandRunner(RunningVmJson);
        var manager = new HyperVVirtualMachineManager("DualDesk-Workspace", runner);

        await manager.StartAsync();

        Assert.Contains("Start-VM -Name 'DualDesk-Workspace'", runner.Script);
        Assert.Contains("Get-VM -Name 'DualDesk-Workspace'", runner.Script);
    }

    [Fact]
    public async Task StopRequestsGracefulShutdownRatherThanPowerOff()
    {
        var runner = new FakeCommandRunner(RunningVmJson);
        var manager = new HyperVVirtualMachineManager("DualDesk-Workspace", runner);

        await manager.StopAsync();

        Assert.Contains("Stop-VM -Name 'DualDesk-Workspace' -Confirm:$false", runner.Script);
        Assert.DoesNotContain("-TurnOff", runner.Script);
        Assert.DoesNotContain("-Force", runner.Script);
    }

    [Fact]
    public async Task RestartUsesTheNamedVmWithoutAForcefulPowerOff()
    {
        var runner = new FakeCommandRunner(RunningVmJson);
        var manager = new HyperVVirtualMachineManager("DualDesk-Workspace", runner);

        await manager.RestartAsync();

        Assert.Contains("Restart-VM -Name 'DualDesk-Workspace'", runner.Script);
        Assert.Contains("-Confirm:$false", runner.Script);
        Assert.DoesNotContain("-TurnOff", runner.Script);
        Assert.DoesNotContain("-Force", runner.Script);
    }

    [Theory]
    [InlineData("bad'; Start-VM")]
    [InlineData("*")]
    [InlineData("")]
    public void RejectsInvalidVmNames(string vmName)
    {
        Assert.ThrowsAny<ArgumentException>(
            () => new HyperVVirtualMachineManager(vmName, new FakeCommandRunner(RunningVmJson)));
    }

    [Fact]
    public async Task UnknownHyperVStateIsNotReportedAsRunning()
    {
        var runner = new FakeCommandRunner(
            """{"Name":"DualDesk-Workspace","State":"UnexpectedState","CpuUsagePercent":0,"MemoryAssignedBytes":0,"Status":"Unknown"}""");
        var manager = new HyperVVirtualMachineManager("DualDesk-Workspace", runner);

        var status = await manager.GetStatusAsync();

        Assert.Equal(VirtualMachineState.Unknown, status.State);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.12.1")]
    [InlineData("2001:db8::4")]
    [InlineData("999.1.1.1")]
    public async Task InvalidGuestAddressesAreNotExposedToClients(string guestAddress)
    {
        var runner = new FakeCommandRunner(
            $$"""{"Name":"DualDesk-Workspace","State":"Running","CpuUsagePercent":0,"MemoryAssignedBytes":0,"Status":"OK","GuestIpAddress":"{{guestAddress}}"}""");
        var manager = new HyperVVirtualMachineManager("DualDesk-Workspace", runner);

        var status = await manager.GetStatusAsync();

        Assert.Null(status.GuestIpAddress);
    }

    [Fact]
    public async Task PowerShellRunnerRejectsNonWindowsHosts()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var runner = new HyperVPowerShellRunner();
        await Assert.ThrowsAsync<PlatformNotSupportedException>(
            () => runner.ExecuteAsync("Get-VM", CancellationToken.None));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void PowerShellRunnerRequiresPositiveTimeout(double seconds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new HyperVPowerShellRunner(TimeSpan.FromSeconds(seconds)));
    }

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
