using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;

namespace DualDesk.Server;

internal sealed class ProtectedControlStateStore
{
    private const int StateVersion = 1;
    private const int MaximumStateBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };

    private readonly string _path;
    private readonly IControlStateProtector _protector;

    public ProtectedControlStateStore(string path, IControlStateProtector protector)
    {
        _path = path ?? throw new ArgumentNullException(nameof(path));
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
    }

    public StoredControlState? Load()
    {
        if (!File.Exists(_path))
            return null;

        var fileInfo = new FileInfo(_path);
        if (fileInfo.Length is <= 0 or > MaximumStateBytes)
            throw new InvalidDataException("The saved DualDesk control state has an invalid size.");

        var protectedBytes = File.ReadAllBytes(_path);
        byte[]? clearBytes = null;
        try
        {
            clearBytes = _protector.Unprotect(protectedBytes);
            if (clearBytes.Length > MaximumStateBytes)
                throw new InvalidDataException("The saved DualDesk control state exceeds the size limit.");

            var state = JsonSerializer.Deserialize<SerializedControlState>(clearBytes, JsonOptions)
                ?? throw new InvalidDataException("The saved DualDesk control state is empty.");
            if (state.Version != StateVersion || state.CertificatePfx is not { Length: > 0 } ||
                state.Devices is null || state.Devices.Count > 1024)
                throw new InvalidDataException("The saved DualDesk control state is unsupported.");

            var certificateBytes = state.CertificatePfx;
            X509Certificate2 certificate;
            try
            {
                certificate = X509CertificateLoader.LoadPkcs12(
                    certificateBytes, null, X509KeyStorageFlags.EphemeralKeySet);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(certificateBytes);
            }
            if (!certificate.HasPrivateKey || certificate.NotAfter <= DateTime.Now)
            {
                certificate.Dispose();
                throw new InvalidDataException("The saved DualDesk TLS certificate is invalid or expired.");
            }

            try
            {
                ValidateDevices(state.Devices);
                return new StoredControlState(
                    certificate, state.Devices.Select(device => device.ToCredential()).ToArray());
            }
            catch
            {
                certificate.Dispose();
                throw;
            }
        }
        finally
        {
            if (clearBytes is not null)
                CryptographicOperations.ZeroMemory(clearBytes);
            CryptographicOperations.ZeroMemory(protectedBytes);
        }
    }

    public void Save(X509Certificate2 certificate, IEnumerable<PairedDeviceCredential> devices)
    {
        var pairedDevices = devices.ToArray();
        ValidateDevices(pairedDevices.Select(device =>
            new StoredDevice(device.Token, device.DeviceId, device.DeviceName)).ToArray());
        var certificateBytes = certificate.Export(X509ContentType.Pfx);
        byte[]? clearBytes = null;
        byte[]? protectedBytes = null;
        string? temporaryPath = null;
        try
        {
            var state = new SerializedControlState(
                StateVersion,
                certificateBytes,
                pairedDevices.Select(device => new StoredDevice(
                    device.Token, device.DeviceId, device.DeviceName)).ToList());
            clearBytes = JsonSerializer.SerializeToUtf8Bytes(state, JsonOptions);
            if (clearBytes.Length > MaximumStateBytes)
                throw new InvalidDataException("The DualDesk control state exceeds the size limit.");

            protectedBytes = _protector.Protect(clearBytes);
            var directory = Path.GetDirectoryName(_path)
                ?? throw new InvalidOperationException("The DualDesk state path has no parent directory.");
            Directory.CreateDirectory(directory);
            temporaryPath = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using (var stream = new FileStream(
                       temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(protectedBytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporaryPath, _path, overwrite: true);
        }
        finally
        {
            if (temporaryPath is not null && File.Exists(temporaryPath))
                File.Delete(temporaryPath);
            CryptographicOperations.ZeroMemory(certificateBytes);
            if (clearBytes is not null)
                CryptographicOperations.ZeroMemory(clearBytes);
            if (protectedBytes is not null)
                CryptographicOperations.ZeroMemory(protectedBytes);
        }
    }

    private static void ValidateDevices(IReadOnlyCollection<StoredDevice> devices)
    {
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        var deviceIds = new HashSet<Guid>();
        foreach (var device in devices)
        {
            if (device.Token is null || device.Token.Length != 43 ||
                device.Token.Any(character =>
                    !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_') ||
                device.DeviceId == Guid.Empty || device.DeviceName is null ||
                device.DeviceName.Trim().Length is 0 or > 64 ||
                !tokens.Add(device.Token) || !deviceIds.Add(device.DeviceId))
                throw new InvalidDataException("The saved DualDesk device list is invalid.");
        }
    }

    private sealed record SerializedControlState(
        int Version,
        byte[] CertificatePfx,
        List<StoredDevice> Devices);

    private sealed record StoredDevice(string Token, Guid DeviceId, string DeviceName)
    {
        public PairedDeviceCredential ToCredential() => new(Token, DeviceId, DeviceName);
    }
}

internal sealed record StoredControlState(
    X509Certificate2 Certificate,
    IReadOnlyList<PairedDeviceCredential> Devices);

internal sealed record PairedDeviceCredential(string Token, Guid DeviceId, string DeviceName);

public sealed record PairedDeviceInfo(Guid DeviceId, string DeviceName)
{
    public string DisplayName => $"{DeviceName} ({DeviceId.ToString("N")[..8]})";
}
