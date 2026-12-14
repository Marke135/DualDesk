namespace DualDesk.Host.Core;

public sealed record VirtualMachineStatus(
    string Name,
    VirtualMachineState State,
    int CpuUsagePercent,
    long MemoryAssignedBytes,
    string Status,
    string? GuestIpAddress = null);
