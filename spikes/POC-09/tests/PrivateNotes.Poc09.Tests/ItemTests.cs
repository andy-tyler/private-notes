using Xunit;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace PrivateNotes.Poc09.Tests;

public class ItemTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public ItemTests(ServiceFactory factory) => _factory = factory;

    [Fact]
    public async Task Upload_Is_Idempotent_By_ItemId()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var items = new SyncItemFactory();
        var item = items.Create(env.DeviceA, env.VaultId, "item-x", new byte[] { 1, 2, 3 });
        var request = items.ToRequest(item);

        var first = await env.Client.PutItemAsync(env.DeviceA, env.VaultId, "item-x", request);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        // Identical re-upload is a no-op success.
        var second = await env.Client.PutItemAsync(env.DeviceA, env.VaultId, "item-x", request);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        // Same id, different content is a conflict.
        var different = items.Create(env.DeviceA, env.VaultId, "item-x", new byte[] { 9, 9, 9 }, senderSeq: 2);
        var conflict = await env.Client.PutItemAsync(env.DeviceA, env.VaultId, "item-x", items.ToRequest(different));
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
    }

    [Fact]
    public async Task Oversize_Item_Rejected()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var items = new SyncItemFactory();
        var plaintext = new byte[1024 * 1024 + 1];
        var item = items.Create(env.DeviceA, env.VaultId, "big", plaintext);
        var response = await env.Client.PutItemAsync(env.DeviceA, env.VaultId, "big", items.ToRequest(item));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("too_large", (await ServiceClient.ReadError(response))!.Code);
    }

    [Fact]
    public async Task Bad_Item_Signature_Rejected()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var items = new SyncItemFactory();
        var item = items.Create(env.DeviceA, env.VaultId, "item-sig", new byte[] { 1 });
        var request = items.ToRequest(item);

        // Flip one byte of the signature.
        var sig = Convert.FromBase64String(request.Signature);
        sig[0] ^= 0xFF;
        var tampered = request with { Signature = ServiceClient.B64(sig) };
        var response = await env.Client.PutItemAsync(env.DeviceA, env.VaultId, "item-sig", tampered);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_Item_Version_Rejected()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var items = new SyncItemFactory();
        var item = items.Create(env.DeviceA, env.VaultId, "item-v", new byte[] { 1 });

        // Rebuild the header with v=2, keep nonce/ciphertext, re-sign so the
        // only thing wrong is the version.
        var header = CanonicalCborForTest("item-v", env.VaultId, env.DeviceA.Id);
        var nonceBytes = Convert.FromBase64String(items.ToRequest(item).Nonce);
        var ctBytes = Convert.FromBase64String(items.ToRequest(item).Ciphertext);
        var sig = env.DeviceA.SignBytes(
            Encoding.ASCII.GetBytes("pn/v1/item").Concat(header).Concat(nonceBytes).Concat(ctBytes).ToArray());
        var request = new ServiceClient.ItemRequest(
            ServiceClient.B64(header), ServiceClient.B64(nonceBytes),
            ServiceClient.B64(ctBytes), ServiceClient.B64(sig));

        var response = await env.Client.PutItemAsync(env.DeviceA, env.VaultId, "item-v", request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("unsupported_version", (await ServiceClient.ReadError(response))!.Code);
    }

    private static byte[] CanonicalCborForTest(string itemId, string vaultId, string senderId)
    {
        // Minimal CBOR map via the POC-06 canonical writer.
        var pairs = new List<(byte[] Key, byte[] Value)>
        {
            (PrivateNotes.Poc06.Crypto.CanonicalCbor.EncodeText("v"), PrivateNotes.Poc06.Crypto.CanonicalCbor.EncodeUInt(2)),
            (PrivateNotes.Poc06.Crypto.CanonicalCbor.EncodeText("suite"), PrivateNotes.Poc06.Crypto.CanonicalCbor.EncodeUInt(1)),
            (PrivateNotes.Poc06.Crypto.CanonicalCbor.EncodeText("itemId"), PrivateNotes.Poc06.Crypto.CanonicalCbor.EncodeText(itemId)),
            (PrivateNotes.Poc06.Crypto.CanonicalCbor.EncodeText("vaultId"), PrivateNotes.Poc06.Crypto.CanonicalCbor.EncodeText(vaultId)),
            (PrivateNotes.Poc06.Crypto.CanonicalCbor.EncodeText("senderId"), PrivateNotes.Poc06.Crypto.CanonicalCbor.EncodeText(senderId)),
        };
        return PrivateNotes.Poc06.Crypto.CanonicalCbor.EncodeMap(pairs);
    }

    [Fact]
    public async Task Inbox_ExpiredItem_Returns_Resync_Required()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var items = new SyncItemFactory();
        var item = items.Create(env.DeviceA, env.VaultId, "item-exp", new byte[] { 7 });
        (await env.Client.PutItemAsync(env.DeviceA, env.VaultId, "item-exp", items.ToRequest(item)))
            .EnsureSuccessStatusCode();

        // Force the item past its 30-day expiry directly in the service DB.
        ExpireItem(env.VaultId, "item-exp");

        var response = await env.Client.GetInboxRawAsync(env.DeviceB, env.VaultId);
        Assert.Equal(HttpStatusCode.Gone, response.StatusCode);
        Assert.Equal("resync_required", (await ServiceClient.ReadError(response))!.Code);
    }

    private void ExpireItem(string vaultId, string itemId)
    {
        var dbPath = Path.Combine(_factory.DataDir, "service.db");
        using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={dbPath}");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE item SET expires_at = '2000-01-01T00:00:00.0000000+00:00' WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", itemId);
        cmd.ExecuteNonQuery();
    }
}
