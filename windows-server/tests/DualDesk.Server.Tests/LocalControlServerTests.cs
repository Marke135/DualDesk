using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using DualDesk.Host.Core;
using DualDesk.Server;
using Xunit;

namespace DualDesk.Server.Tests;

public sealed class LocalControlServerTests
{
    [Fact]
    public async Task PairsWithOneTimeCodeAndControlsOnlyTheConfiguredVm()
    {
        using var stateFile = new TemporaryStateFile();
        var port = GetFreePort();
        var commandRunner = new FakeCommandRunner();
        var manager = new HyperVVirtualMachineManager("DualDesk-Workspace", commandRunner);
        await using var controlServer = new LocalControlServer(
            manager, port, IPAddress.Loopback, stateFile.Path,
            TestControlStateProtector.Instance);
        await controlServer.StartAsync();
        using var client = CreatePinnedClient(controlServer);

        var pairRequestId = Guid.NewGuid();
        var pairResponse = await PostAsync(client, "device.pair", new
        {
            code = controlServer.PairingCode,
            deviceName = "Test Android"
        }, pairRequestId);

        Assert.Equal(HttpStatusCode.OK, pairResponse.StatusCode);
        using var paired = JsonDocument.Parse(await pairResponse.Content.ReadAsStringAsync());
        var pairedPayload = paired.RootElement.GetProperty("payload");
        Assert.Equal("device.paired", paired.RootElement.GetProperty("type").GetString());
        Assert.Equal(pairRequestId, paired.RootElement.GetProperty("requestId").GetGuid());
        var deviceId = pairedPayload.GetProperty("deviceId").GetGuid();
        var token = pairedPayload.GetProperty("accessToken").GetString();
        Assert.NotNull(token);
        Assert.Equal(string.Empty, controlServer.PairingCode);
        Assert.Contains(controlServer.GetPairedDevices(), device => device.DeviceId == deviceId);

        using var unauthorized = await PostAsync(
            client, "workspace.status", new { }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        using var state = await PostAsync(client, "workspace.status", new { }, Guid.NewGuid());
        using var stateJson = JsonDocument.Parse(await state.Content.ReadAsStringAsync());
        Assert.Equal("stopped", stateJson.RootElement.GetProperty("payload")
            .GetProperty("state").GetString());
        Assert.False(stateJson.RootElement.GetProperty("payload").TryGetProperty(
            "rdpEndpoint", out _));

        using var started = await PostAsync(client, "workspace.start", new { }, Guid.NewGuid());
        using var startedJson = JsonDocument.Parse(await started.Content.ReadAsStringAsync());
        var startedPayload = startedJson.RootElement.GetProperty("payload");
        Assert.Equal("running", startedPayload.GetProperty("state").GetString());
        Assert.Equal("192.168.1.40", startedPayload.GetProperty("rdpEndpoint")
            .GetProperty("host").GetString());
        Assert.Equal(3389, startedPayload.GetProperty("rdpEndpoint")
            .GetProperty("port").GetInt32());
        Assert.Contains("Start-VM -Name 'DualDesk-Workspace'", commandRunner.LastScript);

        using var forbiddenRevocation = await PostAsync(client, "device.revoke",
            new { deviceId = Guid.NewGuid() }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenRevocation.StatusCode);

        using var revoked = await PostAsync(client, "device.revoke",
            new { deviceId }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
        using var rejectedAfterRevocation = await PostAsync(
            client, "workspace.status", new { }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Unauthorized, rejectedAfterRevocation.StatusCode);
        Assert.Empty(controlServer.GetPairedDevices());
    }

    [Fact]
    public async Task PairingCodeIsSingleUseAndRateLimitedByAttemptCount()
    {
        using var stateFile = new TemporaryStateFile();
        var port = GetFreePort();
        await using var controlServer = new LocalControlServer(
            new HyperVVirtualMachineManager("DualDesk-Workspace", new FakeCommandRunner()),
            port,
            IPAddress.Loopback,
            stateFile.Path,
            TestControlStateProtector.Instance);
        await controlServer.StartAsync();
        using var client = CreatePinnedClient(controlServer);
        var pairingCode = controlServer.PairingCode;

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var invalid = await PostAsync(client, "device.pair",
                new
                {
                    code = pairingCode == "000000" ? "111111" : "000000",
                    deviceName = "Test Android"
                }, Guid.NewGuid());
            Assert.Equal(HttpStatusCode.Unauthorized, invalid.StatusCode);
        }

        using var locked = await PostAsync(client, "device.pair",
            new { code = pairingCode, deviceName = "Test Android" }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode);

        controlServer.RenewPairingCode();
        pairingCode = controlServer.PairingCode;
        using var valid = await PostAsync(client, "device.pair",
            new { code = pairingCode, deviceName = "Test Android" }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);

        using var reused = await PostAsync(client, "device.pair",
            new { code = pairingCode, deviceName = "Second device" }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);
    }

    [Fact]
    public async Task RejectsTlsCertificateThatDoesNotMatchTheQrFingerprint()
    {
        using var stateFile = new TemporaryStateFile();
        var port = GetFreePort();
        await using var controlServer = new LocalControlServer(
            new HyperVVirtualMachineManager("DualDesk-Workspace", new FakeCommandRunner()),
            port,
            IPAddress.Loopback,
            stateFile.Path,
            TestControlStateProtector.Instance);
        await controlServer.StartAsync();
        var incorrectFingerprint = new string(
            controlServer.CertificateFingerprint[0] == '0' ? '1' : '0', 64);
        using var client = CreatePinnedClient(controlServer, incorrectFingerprint);

        await Assert.ThrowsAnyAsync<HttpRequestException>(() =>
            PostAsync(client, "device.pair",
                new { code = controlServer.PairingCode, deviceName = "Test Android" },
                Guid.NewGuid()));
    }

    [Fact]
    public async Task PreservesCertificateAndPairedDeviceAcrossServerRestart()
    {
        using var stateFile = new TemporaryStateFile();
        var stateProtector = GetPersistenceTestProtector();
        string fingerprint;
        string token;
        var pairedDeviceId = Guid.Empty;
        var firstPort = GetFreePort();
        await using (var firstServer = new LocalControlServer(
                         new HyperVVirtualMachineManager(
                             "DualDesk-Workspace", new FakeCommandRunner()),
                         firstPort,
                         IPAddress.Loopback,
                         stateFile.Path,
                         stateProtector))
        {
            await firstServer.StartAsync();
            fingerprint = firstServer.CertificateFingerprint;
            using var client = CreatePinnedClient(firstServer);
            using var response = await PostAsync(client, "device.pair",
                new { code = firstServer.PairingCode, deviceName = "Test Android" },
                Guid.NewGuid());
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var payload = body.RootElement.GetProperty("payload");
            pairedDeviceId = payload.GetProperty("deviceId").GetGuid();
            token = payload.GetProperty("accessToken").GetString()!;
            var storedBytes = await File.ReadAllBytesAsync(stateFile.Path);
            Assert.DoesNotContain(token, System.Text.Encoding.UTF8.GetString(storedBytes));
            Assert.DoesNotContain(fingerprint, System.Text.Encoding.UTF8.GetString(storedBytes));
        }

        var secondPort = GetFreePort();
        await using var restartedServer = new LocalControlServer(
            new HyperVVirtualMachineManager("DualDesk-Workspace", new FakeCommandRunner()),
            secondPort,
            IPAddress.Loopback,
            stateFile.Path,
            stateProtector);
        await restartedServer.StartAsync();

        Assert.Equal(fingerprint, restartedServer.CertificateFingerprint);
        using var restartedClient = CreatePinnedClient(restartedServer);
        restartedClient.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        using var status = await PostAsync(
            restartedClient, "workspace.status", new { }, Guid.NewGuid());
        using var statusBody = JsonDocument.Parse(await status.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, status.StatusCode);
        Assert.Equal("stopped", statusBody.RootElement.GetProperty("payload")
            .GetProperty("state").GetString());
        Assert.Contains(restartedServer.GetPairedDevices(),
            device => device.DeviceId == pairedDeviceId);
        restartedServer.RevokePairedDevice(pairedDeviceId);
        Assert.Empty(restartedServer.GetPairedDevices());
        using var rejectedAfterHostRevocation = await PostAsync(
            restartedClient, "workspace.status", new { }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Unauthorized, rejectedAfterHostRevocation.StatusCode);
        Assert.NotEqual(Guid.Empty, pairedDeviceId);
    }

    [Fact]
    public async Task RejectsTamperedPersistentStateInsteadOfSilentlyReplacingIt()
    {
        using var stateFile = new TemporaryStateFile();
        var stateProtector = GetPersistenceTestProtector();
        await using (var server = new LocalControlServer(
                         new HyperVVirtualMachineManager(
                             "DualDesk-Workspace", new FakeCommandRunner()),
                         GetFreePort(),
                         IPAddress.Loopback,
                         stateFile.Path,
                         stateProtector))
        {
            await server.StartAsync();
        }

        var tamperedState = await File.ReadAllBytesAsync(stateFile.Path);
        tamperedState[^1] ^= 0x80;
        await File.WriteAllBytesAsync(stateFile.Path, tamperedState);

        await using var restartedServer = new LocalControlServer(
            new HyperVVirtualMachineManager("DualDesk-Workspace", new FakeCommandRunner()),
            GetFreePort(),
            IPAddress.Loopback,
            stateFile.Path,
            stateProtector);
        await Assert.ThrowsAnyAsync<CryptographicException>(() => restartedServer.StartAsync());
    }

    private static HttpClient CreatePinnedClient(
        LocalControlServer server,
        string? fingerprintOverride = null)
    {
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
            {
                if (certificate is null)
                    return false;
                var fingerprint = Convert.ToHexString(
                    SHA256.HashData(certificate.GetRawCertData()));
                return CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(fingerprintOverride ?? server.CertificateFingerprint),
                    Convert.FromHexString(fingerprint));
            }
        };
        return new HttpClient(handler)
        {
            BaseAddress = new Uri($"https://127.0.0.1:{server.Port}")
        };
    }

    private static Task<HttpResponseMessage> PostAsync<T>(
        HttpClient client,
        string type,
        T payload,
        Guid requestId)
    {
        var envelope = new
        {
            version = 1,
            type,
            requestId,
            payload
        };
        return client.PostAsJsonAsync("/v1/control", envelope);
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static IControlStateProtector? GetPersistenceTestProtector() =>
        OperatingSystem.IsWindows() ? null : TestControlStateProtector.Instance;

    private sealed class TemporaryStateFile : IDisposable
    {
        private readonly string _directory = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "DualDesk.Tests", Guid.NewGuid().ToString("N"));

        public string Path => System.IO.Path.Combine(_directory, "control-state.dat");

        public void Dispose()
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
        }
    }

    private sealed class TestControlStateProtector : IControlStateProtector
    {
        private static readonly byte[] Key =
            SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("DualDesk integration test key"));

        public static TestControlStateProtector Instance { get; } = new();

        public byte[] Protect(byte[] clearBytes)
        {
            var nonce = RandomNumberGenerator.GetBytes(12);
            var ciphertext = new byte[clearBytes.Length];
            var tag = new byte[16];
            using (var cipher = new AesGcm(Key, tag.Length))
                cipher.Encrypt(nonce, clearBytes, ciphertext, tag);
            return [.. nonce, .. tag, .. ciphertext];
        }

        public byte[] Unprotect(byte[] protectedBytes)
        {
            if (protectedBytes.Length < 28)
                throw new CryptographicException("The saved test state is truncated.");
            var clearBytes = new byte[protectedBytes.Length - 28];
            using (var cipher = new AesGcm(Key, 16))
            {
                cipher.Decrypt(
                    protectedBytes.AsSpan(0, 12),
                    protectedBytes.AsSpan(28),
                    protectedBytes.AsSpan(12, 16),
                    clearBytes);
            }
            return clearBytes;
        }
    }

    private sealed class FakeCommandRunner : IHyperVCommandRunner
    {
        private string _state = "Off";

        public string LastScript { get; private set; } = string.Empty;

        public Task<string> ExecuteAsync(string script, CancellationToken cancellationToken)
        {
            LastScript = script;
            if (script.Contains("Start-VM", StringComparison.Ordinal))
                _state = "Running";
            if (script.Contains("Stop-VM", StringComparison.Ordinal))
                _state = "Off";
            return Task.FromResult(
                $$"""{"Name":"DualDesk-Workspace","State":"{{_state}}","CpuUsagePercent":0,"MemoryAssignedBytes":0,"Status":"Operating normally","GuestIpAddress":"192.168.1.40"}""");
        }
    }
}
