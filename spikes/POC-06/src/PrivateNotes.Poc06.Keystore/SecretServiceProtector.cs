using System.Runtime.Versioning;
using Tmds.DBus;
using PrivateNotes.Poc06.Crypto;

namespace PrivateNotes.Poc06.Keystore;

/// <summary>
/// freedesktop Secret Service protector (gnome-keyring, KWallet, KeePassXC).
/// Stores the LMK as a Secret Service item with the "plain" session algorithm:
/// no DH exchange, the item value is the raw LMK. Requires an unlocked session
/// bus; when the service or a collection prompt cannot be satisfied this throws
/// <see cref="KeystoreUnavailableException"/> and the caller falls back to
/// passphrase-only unlock per docs/design/crypto.md.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class SecretServiceProtector : IKeyProtector, IAsyncDisposable
{
    public const string StoreIdValue = "secret-service";

    private const string ServiceName = "org.freedesktop.secrets";
    private const string ItemLabel = "Private Notes local master key";
    private const string ContentType = "application/octet-stream";

    private static readonly ObjectPath ServicePath = new("/org/freedesktop/secrets");

    private static readonly Dictionary<string, object> ItemAttributes = new()
    {
        ["xdg:schema"] = "org.freedesktop.Secret.Generic",
        ["app"] = "PrivateNotes",
        ["purpose"] = "lmk",
    };

    private readonly Connection _connection;
    private readonly ISecretService _service;
    private readonly Lazy<Task<ObjectPath>> _session = null!;

    private SecretServiceProtector(Connection connection)
    {
        _connection = connection;
        _service = connection.CreateProxy<ISecretService>(ServiceName, ServicePath);
        _session = new Lazy<Task<ObjectPath>>(OpenSessionAsync);
    }

    public string StoreId => StoreIdValue;

    /// <summary>Probes the session bus and Secret Service; throws
    /// <see cref="KeystoreUnavailableException"/> when unavailable.</summary>
    public static async Task<SecretServiceProtector> CreateAsync(CancellationToken ct = default)
    {
        try
        {
            var connection = Connection.Session;
            await connection.ConnectAsync().ConfigureAwait(false);
            var protector = new SecretServiceProtector(connection);
            // Force session open so failures surface here, not mid-unlock.
            _ = await protector._session.Value.ConfigureAwait(false);
            return protector;
        }
        catch (Exception e) when (e is not KeystoreUnavailableException)
        {
            throw new KeystoreUnavailableException("Secret Service unavailable", e);
        }
    }

    /// <summary>Synchronous factory for the spike; blocks on the bus probe.</summary>
    public static SecretServiceProtector Create()
        => CreateAsync().GetAwaiter().GetResult();

    /// <summary>The protected "blob" is empty: the LMK itself lives in the
    /// Secret Service item, addressed by <see cref="ItemAttributes"/>. The
    /// keystore envelope header already records the store id.</summary>
    public byte[] Protect(ReadOnlySpan<byte> plaintext)
    {
        var blob = plaintext.ToArray();
        RunAsync(async () =>
        {
            var session = await _session.Value.ConfigureAwait(false);
            var secret = SecretTuple(session, new Dictionary<string, object>(), blob);
            var found = await FindItemAsync().ConfigureAwait(false);
            if (found is not null)
            {
                var item = _connection.CreateProxy<ISecretItem>(ServiceName, found.Value);
                await item.SetSecretAsync(secret).ConfigureAwait(false);
                return;
            }

            var collectionPath = await DefaultCollectionAsync().ConfigureAwait(false);
            var collection = _connection.CreateProxy<ISecretCollection>(ServiceName, collectionPath);
            var (_, promptPath) = await collection
                .CreateItemAsync(ItemLabel, ItemAttributes, secret, replace: true)
                .ConfigureAwait(false);
            await PromptIfNeededAsync(promptPath).ConfigureAwait(false);
        });
        return [];
    }

    /// <summary>Fetches the LMK stored by <see cref="Protect"/>; the input blob
    /// is the empty marker and is not needed to locate the item.</summary>
    public byte[] Unprotect(ReadOnlySpan<byte> protectedBlob)
    {
        _ = protectedBlob;
        return RunAsync(async () =>
        {
            var session = await _session.Value.ConfigureAwait(false);
            var found = await FindItemAsync().ConfigureAwait(false)
                ?? throw new KeystoreUnavailableException("no Secret Service item for vault key");
            var item = _connection.CreateProxy<ISecretItem>(ServiceName, found);
            var secret = await item.GetSecretAsync(session).ConfigureAwait(false);
            return secret.Item3;
        });
    }

    /// <summary>Protect stores into the service and returns empty: the "blob" is
    /// the item itself. Unprotect verifies presence and returns the stored LMK,
    /// which must equal what the caller expects via the vault envelope flow.</summary>
    private async Task<ObjectPath> OpenSessionAsync()
    {
        var (output, result) = await _service
            .OpenSessionAsync("plain", new Dictionary<string, object>())
            .ConfigureAwait(false);
        // "plain" sessions return an empty-string output; anything else means the
        // service negotiated DH-crypto which this protector does not implement.
        if (output is not string)
            throw new KeystoreUnavailableException("Secret Service did not accept plain session");
        return result;
    }

    private async Task<ObjectPath?> FindItemAsync()
    {
        var (unlocked, locked) = await _service.SearchItemsAsync(ItemAttributes).ConfigureAwait(false);
        if (unlocked.Length > 0) return unlocked[0];
        if (locked.Length == 0) return null;
        // Locked item: ask the service to unlock (may show a prompt) and retry once.
        await _service.UnlockAsync(locked).ConfigureAwait(false);
        await Task.Delay(250).ConfigureAwait(false);
        var (unlocked2, _) = await _service.SearchItemsAsync(ItemAttributes).ConfigureAwait(false);
        return unlocked2.Length > 0 ? unlocked2[0] : null;
    }

    private async Task<ObjectPath> DefaultCollectionAsync()
    {
        var props = _connection.CreateProxy<IDBusProperties>(ServiceName, ServicePath);
        var collections = await props.GetAsync("org.freedesktop.Secret.Service", "Collections")
            .ConfigureAwait(false);
        if (collections is not ObjectPath[] { Length: > 0 } paths)
            throw new KeystoreUnavailableException("Secret Service has no collections");
        return paths[0];
    }

    private async Task PromptIfNeededAsync(ObjectPath promptPath)
    {
        if (promptPath == ObjectPath.Root) return;
        var prompt = _connection.CreateProxy<IPrompt>(ServiceName, promptPath);
        await prompt.PromptAsync().ConfigureAwait(false);
    }

    private static (ObjectPath, IDictionary<string, object>, byte[], string) SecretTuple(
        ObjectPath session, IDictionary<string, object> parameters, byte[] value)
        => (session, parameters, value, ContentType);

    private static T RunAsync<T>(Func<Task<T>> work)
    {
        try { return work().GetAwaiter().GetResult(); }
        catch (Exception e) when (e is not KeystoreUnavailableException)
        { throw new KeystoreUnavailableException("Secret Service operation failed", e); }
    }

    private static void RunAsync(Func<Task> work)
    {
        try { work().GetAwaiter().GetResult(); }
        catch (Exception e) when (e is not KeystoreUnavailableException)
        { throw new KeystoreUnavailableException("Secret Service operation failed", e); }
    }

    public async ValueTask DisposeAsync() => _connection.Dispose();

    [DBusInterface("org.freedesktop.Secret.Service")]
    private interface ISecretService : IDBusObject
    {
        Task<(object Output, ObjectPath Result)> OpenSessionAsync(string algorithm, IDictionary<string, object> input);
        Task<(ObjectPath[] Unlocked, ObjectPath[] Locked)> SearchItemsAsync(IDictionary<string, object> attributes);
        Task<(ObjectPath[] Unlocked, ObjectPath[] Prompt)> UnlockAsync(ObjectPath[] objects);
    }

    [DBusInterface("org.freedesktop.Secret.Collection")]
    private interface ISecretCollection : IDBusObject
    {
        Task<(ObjectPath Item, ObjectPath Prompt)> CreateItemAsync(
            string label, IDictionary<string, object> properties,
            (ObjectPath, IDictionary<string, object>, byte[], string) secret, bool replace);
    }

    [DBusInterface("org.freedesktop.Secret.Item")]
    private interface ISecretItem : IDBusObject
    {
        Task<(ObjectPath, IDictionary<string, object>, byte[], string)> GetSecretAsync(ObjectPath session);
        Task SetSecretAsync((ObjectPath, IDictionary<string, object>, byte[], string) secret);
    }

    [DBusInterface("org.freedesktop.Secret.Prompt")]
    private interface IPrompt : IDBusObject
    {
        Task PromptAsync();
    }

    [DBusInterface("org.freedesktop.DBus.Properties",
        GetPropertyMethod = "GetAsync",
        SetPropertyMethod = "SetAsync",
        GetAllPropertiesMethod = "GetAllAsync")]
    private interface IDBusProperties : IDBusObject
    {
        Task<object> GetAsync(string interfaceName, string propertyName);
    }
}
