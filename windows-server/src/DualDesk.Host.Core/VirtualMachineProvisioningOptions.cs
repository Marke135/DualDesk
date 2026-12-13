namespace DualDesk.Host.Core;

public sealed record VirtualMachineProvisioningOptions(
    string WindowsIsoPath,
    string VirtualMachineDirectory,
    string VirtualDiskPath,
    string VirtualSwitchName,
    int ProcessorCount,
    long StartupMemoryBytes,
    long MinimumMemoryBytes,
    long MaximumMemoryBytes,
    long VirtualDiskSizeBytes);
