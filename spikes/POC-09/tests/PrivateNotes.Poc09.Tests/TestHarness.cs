using Xunit;

namespace PrivateNotes.Poc09.Tests;

/// <summary>Shared setup: a vault with two rostered devices (A = issuer/creator,
/// B = paired device) so tests exercise the full pairing flow.</summary>
public static class TestHarness
{
    public sealed class VaultEnv : IAsyncDisposable
    {
        public required ServiceClient Client;
        public required TestDevice DeviceA;
        public required TestDevice DeviceB;
        public required string VaultId;
        public required string InvitationId;
        public RosterChain Chain = null!;

        public async ValueTask DisposeAsync()
        {
            DeviceA.Dispose();
            DeviceB.Dispose();
            await Task.CompletedTask;
        }
    }

    public static async Task<VaultEnv> ProvisionedVaultAsync(ServiceFactory factory)
    {
        var client = new ServiceClient(factory.CreateClient());
        var deviceA = new TestDevice();
        var deviceB = new TestDevice();
        var vaultId = "vault-" + Guid.NewGuid().ToString("N");
        var chain = new RosterChain(vaultId);

        var genesis = chain.GenesisEntry(deviceA);
        var create = await client.CreateVaultAsync(vaultId, genesis);
        create.EnsureSuccessStatusCode();

        // Pair device B: invitation → join → issuer reads join → roster add.
        var invitationId = "inv-" + Guid.NewGuid().ToString("N");
        var invite = await client.CreateInvitationAsync(
            deviceA, vaultId, invitationId, DateTimeOffset.UtcNow.AddMinutes(5));
        invite.EnsureSuccessStatusCode();

        var join = new
        {
            deviceId = deviceB.Id,
            signPublic = deviceB.SignPublic,
            kxPublic = deviceB.KxPublic,
            label = "device-b",
            mac = new byte[32],
        };
        var joinResponse = await client.JoinAsync(invitationId, join);
        joinResponse.EnsureSuccessStatusCode();

        var issuerView = await client.GetJoinAsync(deviceA, vaultId, invitationId);
        Assert.NotNull(issuerView);
        Assert.Equal(deviceB.Id, issuerView!.DeviceId);

        var addEntry = chain.NextEntry("add", deviceB, signerId: deviceA.Id);
        var append = await client.AppendRosterAsync(deviceA, vaultId, addEntry);
        append.EnsureSuccessStatusCode();
        chain.Commit(addEntry);

        return new VaultEnv
        {
            Client = client,
            DeviceA = deviceA,
            DeviceB = deviceB,
            VaultId = vaultId,
            InvitationId = invitationId,
            Chain = chain,
        };
    }
}
