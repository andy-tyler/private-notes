using PrivateNotes.Poc09.Service;

var builder = WebApplication.CreateBuilder(args);

// Resolved lazily through DI so host-level configuration overrides
// (e.g. WebApplicationFactory) are honoured.
builder.Services.AddSingleton(sp =>
{
    var dataDir = sp.GetRequiredService<IConfiguration>()["Pn:DataDir"] ?? "data";
    return new Store(Path.Combine(dataDir, "service.db"), LoadSchema());
});
builder.Services.AddSingleton(sp =>
{
    var dataDir = sp.GetRequiredService<IConfiguration>()["Pn:DataDir"] ?? "data";
    return new BlobStore(Path.Combine(dataDir, "blobs"));
});
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<RateLimiter>();

var app = builder.Build();

var store = app.Services.GetRequiredService<Store>();
await store.InitAsync();

app.UseMiddleware<DeviceAuthMiddleware>();

app.MapPost("/v1/vaults", Api.CreateVault);
app.MapGet("/v1/vaults/{vaultId}/roster", Api.GetRoster);
app.MapPost("/v1/vaults/{vaultId}/roster", Api.AppendRoster);
app.MapPost("/v1/vaults/{vaultId}/invitations", Api.CreateInvitation);
app.MapPost("/v1/invitations/{invitationId}/join", Api.Join);
app.MapGet("/v1/vaults/{vaultId}/invitations/{invitationId}", Api.GetJoin);
app.MapPut("/v1/vaults/{vaultId}/items/{itemId}", Api.PutItem);
app.MapGet("/v1/vaults/{vaultId}/items/{itemId}", Api.GetItemStatus);
app.MapGet("/v1/vaults/{vaultId}/inbox", Api.GetInbox);
app.MapPost("/v1/vaults/{vaultId}/inbox/ack", Api.AckInbox);
app.MapPut("/v1/vaults/{vaultId}/blobs/{blobId}/chunks/{index:int}", Api.PutChunk);
app.MapGet("/v1/vaults/{vaultId}/blobs/{blobId}/chunks/{index:int}", Api.GetChunk);

app.Run();

static string LoadSchema()
{
    var assembly = typeof(Store).Assembly;
    const string name = "PrivateNotes.Poc09.Service.server.sql";
    using var stream = assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException($"embedded resource {name} not found");
    using var reader = new StreamReader(stream);
    return reader.ReadToEnd();
}

public partial class Program;
