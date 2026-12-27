using Xunit;
using System.Net;

namespace PrivateNotes.Poc09.Tests;

public class BlobTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public BlobTests(ServiceFactory factory) => _factory = factory;

    [Fact]
    public async Task Chunk_Round_Trip_And_Idempotent_Overwrite()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var chunk1 = new byte[1024];
        RandomNumberGeneratorFill(chunk1);
        var chunk2 = new byte[512];
        RandomNumberGeneratorFill(chunk2);

        (await env.Client.PutChunkAsync(env.DeviceA, env.VaultId, "blob-x", 3, chunk1))
            .EnsureSuccessStatusCode();
        Assert.Equal(chunk1, await env.Client.GetChunkAsync(env.DeviceA, env.VaultId, "blob-x", 3));

        // Same coordinates overwrite.
        (await env.Client.PutChunkAsync(env.DeviceA, env.VaultId, "blob-x", 3, chunk2))
            .EnsureSuccessStatusCode();
        Assert.Equal(chunk2, await env.Client.GetChunkAsync(env.DeviceA, env.VaultId, "blob-x", 3));

        // Missing chunk is a clean 404.
        var missing = await env.Client.GetChunkAsync(env.DeviceA, env.VaultId, "blob-x", 4);
        Assert.Null(missing);
    }

    [Fact]
    public async Task Oversize_Chunk_Rejected()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var big = new byte[1024 * 1024 + 2048];
        var response = await env.Client.PutChunkAsync(env.DeviceA, env.VaultId, "blob-big", 0, big);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("too_large", (await ServiceClient.ReadError(response))!.Code);
    }

    [Fact]
    public async Task Path_Traversal_In_BlobId_Rejected()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var response = await env.Client.PutChunkAsync(
            env.DeviceA, env.VaultId, "..%2F..%2Fevil", 0, new byte[] { 1 });
        // %2F is decoded by routing; either way the safe-id check rejects it.
        Assert.True(response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound
            or HttpStatusCode.Unauthorized);
    }

    private static void RandomNumberGeneratorFill(byte[] buffer)
        => System.Security.Cryptography.RandomNumberGenerator.Fill(buffer);
}
