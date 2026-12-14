using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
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
        var port = GetFreePort();
        var commandRunner = new FakeCommandRunner();
        var manager = new HyperVVirtualMachineManager("DualDesk-Workspace", commandRunner);
        await using var controlServer = new LocalControlServer(manager, port, IPAddress.Loopback);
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

        using var unauthorized = await PostAsync(
            client, "workspace.status", new { }, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        using var state = await PostAsync(client, "workspace.status", new { }, Guid.NewGuid());
        using var stateJson = JsonDocument.Parse(await state.Content.ReadAsStringAsync());
        Assert.Equal("stopped", stateJson.RootElement.GetProperty("payload")
            .GetProperty("state").GetString());

        using var started = await PostAsync(client, "workspace.start", new { }, Guid.NewGuid());
        using var startedJson = JsonDocument.Parse(await started.Content.ReadAsStringAsync());
        Assert.Equal("running", startedJson.RootElement.GetProperty("payload")
            .GetProperty("state").GetString());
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
    }

    [Fact]
    public async Task PairingCodeIsSingleUseAndRateLimitedByAttemptCount()
    {
        var port = GetFreePort();
        await using var controlServer = new LocalControlServer(
            new HyperVVirtualMachineManager("DualDesk-Workspace", new FakeCommandRunner()),
            port,
            IPAddress.Loopback);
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
        var port = GetFreePort();
        await using var controlServer = new LocalControlServer(
            new HyperVVirtualMachineManager("DualDesk-Workspace", new FakeCommandRunner()),
            port,
            IPAddress.Loopback);
        await controlServer.StartAsync();
        var incorrectFingerprint = new string(
            controlServer.CertificateFingerprint[0] == '0' ? '1' : '0', 64);
        using var client = CreatePinnedClient(controlServer, incorrectFingerprint);

        await Assert.ThrowsAnyAsync<HttpRequestException>(() =>
            PostAsync(client, "device.pair",
                new { code = controlServer.PairingCode, deviceName = "Test Android" },
                Guid.NewGuid()));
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
                $$"""{"Name":"DualDesk-Workspace","State":"{{_state}}","CpuUsagePercent":0,"MemoryAssignedBytes":0,"Status":"Operating normally"}""");
        }
    }
}
