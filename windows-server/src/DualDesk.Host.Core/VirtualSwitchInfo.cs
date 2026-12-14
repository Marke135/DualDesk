namespace DualDesk.Host.Core;

public sealed record VirtualSwitchInfo(string Name, string SwitchType)
{
    public override string ToString() => $"{Name} ({SwitchType})";
}
