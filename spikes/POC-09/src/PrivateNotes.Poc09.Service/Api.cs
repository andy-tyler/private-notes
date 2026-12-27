using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace PrivateNotes.Poc09.Service;

/// <summary>Minimal-API handlers for api/openapi.yaml. All errors use the
/// {code, message} shape from docs/design/sync-protocol.md.</summary>
public static class Api
{
    private const int DefaultInboxLimit = 100;
    private const int MaxInboxLimit = 500;
    private static readonly TimeSpan InvitationLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan InvitationClockSkew = TimeSpan.FromMinutes(1);

    private static IResult Err(int status, string code, string message)
        => Results.Json(new ErrorBody(code, message), statusCode: status);

    private static DeviceAuth Auth(HttpContext ctx)
        => (DeviceAuth)ctx.Items["pn:auth"]!;

    private static bool TokensEqual(string presented, string expected)
    {
        var a = System.Text.Encoding.UTF8.GetBytes(presented);
        var b = System.Text.Encoding.UTF8.GetBytes(expected);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    // POST /v1/vaults (open; setup token)
    public static async Task<IResult> CreateVault(
        CreateVaultBody body, Store store, IConfiguration config, TimeProvider timeProvider)
    {
        var setupToken = config["Pn:SetupToken"];
        if (setupToken is null || body.SetupToken is null
            || !TokensEqual(body.SetupToken, setupToken))
            return Err(401, "unauthorized", "bad setup token");

        if (!RosterEntry.TryParse(body.GenesisEntry, out var genesis, out var parseError))
            return Err(400, "invalid_request", $"genesis entry: {parseError}");
        if (genesis.Index != 0 || genesis.VaultId != body.VaultId)
            return Err(400, "invalid_request", "genesis entry must be index 0 for this vault");

        var device = genesis.Action == "add" && genesis.DeviceId is not null
            ? new DeviceRow(genesis.SignPublic!, false)
            : null;
        var created = await store.CreateVaultAsync(
            body.VaultId, body.GenesisEntry, genesis, device, timeProvider.GetUtcNow());
        return created ? Results.StatusCode(201) : Err(409, "conflict", "vault exists");
    }

    // GET /v1/vaults/{vaultId}/roster
    public static async Task<IResult> GetRoster(string vaultId, Store store)
        => Results.Ok(new RosterResponse(await store.GetRosterAsync(vaultId)));

    // POST /v1/vaults/{vaultId}/roster
    public static async Task<IResult> AppendRoster(
        string vaultId, RosterEntryBody body, Store store, TimeProvider timeProvider)
    {
        if (!RosterEntry.TryParse(body.Entry, out var fields, out var parseError))
            return Err(400, "invalid_request", $"roster entry: {parseError}");
        if (fields.VaultId != vaultId)
            return Err(400, "invalid_request", "entry vaultId does not match route");

        var result = await store.AppendRosterAsync(
            vaultId, body.Entry, fields, timeProvider.GetUtcNow());
        return result switch
        {
            AppendRosterResult.Ok => Results.StatusCode(201),
            AppendRosterResult.VaultNotFound => Err(404, "not_found", "vault not found"),
            _ => Err(409, "roster_conflict", "roster head changed"),
        };
    }

    // POST /v1/vaults/{vaultId}/invitations
    public static async Task<IResult> CreateInvitation(
        string vaultId, InvitationBody body, Store store, TimeProvider timeProvider)
    {
        if (!DateTimeOffset.TryParse(body.ExpiresAt, out var expiresAt))
            return Err(400, "invalid_request", "expiresAt must be RFC 3339");
        var now = timeProvider.GetUtcNow();
        if (expiresAt <= now || expiresAt > now + InvitationLifetime + InvitationClockSkew)
            return Err(400, "invalid_request", "expiresAt must be within the next 10 minutes");

        var created = await store.CreateInvitationAsync(vaultId, body.InvitationId, expiresAt);
        return created
            ? Results.Json(new { invitationId = body.InvitationId, expiresAt = body.ExpiresAt }, statusCode: 201)
            : Err(409, "conflict", "invitation exists");
    }

    // POST /v1/invitations/{invitationId}/join (open)
    public static async Task<IResult> Join(
        string invitationId, HttpRequest request, Store store, TimeProvider timeProvider)
    {
        using var ms = new MemoryStream();
        await request.Body.CopyToAsync(ms, request.HttpContext.RequestAborted);
        var joinBytes = ms.ToArray();

        JoinBody? join;
        try
        {
            join = JsonSerializer.Deserialize<JoinBody>(joinBytes, JsonOptions.Web);
        }
        catch (JsonException)
        {
            return Err(400, "invalid_request", "malformed join request");
        }
        if (join is null || join.DeviceId is null || join.SignPublic is null
            || join.KxPublic is null || join.Label is null || join.Mac is null)
            return Err(400, "invalid_request", "missing join fields");

        var result = await store.SaveJoinAsync(invitationId, joinBytes, timeProvider.GetUtcNow());
        return result switch
        {
            SaveJoinResult.Saved => Results.StatusCode(202),
            SaveJoinResult.NotFound => Err(404, "not_found", "invitation not found"),
            SaveJoinResult.Expired => Err(410, "expired", "invitation expired"),
            _ => Err(409, "conflict", "invitation already used"),
        };
    }

    // GET /v1/vaults/{vaultId}/invitations/{invitationId}
    public static async Task<IResult> GetJoin(
        string vaultId, string invitationId, Store store)
    {
        var inv = await store.GetInvitationAsync(invitationId);
        if (inv is null || inv.Value.VaultId != vaultId || inv.Value.JoinRequest is null)
            return Err(404, "not_found", "no join request");
        JoinBody? join;
        try
        {
            join = JsonSerializer.Deserialize<JoinBody>(inv.Value.JoinRequest, JsonOptions.Web);
        }
        catch (JsonException)
        {
            return Err(500, "internal", "stored join request is unreadable");
        }
        return join is null ? Err(404, "not_found", "no join request") : Results.Ok(join);
    }

    // PUT /v1/vaults/{vaultId}/items/{itemId}
    public static async Task<IResult> PutItem(
        string vaultId, string itemId, ItemBody body, Store store,
        HttpContext context, TimeProvider timeProvider)
    {
        if (body.Header is null || body.Nonce is null || body.Ciphertext is null || body.Signature is null)
            return Err(400, "invalid_request", "missing item fields");
        if (body.Ciphertext.Length > Store.MaxCiphertextBytesPerItem)
            return Err(413, "too_large", "item exceeds 1 MiB");

        var auth = Auth(context);
        if (!ItemHeader.TryParse(body.Header, out var header, out var headerError))
            return Err(400, "invalid_request", $"item header: {headerError}");
        if (header.Version != ItemHeader.SupportedVersion || header.Suite != ItemHeader.SupportedSuite)
            return Err(400, "unsupported_version", "unknown item version or suite");
        if (header.ItemId != itemId || header.VaultId != vaultId)
            return Err(400, "invalid_request", "header does not match route");
        if (header.SenderId != auth.DeviceId)
            return Err(401, "unauthorized", "senderId does not match authenticated device");
        if (!ItemSignature.Verify(auth.SignPublic, body.Header, body.Nonce, body.Ciphertext, body.Signature))
            return Err(401, "unauthorized", "bad item signature");

        var result = await store.PutItemAsync(
            vaultId, itemId, auth.DeviceId, body, timeProvider.GetUtcNow());
        return result switch
        {
            PutItemResult.Created => Results.StatusCode(201),
            PutItemResult.Duplicate => Results.StatusCode(200),
            PutItemResult.VaultNotFound => Err(404, "not_found", "vault not found"),
            PutItemResult.QuotaExceeded => Err(507, "quota", "vault quota exceeded"),
            _ => Err(409, "conflict", "item id already used with different content"),
        };
    }

    // GET /v1/vaults/{vaultId}/items/{itemId}
    public static async Task<IResult> GetItemStatus(
        string vaultId, string itemId, Store store)
    {
        var status = await store.GetItemStatusAsync(vaultId, itemId);
        return status is null
            ? Err(404, "not_found", "item not found")
            : Results.Ok(new ItemStatusBody(status.Value.Pending, status.Value.Acknowledged, status.Value.ExpiresAt));
    }

    // GET /v1/vaults/{vaultId}/inbox?after&limit
    public static async Task<IResult> GetInbox(
        string vaultId, long? after, int? limit,
        Store store, HttpContext context, TimeProvider timeProvider)
    {
        var cursor = after ?? 0;
        var pageSize = limit ?? DefaultInboxLimit;
        if (cursor < 0 || pageSize < 1 || pageSize > MaxInboxLimit)
            return Err(400, "invalid_request", "bad cursor or limit");

        var auth = Auth(context);
        var result = await store.GetInboxAsync(
            vaultId, auth.DeviceId, cursor, pageSize, timeProvider.GetUtcNow());
        if (result.ExpiredPending)
            return Err(410, "resync_required", "cursor predates item expiry");
        return Results.Ok(await store.BuildInboxAsync(result));
    }

    // POST /v1/vaults/{vaultId}/inbox/ack
    public static async Task<IResult> AckInbox(
        string vaultId, AckBody body, Store store, HttpContext context, TimeProvider timeProvider)
    {
        if (body.ThroughCursor < 0)
            return Err(400, "invalid_request", "bad cursor");
        var auth = Auth(context);
        await store.AckAsync(vaultId, auth.DeviceId, body.ThroughCursor, timeProvider.GetUtcNow());
        return Results.Ok(new { });
    }

    // PUT /v1/vaults/{vaultId}/blobs/{blobId}/chunks/{index}
    public static async Task<IResult> PutChunk(
        string vaultId, string blobId, int index, HttpRequest request, BlobStore blobs)
    {
        if (!BlobStore.IsSafeId(vaultId) || !BlobStore.IsSafeId(blobId)
            || index < 0 || index > 1_000_000)
            return Err(400, "invalid_request", "bad blob coordinates");

        using var ms = new MemoryStream();
        await request.Body.CopyToAsync(ms, request.HttpContext.RequestAborted);
        var data = ms.ToArray();
        if (data.Length > BlobStore.MaxChunkBytes)
            return Err(413, "too_large", "chunk exceeds limit");

        await blobs.PutAsync(vaultId, blobId, index, data, request.HttpContext.RequestAborted);
        return Results.Ok(new { });
    }

    // GET /v1/vaults/{vaultId}/blobs/{blobId}/chunks/{index}
    public static async Task<IResult> GetChunk(
        string vaultId, string blobId, int index, BlobStore blobs,
        HttpContext context, TimeProvider timeProvider)
    {
        if (!BlobStore.IsSafeId(vaultId) || !BlobStore.IsSafeId(blobId)
            || index < 0 || index > 1_000_000)
            return Err(400, "invalid_request", "bad blob coordinates");

        var data = await blobs.GetAsync(
            vaultId, blobId, index, timeProvider.GetUtcNow(), context.RequestAborted);
        return data is null
            ? Err(404, "not_found", "chunk not found")
            : Results.File(data, "application/octet-stream");
    }

    private static class JsonOptions
    {
        public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    }
}
