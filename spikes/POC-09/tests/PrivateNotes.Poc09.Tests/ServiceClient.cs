using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NSec.Cryptography;

namespace PrivateNotes.Poc09.Tests;

/// <summary>A test device identity: Ed25519 request/item signing key plus
/// stand-in public keys for the roster entry fields the service stores.</summary>
public sealed class TestDevice : IDisposable
{
    public string Id { get; }
    public Key SignKey { get; }
    public byte[] SignPublic { get; }
    public byte[] KxPublic { get; }

    public TestDevice(string? id = null)
    {
        Id = id ?? Guid.NewGuid().ToString("N");
        SignKey = Key.Create(SignatureAlgorithm.Ed25519);
        SignPublic = SignKey.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        KxPublic = RandomNumberGenerator.GetBytes(32);
    }

    public byte[] Sign(string message) => SignatureAlgorithm.Ed25519.Sign(SignKey, Encoding.UTF8.GetBytes(message));

    public byte[] SignBytes(ReadOnlySpan<byte> message) => SignatureAlgorithm.Ed25519.Sign(SignKey, message);

    public void Dispose() => SignKey.Dispose();
}

/// <summary>Signs and sends requests exactly per docs/design/sync-protocol.md.</summary>
public sealed class ServiceClient
{
    private readonly HttpClient _http;

    public ServiceClient(HttpClient http) => _http = http;

    public static string B64(byte[] data) => Convert.ToBase64String(data);

    public static string B64Url(byte[] data)
        => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Full control over auth headers for negative tests.</summary>
    public async Task<HttpResponseMessage> SendAsync(
        string method, string pathAndQuery, byte[]? body = null,
        TestDevice? device = null, string? vault = null,
        DateTimeOffset? time = null, string? nonce = null,
        TestDevice? signer = null, string? signatureOverride = null,
        string contentType = "application/json")
    {
        var request = new HttpRequestMessage(new HttpMethod(method), pathAndQuery);
        if (body is not null)
        {
            request.Content = new ByteArrayContent(body);
            request.Content.Headers.ContentType =
                new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        }

        if (device is not null)
        {
            var t = (time ?? DateTimeOffset.UtcNow).ToUniversalTime().ToString("O");
            var n = nonce ?? B64Url(RandomNumberGenerator.GetBytes(16));
            var sha = SHA256.HashData(body ?? []);
            var hex = Convert.ToHexString(sha).ToLowerInvariant();
            var message = "pn/v1/req\n" + method + "\n" + pathAndQuery + "\n"
                + vault + "\n" + device.Id + "\n" + t + "\n" + n + "\n" + hex;
            var signature = signatureOverride
                ?? B64Url((signer ?? device).Sign(message));
            request.Headers.TryAddWithoutValidation("X-PN-Vault", vault!);
            request.Headers.TryAddWithoutValidation("X-PN-Device", device.Id);
            request.Headers.TryAddWithoutValidation("X-PN-Time", t);
            request.Headers.TryAddWithoutValidation("X-PN-Nonce", n);
            request.Headers.TryAddWithoutValidation("X-PN-Signature", signature);
        }
        return await _http.SendAsync(request);
    }

    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    private static byte[] Json(object value)
        => JsonSerializer.SerializeToUtf8Bytes(value, JsonOpts);

    private static async Task<T?> ReadJson<T>(HttpResponseMessage response)
        => JsonSerializer.Deserialize<T>(await response.Content.ReadAsStringAsync(), JsonOpts);

    // ---- typed helpers ----

    public Task<HttpResponseMessage> CreateVaultAsync(string vaultId, byte[] genesisEntry)
        => SendAsync("POST", "/v1/vaults", Json(new { setupToken = ServiceFactory.SetupToken, vaultId, genesisEntry }));

    public Task<HttpResponseMessage> GetRosterAsync(TestDevice device, string vault)
        => SendAsync("GET", $"/v1/vaults/{vault}/roster", device: device, vault: vault);

    public Task<HttpResponseMessage> AppendRosterAsync(TestDevice device, string vault, byte[] entry)
        => SendAsync("POST", $"/v1/vaults/{vault}/roster", Json(new { entry }), device, vault);

    public Task<HttpResponseMessage> CreateInvitationAsync(
        TestDevice device, string vault, string invitationId, DateTimeOffset expiresAt)
        => SendAsync("POST", $"/v1/vaults/{vault}/invitations",
            Json(new { invitationId, expiresAt = expiresAt.ToString("O") }), device, vault);

    public Task<HttpResponseMessage> JoinAsync(string invitationId, object join)
        => SendAsync("POST", $"/v1/invitations/{invitationId}/join", Json(join));

    public async Task<JoinResponse?> GetJoinAsync(TestDevice device, string vault, string invitationId)
    {
        var response = await SendAsync("GET", $"/v1/vaults/{vault}/invitations/{invitationId}", device: device, vault: vault);
        response.EnsureSuccessStatusCode();
        return await ReadJson<JoinResponse>(response);
    }

    public Task<HttpResponseMessage> PutItemAsync(TestDevice device, string vault, string itemId, ItemRequest item)
        => SendAsync("PUT", $"/v1/vaults/{vault}/items/{itemId}", Json(item), device, vault);

    public async Task<ItemStatusResponse?> GetItemStatusAsync(TestDevice device, string vault, string itemId)
    {
        var response = await SendAsync("GET", $"/v1/vaults/{vault}/items/{itemId}", device: device, vault: vault);
        if (!response.IsSuccessStatusCode) return null;
        return await ReadJson<ItemStatusResponse>(response);
    }

    public async Task<InboxResponse?> GetInboxAsync(TestDevice device, string vault, long after = 0, int? limit = null)
    {
        var query = limit is null ? $"?after={after}" : $"?after={after}&limit={limit}";
        var response = await SendAsync("GET", $"/v1/vaults/{vault}/inbox{query}", device: device, vault: vault);
        if (!response.IsSuccessStatusCode) return null;
        return await ReadJson<InboxResponse>(response);
    }

    public Task<HttpResponseMessage> GetInboxRawAsync(TestDevice device, string vault, long after = 0)
        => SendAsync("GET", $"/v1/vaults/{vault}/inbox?after={after}", device: device, vault: vault);

    public Task<HttpResponseMessage> AckAsync(TestDevice device, string vault, long throughCursor)
        => SendAsync("POST", $"/v1/vaults/{vault}/inbox/ack", Json(new { throughCursor }), device, vault);

    public Task<HttpResponseMessage> PutChunkAsync(TestDevice device, string vault, string blobId, int index, byte[] data)
        => SendAsync("PUT", $"/v1/vaults/{vault}/blobs/{blobId}/chunks/{index}", data, device, vault,
            contentType: "application/octet-stream");

    public async Task<byte[]?> GetChunkAsync(TestDevice device, string vault, string blobId, int index)
    {
        var response = await SendAsync("GET", $"/v1/vaults/{vault}/blobs/{blobId}/chunks/{index}", device: device, vault: vault);
        return response.IsSuccessStatusCode ? await response.Content.ReadAsByteArrayAsync() : null;
    }

    public static HttpClient CreateClient(ServiceFactory factory) => factory.CreateClient();

    // ---- response DTOs (camelCase JSON) ----

    public sealed record JoinResponse(
        string DeviceId, string SignPublic, string KxPublic, string Label, string Mac);

    public sealed record ItemRequest(string Header, string Nonce, string Ciphertext, string Signature);

    public sealed record ItemResponse(string Header, string Nonce, string Ciphertext, string Signature);

    public sealed record ItemStatusResponse(List<string> Pending, List<string> Acknowledged, string ExpiresAt);

    public sealed record InboxEntryResponse(long Cursor, ItemResponse Item);

    public sealed record InboxResponse(List<InboxEntryResponse> Items, bool More);

    public sealed record ErrorResponse(string Code, string Message);

    public static async Task<ErrorResponse?> ReadError(HttpResponseMessage response)
    {
        var json = await response.Content.ReadAsStringAsync();
        try
        {
            return JsonSerializer.Deserialize<ErrorResponse>(json, JsonOpts);
        }
        catch
        {
            return null;
        }
    }
}
