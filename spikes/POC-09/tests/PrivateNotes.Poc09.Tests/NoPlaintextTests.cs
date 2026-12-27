using Xunit;
using System.Text;

namespace PrivateNotes.Poc09.Tests;

/// <summary>Leakage scan: a planted plaintext canary must never appear in the
/// service database, blob files or logs — the service only ever holds
/// ciphertext and routing metadata.</summary>
public class NoPlaintextTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public NoPlaintextTests(ServiceFactory factory) => _factory = factory;

    [Fact]
    public async Task Canary_Plaintext_Never_Reaches_Storage_Or_Logs()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var canary = "CANARY-PLAINTEXT-" + Guid.NewGuid().ToString("N");
        var canaryBytes = Encoding.UTF8.GetBytes(canary);

        // Client-side: the note plaintext is AEAD-sealed before upload. The
        // service only ever receives header/nonce/ciphertext/signature.
        var items = new SyncItemFactory();
        var item = items.Create(env.DeviceA, env.VaultId, "item-canary", canaryBytes);
        var put = await env.Client.PutItemAsync(env.DeviceA, env.VaultId, "item-canary", items.ToRequest(item));
        put.EnsureSuccessStatusCode();

        // A blob chunk of ciphertext too.
        var chunk = new byte[2048];
        System.Security.Cryptography.RandomNumberGenerator.Fill(chunk);
        (await env.Client.PutChunkAsync(env.DeviceA, env.VaultId, "blob-canary", 0, chunk))
            .EnsureSuccessStatusCode();

        // Recipient fetches and acks so the item flows through delivery too.
        var inbox = await env.Client.GetInboxAsync(env.DeviceB, env.VaultId);
        Assert.NotNull(inbox);
        var entry = Assert.Single(inbox!.Items);
        (await env.Client.AckAsync(env.DeviceB, env.VaultId, entry.Cursor)).EnsureSuccessStatusCode();

        // Sanity: the ciphertext itself IS in the database (scan is meaningful).
        // The service holds the file open, so read with shared access.
        var dbBytes = await ReadSharedAsync(Path.Combine(_factory.DataDir, "service.db"));
        Assert.True(Contains(dbBytes, item.Ciphertext), "expected ciphertext to be stored");

        // Scan every file under the data dir plus captured logs for the canary.
        foreach (var file in Directory.EnumerateFiles(_factory.DataDir, "*", SearchOption.AllDirectories))
        {
            var bytes = await ReadSharedAsync(file);
            Assert.False(Contains(bytes, canaryBytes), $"canary found in {file}");
        }
        foreach (var logEntry in _factory.Logs.Entries)
        {
            Assert.DoesNotContain(canary, logEntry, StringComparison.Ordinal);
        }
    }

    private static async Task<byte[]> ReadSharedAsync(string path)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        return ms.ToArray();
    }

    private static bool Contains(byte[] haystack, byte[] needle)
    {
        if (needle.Length == 0 || haystack.Length < needle.Length) return false;
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            var match = true;
            for (var j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j]) { match = false; break; }
            }
            if (match) return true;
        }
        return false;
    }
}
