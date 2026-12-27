using Xunit;
using System.Net;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace PrivateNotes.Poc09.Tests;

public class InvitationTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public InvitationTests(ServiceFactory factory) => _factory = factory;

    private static object JoinBody(TestDevice device) => new
    {
        deviceId = device.Id,
        signPublic = device.SignPublic,
        kxPublic = device.KxPublic,
        label = "joiner",
        mac = new byte[32],
    };

    private async Task<(string VaultId, string InvitationId)> CreateInvitationAsync(TestDevice deviceA)
    {
        var vaultId = "vault-" + Guid.NewGuid().ToString("N");
        var chain = new RosterChain(vaultId);
        var client = new ServiceClient(_factory.CreateClient());
        (await client.CreateVaultAsync(vaultId, chain.GenesisEntry(deviceA))).EnsureSuccessStatusCode();
        var invitationId = "inv-" + Guid.NewGuid().ToString("N");
        (await client.CreateInvitationAsync(deviceA, vaultId, invitationId, DateTimeOffset.UtcNow.AddMinutes(5)))
            .EnsureSuccessStatusCode();
        return (vaultId, invitationId);
    }

    [Fact]
    public async Task Join_Is_Single_Use()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var deviceC = new TestDevice();
        try
        {
            var invitationId = "inv-" + Guid.NewGuid().ToString("N");
            (await env.Client.CreateInvitationAsync(env.DeviceA, env.VaultId, invitationId,
                DateTimeOffset.UtcNow.AddMinutes(5))).EnsureSuccessStatusCode();

            var first = await env.Client.JoinAsync(invitationId, JoinBody(deviceC));
            Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);

            var second = await env.Client.JoinAsync(invitationId, JoinBody(deviceC));
            Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        }
        finally { deviceC.Dispose(); }
    }

    [Fact]
    public async Task Join_Unknown_Or_Expired_Invitation_Rejected()
    {
        var deviceA = new TestDevice();
        try
        {
            var (vaultId, invitationId) = await CreateInvitationAsync(deviceA);
            var client = new ServiceClient(_factory.CreateClient());

            var unknown = await client.JoinAsync("inv-does-not-exist", JoinBody(new TestDevice()));
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);

            // Force expiry directly in the service DB.
            using (var conn = new SqliteConnection($"Data Source={Path.Combine(_factory.DataDir, "service.db")}"))
            {
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE invitation SET expires_at = '2000-01-01T00:00:00.0000000+00:00' WHERE id = $id";
                cmd.Parameters.AddWithValue("$id", invitationId);
                cmd.ExecuteNonQuery();
            }

            var expired = await client.JoinAsync(invitationId, JoinBody(new TestDevice()));
            Assert.Equal(HttpStatusCode.Gone, expired.StatusCode);
        }
        finally { deviceA.Dispose(); }
    }

    [Fact]
    public async Task Issuer_Reads_Join_Request()
    {
        var deviceA = new TestDevice();
        var deviceB = new TestDevice();
        try
        {
            var (vaultId, invitationId) = await CreateInvitationAsync(deviceA);
            var client = new ServiceClient(_factory.CreateClient());
            (await client.JoinAsync(invitationId, JoinBody(deviceB))).EnsureSuccessStatusCode();

            var join = await client.GetJoinAsync(deviceA, vaultId, invitationId);
            Assert.NotNull(join);
            Assert.Equal(deviceB.Id, join!.DeviceId);
            Assert.Equal("joiner", join.Label);
            Assert.Equal(Convert.ToBase64String(deviceB.SignPublic), join.SignPublic);
        }
        finally { deviceA.Dispose(); deviceB.Dispose(); }
    }

    [Fact]
    public async Task Invitation_Expiry_Must_Be_Within_Ten_Minutes()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var response = await env.Client.CreateInvitationAsync(env.DeviceA, env.VaultId,
            "inv-far", DateTimeOffset.UtcNow.AddHours(1));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
