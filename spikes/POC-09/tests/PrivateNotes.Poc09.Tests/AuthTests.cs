using Xunit;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace PrivateNotes.Poc09.Tests;

/// <summary>Request-authentication rejection cases from
/// docs/design/sync-protocol.md and the POC-09 acceptance criteria.</summary>
public class AuthTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public AuthTests(ServiceFactory factory) => _factory = factory;

    private static string SignRequest(TestDevice device, string vault, string pathAndQuery,
        string method, byte[] body, DateTimeOffset time, string nonce)
    {
        var sha = SHA256.HashData(body);
        var hex = Convert.ToHexString(sha).ToLowerInvariant();
        var t = time.ToUniversalTime().ToString("O");
        var message = "pn/v1/req\n" + method + "\n" + pathAndQuery + "\n"
            + vault + "\n" + device.Id + "\n" + t + "\n" + nonce + "\n" + hex;
        return ServiceClient.B64Url(device.Sign(message));
    }

    [Fact]
    public async Task MissingCredentials_Rejected()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var response = await env.Client.SendAsync("GET", $"/v1/vaults/{env.VaultId}/roster");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("unauthorized", (await ServiceClient.ReadError(response))!.Code);
    }

    [Fact]
    public async Task BadSignature_Rejected()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var attacker = new TestDevice();
        try
        {
            var path = $"/v1/vaults/{env.VaultId}/roster";
            var response = await env.Client.SendAsync("GET", path,
                device: env.DeviceA, vault: env.VaultId, signer: attacker);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("unauthorized", (await ServiceClient.ReadError(response))!.Code);
        }
        finally { attacker.Dispose(); }
    }

    [Fact]
    public async Task TamperedSignature_Rejected()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var path = $"/v1/vaults/{env.VaultId}/roster";
        var response = await env.Client.SendAsync("GET", path,
            device: env.DeviceA, vault: env.VaultId,
            signatureOverride: ServiceClient.B64Url(RandomNumberGenerator.GetBytes(64)));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task StaleTimestamp_Rejected()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var path = $"/v1/vaults/{env.VaultId}/roster";
        var response = await env.Client.SendAsync("GET", path,
            device: env.DeviceA, vault: env.VaultId,
            time: DateTimeOffset.UtcNow.AddMinutes(-10));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("unauthorized", (await ServiceClient.ReadError(response))!.Code);
    }

    [Fact]
    public async Task FutureTimestamp_Rejected()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var path = $"/v1/vaults/{env.VaultId}/roster";
        var response = await env.Client.SendAsync("GET", path,
            device: env.DeviceA, vault: env.VaultId,
            time: DateTimeOffset.UtcNow.AddMinutes(10));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ReplayedNonce_Rejected()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var path = $"/v1/vaults/{env.VaultId}/roster";
        var nonce = ServiceClient.B64Url(RandomNumberGenerator.GetBytes(16));
        var time = DateTimeOffset.UtcNow;

        var first = await env.Client.SendAsync("GET", path,
            device: env.DeviceA, vault: env.VaultId, time: time, nonce: nonce);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        // Byte-identical replay: same nonce, same signature input.
        var second = await env.Client.SendAsync("GET", path,
            device: env.DeviceA, vault: env.VaultId, time: time, nonce: nonce);
        Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
        Assert.Equal("replay", (await ServiceClient.ReadError(second))!.Code);
    }

    [Fact]
    public async Task UnknownDevice_Rejected()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var stranger = new TestDevice();
        try
        {
            var response = await env.Client.GetRosterAsync(stranger, env.VaultId);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        finally { stranger.Dispose(); }
    }

    [Fact]
    public async Task RevokedDevice_Rejected()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);

        // Device A revokes device B through a roster entry.
        var revoke = env.Chain.NextEntry("revoke", env.DeviceB, signerId: env.DeviceA.Id);
        var append = await env.Client.AppendRosterAsync(env.DeviceA, env.VaultId, revoke);
        append.EnsureSuccessStatusCode();
        env.Chain.Commit(revoke);

        var response = await env.Client.GetRosterAsync(env.DeviceB, env.VaultId);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("revoked", (await ServiceClient.ReadError(response))!.Code);
    }

    [Fact]
    public async Task DeviceFromOtherVault_Cannot_Access_ThisVault()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        await using var other = await TestHarness.ProvisionedVaultAsync(_factory);

        // env.DeviceA is not a device of other.VaultId.
        var response = await env.Client.GetRosterAsync(env.DeviceA, other.VaultId);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
