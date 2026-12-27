using Xunit;
using System.Text.Json;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using YamlDotNet.RepresentationModel;

namespace PrivateNotes.Poc09.Tests;

public class ContractTests : IClassFixture<ServiceFactory>
{
    private readonly ServiceFactory _factory;

    public ContractTests(ServiceFactory factory) => _factory = factory;

    [Fact]
    public void OpenApi_Paths_And_Methods_Are_All_Implemented()
    {
        var yaml = File.ReadAllText(Path.Combine(RepoRoot(), "api", "openapi.yaml"));
        var stream = new YamlStream();
        stream.Load(new StringReader(yaml));
        var root = (YamlMappingNode)stream.Documents[0].RootNode;
        var paths = (YamlMappingNode)root.Children[new YamlScalarNode("paths")];

        var spec = new HashSet<(string Path, string Method)>();
        foreach (var pathNode in paths.Children)
        {
            var path = ((YamlScalarNode)pathNode.Key).Value!;
            foreach (var op in ((YamlMappingNode)pathNode.Value).Children)
            {
                var method = ((YamlScalarNode)op.Key).Value!;
                if (method is "get" or "post" or "put" or "delete" or "patch")
                    spec.Add((path, method.ToUpperInvariant()));
            }
        }
        Assert.NotEmpty(spec);

        var routes = _factory.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>()
            .Select(e => (
                Pattern: Normalize(e.RoutePattern.RawText ?? ""),
                Methods: e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods
                    ?? (IReadOnlyList<string>)[]))
            .ToList();

        foreach (var (path, method) in spec)
        {
            Assert.True(routes.Any(r => r.Pattern == path && r.Methods.Contains(method)),
                $"openapi {method} {path} has no implemented route");
        }
    }

    private static string Normalize(string pattern)
        => System.Text.RegularExpressions.Regex.Replace(pattern, @"\{(\w+):[^}]+\}", "{$1}");

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "api", "openapi.yaml")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    [Fact]
    public async Task HappyPath_PairedDevices_SyncItem_And_Chunk()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var client = env.Client;
        var vault = env.VaultId;

        // Roster is readable and hash-chained.
        var rosterResponse = await client.GetRosterAsync(env.DeviceA, vault);
        rosterResponse.EnsureSuccessStatusCode();
        var rosterJson = await rosterResponse.Content.ReadAsStringAsync();
        using var rosterDoc = JsonDocument.Parse(rosterJson);
        var entries = rosterDoc.RootElement.GetProperty("entries");
        Assert.Equal(2, entries.GetArrayLength());

        // Device B fetches an empty inbox.
        var emptyInbox = await client.GetInboxAsync(env.DeviceB, vault);
        Assert.NotNull(emptyInbox);
        Assert.Empty(emptyInbox!.Items);

        // Device A uploads an encrypted item; B fetches, applies and acks.
        var items = new SyncItemFactory();
        var item = items.Create(env.DeviceA, vault, "item-1", "ciphertext-bytes"u8.ToArray());
        var put = await client.PutItemAsync(env.DeviceA, vault, "item-1", items.ToRequest(item));
        Assert.Equal(System.Net.HttpStatusCode.Created, put.StatusCode);

        // A does not receive its own item.
        var senderInbox = await client.GetInboxAsync(env.DeviceA, vault);
        Assert.NotNull(senderInbox);
        Assert.Empty(senderInbox!.Items);

        var inbox = await client.GetInboxAsync(env.DeviceB, vault);
        Assert.NotNull(inbox);
        var entry = Assert.Single(inbox!.Items);
        Assert.Equal(ServiceClient.B64(item.Header), entry.Item.Header);

        // B can read the item back and decrypt it.
        var fetched = Convert.FromBase64String(entry.Item.Ciphertext);
        var plain = items.Decrypt(
            Convert.FromBase64String(entry.Item.Nonce), fetched,
            Convert.FromBase64String(entry.Item.Header));
        Assert.Equal("ciphertext-bytes"u8.ToArray(), plain);

        // Ack through the cursor, then the sender sees delivery complete.
        var ack = await client.AckAsync(env.DeviceB, vault, entry.Cursor);
        ack.EnsureSuccessStatusCode();

        var status = await client.GetItemStatusAsync(env.DeviceA, vault, "item-1");
        Assert.NotNull(status);
        Assert.Contains(env.DeviceB.Id, status!.Acknowledged);
        Assert.Empty(status.Pending);

        // Blob chunk round trip.
        var chunk = Enumerable.Range(0, 4096).Select(i => (byte)(i % 251)).ToArray();
        var putChunk = await client.PutChunkAsync(env.DeviceB, vault, "blob-1", 0, chunk);
        putChunk.EnsureSuccessStatusCode();
        var gotChunk = await client.GetChunkAsync(env.DeviceB, vault, "blob-1", 0);
        Assert.Equal(chunk, gotChunk);
    }

    [Fact]
    public async Task Errors_Use_Code_And_Message_Shape()
    {
        await using var env = await TestHarness.ProvisionedVaultAsync(_factory);
        var response = await env.Client.GetRosterAsync(new TestDevice(), env.VaultId);
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
        var error = await ServiceClient.ReadError(response);
        Assert.NotNull(error);
        Assert.Equal("unauthorized", error!.Code);
        Assert.False(string.IsNullOrEmpty(error.Message));
    }
}
