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

    // Lookup attributes: a{ss} for SearchItems, nested under
    // "org.freedesktop.Secret.Item.Attributes" (also a{ss}) for CreateItem.
    private static readonly Dictionary<string, string> SearchAttributes = new()
    {
        ["xdg:schema"] = "org.freedesktop.Secret.Generic",
        ["app"] = "PrivateNotes",
        ["purpose"] = "lmk",
    };

    private static readonly Dictionary<string, object> CollectionProperties = new()
    {
        ["org.freedesktop.Secret.Collection.Label"] = "Private Notes",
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
    /// Secret Service item, addressed by <see cref="SearchAttributes"/>. The
    /// keystore envelope header already records the store id.</summary>
    public byte[] Protect(ReadOnlySpan<byte> plaintext)
    {
        var blob = plaintext.ToArray();
        RunAsync(async () =>
        {
            var session = await _session.Value.ConfigureAwait(false);
            var secret = SecretTuple(session, blob);
            var found = await FindItemAsync().ConfigureAwait(false);
            if (found is not null)
            {
                var item = _connection.CreateProxy<ISecretItem>(ServiceName, found.Value);
                await item.SetSecretAsync(secret).ConfigureAwait(false);
                return;
            }

            var collectionPath = await DefaultCollectionAsync().ConfigureAwait(false);
            var collection = _connection.CreateProxy<ISecretCollection>(ServiceName, collectionPath);
            // gnome-keyring's CreateItem takes (a{sv} properties, Secret, b
            // replace); label/type/attributes are nested property keys.
            var properties = new Dictionary<string, object>
            {
                ["org.freedesktop.Secret.Item.Label"] = ItemLabel,
                ["org.freedesktop.Secret.Item.Type"] = "org.freedesktop.Secret.Generic",
                ["org.freedesktop.Secret.Item.Attributes"] = SearchAttributes,
            };
            var (_, promptPath) = await collection
                .CreateItemAsync(properties, secret, replace: true)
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
            return secret.Item3; // (session, parameters, value, content_type)
        });
    }

    /// <summary>Protect stores into the service and returns empty: the "blob" is
    /// the item itself. Unprotect verifies presence and returns the stored LMK,
    /// which must equal what the caller expects via the vault envelope flow.</summary>
    private async Task<ObjectPath> OpenSessionAsync()
    {
        // OpenSession(s algorithm, v input): input is a Variant; for "plain"
        // it carries an empty string per the Secret Service spec.
        var (output, result) = await _service
            .OpenSessionAsync("plain", "")
            .ConfigureAwait(false);
        // "plain" sessions return an empty-string output; anything else means the
        // service negotiated DH-crypto which this protector does not implement.
        if (output is not string)
            throw new KeystoreUnavailableException("Secret Service did not accept plain session");
        return result;
    }

    private async Task<ObjectPath?> FindItemAsync()
    {
        var (unlocked, locked) = await _service.SearchItemsAsync(SearchAttributes).ConfigureAwait(false);
        if (unlocked.Length > 0) return unlocked[0];
        if (locked.Length == 0) return null;
        // Locked item: ask the service to unlock (may show a prompt) and retry once.
        await _service.UnlockAsync(locked).ConfigureAwait(false);
        await Task.Delay(250).ConfigureAwait(false);
        var (unlocked2, _) = await _service.SearchItemsAsync(SearchAttributes).ConfigureAwait(false);
        return unlocked2.Length > 0 ? unlocked2[0] : null;
    }

    private async Task<ObjectPath> DefaultCollectionAsync()
    {
        // gnome-keyring only supports the "default" alias; claiming it would
        // hijack the user's default collection. Prefer an existing collection
        // (e.g. "login") via the Collections property, then create an unaliased
        // one. SearchItems is service-wide, so items are found regardless.
        var path = await _service.ReadAliasAsync("default").ConfigureAwait(false);
        if (path != ObjectPath.Root) return path;

        var all = await _service.GetAllAsync().ConfigureAwait(false);
        if (all.TryGetValue("Collections", out var value) && value is ObjectPath[] { Length: > 0 } paths)
            return paths[0];

        var (collection, prompt) = await _service
            .CreateCollectionAsync(CollectionProperties, "")
            .ConfigureAwait(false);
        await PromptIfNeededAsync(prompt).ConfigureAwait(false);
        return collection;
    }

    private async Task PromptIfNeededAsync(ObjectPath promptPath)
    {
        if (promptPath == ObjectPath.Root) return;
        var prompt = _connection.CreateProxy<IPrompt>(ServiceName, promptPath);
        // Prompt(in s window-id): empty string = no parent window.
        await prompt.PromptAsync("").ConfigureAwait(false);
    }

    // Secret = (o session, ay parameters, ay value, s content_type).
    // For the "plain" session algorithm, parameters is an empty byte array.
    private static (ObjectPath, byte[], byte[], string) SecretTuple(
        ObjectPath session, byte[] value)
        => (session, [], value, ContentType);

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
    public interface ISecretService : IDBusObject
    {
        Task<(object Output, ObjectPath Result)> OpenSessionAsync(string algorithm, object input);
        Task<(ObjectPath[] Unlocked, ObjectPath[] Locked)> SearchItemsAsync(IDictionary<string, string> attributes);
        Task<(ObjectPath[] Unlocked, ObjectPath Prompt)> UnlockAsync(ObjectPath[] objects);
        Task<ObjectPath> ReadAliasAsync(string name);
        Task<(ObjectPath Collection, ObjectPath Prompt)> CreateCollectionAsync(
            IDictionary<string, object> properties, string alias);
        // Tmds.DBus property convention: maps to Properties.GetAll on this
        // interface (signature "s" -> "a{sv}").
        Task<IDictionary<string, object>> GetAllAsync();
    }

    [DBusInterface("org.freedesktop.Secret.Collection")]
    public interface ISecretCollection : IDBusObject
    {
        Task<(ObjectPath Item, ObjectPath Prompt)> CreateItemAsync(
            IDictionary<string, object> properties,
            (ObjectPath, byte[], byte[], string) secret, bool replace);
    }

    [DBusInterface("org.freedesktop.Secret.Item")]
    public interface ISecretItem : IDBusObject
    {
        Task<(ObjectPath, byte[], byte[], string)> GetSecretAsync(ObjectPath session);
        Task SetSecretAsync((ObjectPath, byte[], byte[], string) secret);
    }

    [DBusInterface("org.freedesktop.Secret.Prompt")]
    public interface IPrompt : IDBusObject
    {
        Task PromptAsync(string windowId);
    }
}
