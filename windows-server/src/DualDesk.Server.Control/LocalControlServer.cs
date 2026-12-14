using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using DualDesk.Host.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using System.Threading.RateLimiting;

namespace DualDesk.Server;

public sealed class LocalControlServer : IAsyncDisposable
{
    public const int DefaultPort = 47821;
    private const int PairingWindowMinutes = 5;
    private const int MaximumPairingAttempts = 5;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };

    private readonly HyperVVirtualMachineManager _vmManager;
    private readonly IPAddress? _configuredHostAddress;
    private readonly int _configuredPort;
    private readonly ProtectedControlStateStore _stateStore;
    private readonly ConcurrentDictionary<string, PairedDeviceCredential> _devices =
        new(StringComparer.Ordinal);
    private readonly object _pairingLock = new();
    private readonly object _stateLock = new();
    private WebApplication? _application;
    private X509Certificate2? _certificate;
    private string? _pairingCode;
    private DateTimeOffset _pairingCodeExpiresAt;
    private int _pairingAttempts;

    public LocalControlServer(
        HyperVVirtualMachineManager vmManager,
        int port = DefaultPort,
        IPAddress? hostAddress = null)
        : this(vmManager, port, hostAddress, null, new CurrentUserDpapiProtector())
    {
    }

    internal LocalControlServer(
        HyperVVirtualMachineManager vmManager,
        int port,
        IPAddress? hostAddress,
        string? stateFilePath,
        IControlStateProtector? stateProtector)
    {
        _vmManager = vmManager ?? throw new ArgumentNullException(nameof(vmManager));
        if (port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(port));
        _configuredPort = port;
        _configuredHostAddress = hostAddress;
        var defaultStatePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DualDesk",
            "control-state.dat");
        _stateStore = new ProtectedControlStateStore(
            stateFilePath ?? defaultStatePath,
            stateProtector ?? new CurrentUserDpapiProtector());
    }

    public int Port { get; private set; } = DefaultPort;
    public string PairingCode { get; private set; } = string.Empty;
    public string PairingUri { get; private set; } = string.Empty;
    public string CertificateFingerprint { get; private set; } = string.Empty;
    public event Action? PairingCodeConsumed;
    public event Action? PairedDevicesChanged;

    public IReadOnlyList<PairedDeviceInfo> GetPairedDevices() =>
        _devices.Values
            .Select(device => new PairedDeviceInfo(device.DeviceId, device.DeviceName))
            .OrderBy(device => device.DeviceName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(device => device.DeviceId)
            .ToArray();

    public void RevokePairedDevice(Guid deviceId)
    {
        lock (_stateLock)
        {
            var entry = _devices.FirstOrDefault(pair => pair.Value.DeviceId == deviceId);
            if (entry.Key is null || !_devices.TryRemove(entry.Key, out var removedDevice))
                throw new KeyNotFoundException("The selected device is no longer paired.");

            try
            {
                PersistState();
            }
            catch
            {
                _devices.TryAdd(entry.Key, removedDevice);
                throw;
            }
        }
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_application is not null)
            throw new InvalidOperationException("The control server is already running.");

        var hostAddress = _configuredHostAddress ?? GetLanAddress();
        Port = _configuredPort;
        _devices.Clear();
        var savedState = _stateStore.Load();
        var certificate = savedState?.Certificate ?? CreateCertificate(hostAddress);
        if (savedState is null)
        {
            try
            {
                _stateStore.Save(certificate, Array.Empty<PairedDeviceCredential>());
            }
            catch
            {
                certificate.Dispose();
                throw;
            }
        }
        else
        {
            foreach (var device in savedState.Devices)
                _devices.TryAdd(device.Token, device);
        }
        _certificate = certificate;
        CertificateFingerprint = Convert.ToHexString(
            certificate.GetCertHash(HashAlgorithmName.SHA256));
        RenewPairingCode();

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Limits.MaxRequestBodySize = 8192;
            options.Listen(hostAddress, _configuredPort, listen => listen.UseHttps(certificate));
        });
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddFixedWindowLimiter("control", limiter =>
            {
                limiter.PermitLimit = 30;
                limiter.Window = TimeSpan.FromMinutes(1);
                limiter.QueueLimit = 0;
                limiter.AutoReplenishment = true;
            });
        });

        var app = builder.Build();
        app.UseRateLimiter();
        var logger = app.Services.GetRequiredService<ILogger<LocalControlServer>>();
        app.MapPost("/v1/control", context => HandleMessageAsync(context, logger))
            .RequireRateLimiting("control");
        _application = app;
        try
        {
            await app.StartAsync(cancellationToken).ConfigureAwait(false);
            PairingUri = new UriBuilder("dualdesk", "pair")
            {
                Query = $"host={Uri.EscapeDataString(hostAddress.ToString())}" +
                        $"&port={Port}&fingerprint={CertificateFingerprint}&version=1"
            }.Uri.ToString();
        }
        catch
        {
            _application = null;
            await app.DisposeAsync().ConfigureAwait(false);
            _certificate.Dispose();
            _certificate = null;
            throw;
        }
    }

    public void RenewPairingCode()
    {
        lock (_pairingLock)
        {
            PairingCode = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            _pairingCode = PairingCode;
            _pairingCodeExpiresAt = DateTimeOffset.UtcNow.AddMinutes(PairingWindowMinutes);
            _pairingAttempts = 0;
        }
    }

    public async ValueTask DisposeAsync()
    {
        var app = Interlocked.Exchange(ref _application, null);
        if (app is not null)
        {
            await app.StopAsync().ConfigureAwait(false);
            await app.DisposeAsync().ConfigureAwait(false);
        }
        Interlocked.Exchange(ref _certificate, null)?.Dispose();
    }

    private async Task HandleMessageAsync(HttpContext context, ILogger logger)
    {
        Guid requestId = Guid.Empty;
        try
        {
            using var document = await JsonDocument.ParseAsync(
                context.Request.Body,
                new JsonDocumentOptions { MaxDepth = 8 },
                context.RequestAborted).ConfigureAwait(false);
            if (!HasOnlyProperties(document.RootElement,
                    "version", "type", "requestId", "payload"))
            {
                await WriteErrorAsync(context, requestId, StatusCodes.Status400BadRequest,
                    "invalid_message", "The control envelope contains missing or unexpected fields.")
                    .ConfigureAwait(false);
                return;
            }

            var message = document.RootElement.Deserialize<ControlMessage<JsonElement>>(JsonOptions);
            requestId = message?.RequestId ?? Guid.Empty;
            if (message is null || message.Version != 1 || message.RequestId == Guid.Empty ||
                message.Payload.ValueKind != JsonValueKind.Object)
            {
                await WriteErrorAsync(context, message?.RequestId ?? Guid.Empty,
                    StatusCodes.Status400BadRequest, "invalid_message",
                    "The control message is malformed or uses an unsupported version.").ConfigureAwait(false);
                return;
            }

            if (message.Type == "device.pair")
            {
                await PairDeviceAsync(context, message, logger).ConfigureAwait(false);
                return;
            }

            if (message.Type is "server.query" or "workspace.status" or
                "workspace.start" or "workspace.stop")
            {
                if (!HasOnlyProperties(message.Payload))
                {
                    await WriteErrorAsync(context, message.RequestId,
                        StatusCodes.Status400BadRequest, "invalid_payload",
                        "This control message does not accept payload fields.").ConfigureAwait(false);
                    return;
                }
            }
            else if (message.Type == "device.revoke" &&
                     (!HasOnlyProperties(message.Payload, "deviceId") ||
                      !message.Payload.TryGetProperty("deviceId", out var requestedId) ||
                      requestedId.ValueKind != JsonValueKind.String ||
                      !Guid.TryParse(requestedId.GetString(), out _)))
            {
                await WriteErrorAsync(context, message.RequestId,
                    StatusCodes.Status400BadRequest, "invalid_payload",
                    "Device revocation requires only a device ID.").ConfigureAwait(false);
                return;
            }
            else if (message.Type is not ("server.query" or "workspace.status" or
                         "workspace.start" or "workspace.stop" or "device.revoke"))
            {
                await WriteErrorAsync(context, message.RequestId,
                    StatusCodes.Status400BadRequest, "unsupported_message",
                    "This control message is not supported.").ConfigureAwait(false);
                return;
            }

            if (!TryGetDevice(context, out var deviceId, out var token))
            {
                await WriteErrorAsync(context, message.RequestId, StatusCodes.Status401Unauthorized,
                    "authentication_required", "Pair this device with the server first.").ConfigureAwait(false);
                return;
            }

            switch (message.Type)
            {
                case "server.query":
                    await WriteMessageAsync(context, StatusCodes.Status200OK,
                        new ControlMessage<object>(1, "server.status", message.RequestId,
                            new { state = "running", version = "0.1.0" })).ConfigureAwait(false);
                    break;
                case "workspace.status":
                    var state = await _vmManager.GetStatusAsync(context.RequestAborted).ConfigureAwait(false);
                    await WriteWorkspaceStateAsync(context, message.RequestId, state).ConfigureAwait(false);
                    break;
                case "workspace.start":
                    var started = await _vmManager.StartAsync(context.RequestAborted).ConfigureAwait(false);
                    await WriteWorkspaceStateAsync(context, message.RequestId, started).ConfigureAwait(false);
                    break;
                case "workspace.stop":
                    var stopped = await _vmManager.StopAsync(context.RequestAborted).ConfigureAwait(false);
                    await WriteWorkspaceStateAsync(context, message.RequestId, stopped).ConfigureAwait(false);
                    break;
                case "device.revoke":
                    await RevokeDeviceAsync(
                            context, message.RequestId, deviceId, token, message.Payload, logger)
                        .ConfigureAwait(false);
                    break;
                default:
                    await WriteErrorAsync(context, message.RequestId, StatusCodes.Status400BadRequest,
                        "unsupported_message", "This control message is not supported.").ConfigureAwait(false);
                    break;
            }
        }
        catch (JsonException)
        {
            await WriteErrorAsync(context, requestId, StatusCodes.Status400BadRequest,
                "invalid_json", "The control message is not valid JSON.").ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The local control request failed.");
            await WriteErrorAsync(context, requestId, StatusCodes.Status500InternalServerError,
                "operation_failed", "The server could not complete the request. Check the Windows app.")
                .ConfigureAwait(false);
        }
    }

    private async Task PairDeviceAsync(
        HttpContext context,
        ControlMessage<JsonElement> message,
        ILogger logger)
    {
        if (!TryReadPairPayload(message.Payload, out var code, out var deviceName))
        {
            await WriteErrorAsync(context, message.RequestId, StatusCodes.Status400BadRequest,
                "invalid_pairing_request", "A six-digit code and device name are required.")
                .ConfigureAwait(false);
            return;
        }

        Guid deviceId;
        string token;
        lock (_pairingLock)
        {
            if (_pairingCode is null || DateTimeOffset.UtcNow >= _pairingCodeExpiresAt ||
                _pairingAttempts >= MaximumPairingAttempts)
            {
                _pairingCode = null;
                _pairingAttempts = MaximumPairingAttempts;
                token = string.Empty;
                deviceId = Guid.Empty;
            }
            else if (!CryptographicOperations.FixedTimeEquals(
                         System.Text.Encoding.ASCII.GetBytes(_pairingCode),
                         System.Text.Encoding.ASCII.GetBytes(code)))
            {
                _pairingAttempts++;
                token = string.Empty;
                deviceId = Guid.Empty;
            }
            else
            {
                _pairingCode = null;
                PairingCode = string.Empty;
                deviceId = Guid.NewGuid();
                token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                    .TrimEnd('=').Replace('+', '-').Replace('/', '_');
                _devices[token] = new PairedDeviceCredential(token, deviceId, deviceName);
            }
        }

        if (token.Length == 0)
        {
            await WriteErrorAsync(context, message.RequestId, StatusCodes.Status401Unauthorized,
                "pairing_rejected", "The pairing code is invalid, expired, or locked. Renew it on the server.")
                .ConfigureAwait(false);
            return;
        }

        try
        {
            lock (_stateLock)
                PersistState();
        }
        catch
        {
            _devices.TryRemove(token, out _);
            throw;
        }

        await WriteMessageAsync(context, StatusCodes.Status200OK,
            new ControlMessage<object>(1, "device.paired", message.RequestId,
                new { deviceId, accessToken = token })).ConfigureAwait(false);
        try
        {
            PairingCodeConsumed?.Invoke();
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not notify the Windows UI that pairing completed.");
        }
        NotifyPairedDevicesChanged(logger);
    }

    private async Task RevokeDeviceAsync(
        HttpContext context,
        Guid requestId,
        Guid authenticatedDeviceId,
        string token,
        JsonElement payload,
        ILogger logger)
    {
        if (!payload.TryGetProperty("deviceId", out var idElement) ||
            !Guid.TryParse(idElement.GetString(), out var requestedDeviceId) ||
            requestedDeviceId != authenticatedDeviceId)
        {
            await WriteErrorAsync(context, requestId, StatusCodes.Status403Forbidden,
                "revocation_not_allowed", "A device can revoke only its own pairing.").ConfigureAwait(false);
            return;
        }

        lock (_stateLock)
        {
            if (_devices.TryRemove(token, out var removedDevice))
            {
                try
                {
                    PersistState();
                }
                catch
                {
                    _devices.TryAdd(token, removedDevice);
                    throw;
                }
            }
        }
        await WriteMessageAsync(context, StatusCodes.Status200OK,
            new ControlMessage<object>(1, "device.revoke", requestId,
                new { deviceId = authenticatedDeviceId })).ConfigureAwait(false);
        NotifyPairedDevicesChanged(logger);
    }

    private void NotifyPairedDevicesChanged(ILogger logger)
    {
        try
        {
            PairedDevicesChanged?.Invoke();
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not notify the Windows UI that the paired-device list changed.");
        }
    }

    private bool TryGetDevice(HttpContext context, out Guid deviceId, out string token)
    {
        deviceId = Guid.Empty;
        token = string.Empty;
        var header = context.Request.Headers.Authorization.ToString();
        if (!header.StartsWith("Bearer ", StringComparison.Ordinal))
            return false;
        token = header["Bearer ".Length..];
        if (!_devices.TryGetValue(token, out var device))
            return false;
        deviceId = device.DeviceId;
        return true;
    }

    private void PersistState()
    {
        var certificate = _certificate
            ?? throw new InvalidOperationException("The secure control certificate is unavailable.");
        _stateStore.Save(certificate, _devices.Values.ToArray());
    }

    private static bool TryReadPairPayload(JsonElement payload, out string code, out string deviceName)
    {
        code = string.Empty;
        deviceName = string.Empty;
        if (!HasOnlyProperties(payload, "code", "deviceName") ||
            !payload.TryGetProperty("code", out var codeElement) ||
            !payload.TryGetProperty("deviceName", out var nameElement) ||
            codeElement.ValueKind != JsonValueKind.String ||
            nameElement.ValueKind != JsonValueKind.String)
            return false;

        code = codeElement.GetString() ?? string.Empty;
        deviceName = nameElement.GetString()?.Trim() ?? string.Empty;
        return code.Length == 6 && code.All(char.IsAsciiDigit) &&
               deviceName.Length is > 0 and <= 64;
    }

    private static bool HasOnlyProperties(JsonElement payload, params string[] allowed)
    {
        if (payload.ValueKind != JsonValueKind.Object)
            return false;
        var properties = payload.EnumerateObject().ToArray();
        return properties.Length == allowed.Length &&
               properties.Select(property => property.Name)
                   .Distinct(StringComparer.Ordinal)
                   .Count() == properties.Length &&
               properties.All(property => allowed.Contains(property.Name, StringComparer.Ordinal));
    }

    private async Task WriteWorkspaceStateAsync(
        HttpContext context,
        Guid requestId,
        VirtualMachineStatus status)
    {
        var state = status.State switch
        {
            VirtualMachineState.Running => "running",
            VirtualMachineState.Starting => "starting",
            VirtualMachineState.Stopping => "stopping",
            VirtualMachineState.Off or VirtualMachineState.Saved => "stopped",
            _ => "error"
        };
        var payload = new Dictionary<string, object> { ["state"] = state };
        if (status.State == VirtualMachineState.Running &&
            !string.IsNullOrWhiteSpace(status.GuestIpAddress))
        {
            payload["rdpEndpoint"] = new
            {
                host = status.GuestIpAddress,
                port = 3389
            };
        }
        await WriteMessageAsync(context, StatusCodes.Status200OK,
            new ControlMessage<object>(1, "workspace.state", requestId, payload))
            .ConfigureAwait(false);
    }

    private static Task WriteErrorAsync(
        HttpContext context,
        Guid requestId,
        int statusCode,
        string code,
        string message) =>
        WriteMessageAsync(context, statusCode,
            new ControlMessage<object>(1, "error", requestId, new { code, message }));

    private static async Task WriteMessageAsync<T>(
        HttpContext context,
        int statusCode,
        ControlMessage<T> message)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";
        await JsonSerializer.SerializeAsync(context.Response.Body, message, JsonOptions,
            context.RequestAborted).ConfigureAwait(false);
    }

    private static IPAddress GetLanAddress()
    {
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces()
                     .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up &&
                         adapter.NetworkInterfaceType is NetworkInterfaceType.Ethernet or
                             NetworkInterfaceType.Wireless80211))
        {
            foreach (var address in adapter.GetIPProperties().UnicastAddresses)
            {
                var ip = address.Address;
                if (ip.AddressFamily == AddressFamily.InterNetwork &&
                    !IPAddress.IsLoopback(ip) &&
                    !ip.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                    return ip;
            }
        }

        throw new InvalidOperationException(
            "No active Wi-Fi or Ethernet IPv4 address was found. Connect the PC to the local network.");
    }

    private static X509Certificate2 CreateCertificate(IPAddress address)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=DualDesk Local Control",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        var san = new SubjectAlternativeNameBuilder();
        san.AddIpAddress(address);
        request.CertificateExtensions.Add(san.Build());
        return request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddMinutes(-1),
            DateTimeOffset.UtcNow.AddYears(5));
    }

    private sealed record ControlMessage<T>(int Version, string Type, Guid RequestId, T Payload);
}
