using System.Security.Cryptography;

namespace DualDesk.Server;

internal interface IControlStateProtector
{
    byte[] Protect(byte[] clearBytes);
    byte[] Unprotect(byte[] protectedBytes);
}

internal sealed class CurrentUserDpapiProtector : IControlStateProtector
{
    private static readonly byte[] Entropy =
        "DualDesk local control state v1"u8.ToArray();

    public byte[] Protect(byte[] clearBytes)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Windows DPAPI is required for server state protection.");
        return ProtectedData.Protect(clearBytes, Entropy, DataProtectionScope.CurrentUser);
    }

    public byte[] Unprotect(byte[] protectedBytes)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Windows DPAPI is required for server state protection.");
        return ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
    }
}
