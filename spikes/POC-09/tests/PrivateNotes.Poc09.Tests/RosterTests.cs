using Xunit;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace PrivateNotes.Poc09.Tests;

public class RosterTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public RosterTests(ServiceFactory factory) => _factory = factory;

    private async Task<(ServiceClient Client, TestDevice A, string VaultId, RosterChain Chain)> VaultWithGenesisAsync()
    {
        var client = new ServiceClient(_factory.CreateClient());
        var deviceA = new TestDevice();
        var vaultId = "vault-" + Guid.NewGuid().ToString("N");
        var chain = new RosterChain(vaultId);
        (await client.CreateVaultAsync(vaultId, chain.GenesisEntry(deviceA))).EnsureSuccessStatusCode();
        return (client, deviceA, vaultId, chain);
    }

    [Fact]
    public async Task Append_With_Wrong_PreviousHash_Fails_Roster_Conflict()
    {
        var (client, deviceA, vaultId, chain) = await VaultWithGenesisAsync();
        try
        {
            var deviceB = new TestDevice();
            try
            {
                // Forge an entry whose previousHash does not match the head.
                var forged = chain.NextEntry("add", deviceB);
                forged = TamperPreviousHash(forged);

                var response = await client.AppendRosterAsync(deviceA, vaultId, forged);
                Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
                Assert.Equal("roster_conflict", (await ServiceClient.ReadError(response))!.Code);
            }
            finally { deviceB.Dispose(); }
        }
        finally { deviceA.Dispose(); }
    }

    [Fact]
    public async Task Append_With_Wrong_Index_Fails()
    {
        var (client, deviceA, vaultId, chain) = await VaultWithGenesisAsync();
        try
        {
            var deviceB = new TestDevice();
            try
            {
                var entry = chain.NextEntry("add", deviceB);
                entry = RewriteIndex(entry, index: 7);
                var response = await client.AppendRosterAsync(deviceA, vaultId, entry);
                Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            }
            finally { deviceB.Dispose(); }
        }
        finally { deviceA.Dispose(); }
    }

    [Fact]
    public async Task Append_Entry_For_Other_Vault_Rejected()
    {
        var (client, deviceA, vaultId, chain) = await VaultWithGenesisAsync();
        try
        {
            var other = new RosterChain("vault-other");
            var deviceB = new TestDevice();
            try
            {
                // Entry claims a different vaultId.
                var entry = other.NextEntry("add", deviceB);
                var response = await client.AppendRosterAsync(deviceA, vaultId, entry);
                Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            }
            finally { deviceB.Dispose(); }
        }
        finally { deviceA.Dispose(); }
    }

    [Fact]
    public async Task Malformed_Entry_Rejected()
    {
        var (client, deviceA, vaultId, _) = await VaultWithGenesisAsync();
        try
        {
            var response = await client.AppendRosterAsync(deviceA, vaultId, "not-cbor"u8.ToArray());
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        finally { deviceA.Dispose(); }
    }

    // The service does not verify roster signatures, so tests rebuild entries
    // with mutated fields through the same canonical CBOR writer.
    private static byte[] TamperPreviousHash(byte[] entry)
        => RewriteEntry(entry, "previousHash",
            PrivateNotes.Poc06.Crypto.CanonicalCbor.EncodeBytes(new byte[32]));

    private static byte[] RewriteIndex(byte[] entry, long index)
        => RewriteEntry(entry, "index",
            PrivateNotes.Poc06.Crypto.CanonicalCbor.EncodeUInt((ulong)index));

    private static byte[] RewriteEntry(byte[] entry, string field, byte[] newEncodedValue)
        => PrivateNotes.Poc06.Crypto.CanonicalCbor.EncodeMap(ReadPairs(entry)
            .Select(p => IsKey(p.Key, field)
                ? (p.Key, newEncodedValue)
                : (p.Key, PrivateNotes.Poc06.Crypto.CanonicalCbor.EncodeValue(p.Item)))
            .ToList());

    private static List<(byte[] Key, PrivateNotes.Poc06.Crypto.CborValue Item)> ReadPairs(byte[] entry)
    {
        var value = PrivateNotes.Poc06.Crypto.CborReader.Decode(entry);
        var map = Assert.IsType<PrivateNotes.Poc06.Crypto.CborValue.CborMapV>(value);
        return map.Value.Select(p => (p.Key, p.Item)).ToList();
    }

    private static bool IsKey(byte[] encodedKey, string name)
    {
        try
        {
            return PrivateNotes.Poc06.Crypto.CborReader.Decode(encodedKey)
                is PrivateNotes.Poc06.Crypto.CborValue.CborTextV t && t.Value == name;
        }
        catch { return false; }
    }
}
