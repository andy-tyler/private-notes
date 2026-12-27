using System.Text;
using Microsoft.Data.Sqlite;
using NSec.Cryptography;
using PrivateNotes.Poc06.Crypto;

namespace PrivateNotes.Poc09.Service;

/// <summary>Parsed fields of a roster entry (docs/design/crypto.md). The
/// service treats entries as routing metadata; signature verification is a
/// client responsibility.</summary>
public sealed record RosterFields(
    long Index,
    string VaultId,
    byte[] PreviousHash,
    string Action,
    string? DeviceId,
    byte[]? SignPublic);

public static class RosterEntry
{
    public static bool TryParse(ReadOnlySpan<byte> entry, out RosterFields fields, out string error)
    {
        fields = null!;
        error = "";
        CborValue.CborMapV map;
        try
        {
            map = CborReader.Decode(entry) as CborValue.CborMapV
                ?? throw new FormatException("roster entry is not a map");
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException)
        {
            error = "malformed CBOR";
            return false;
        }

        var index = GetUInt(map, "index");
        var vaultId = GetText(map, "vaultId");
        var previousHash = GetBytes(map, "previousHash") ?? [];
        var action = GetText(map, "action");
        var deviceId = GetText(map, "deviceId");
        var signPublic = GetBytes(map, "signPublic");

        if (index is null || vaultId is null || action is null)
        {
            error = "missing required fields";
            return false;
        }
        if (action is not ("add" or "revoke"))
        {
            error = "unknown action";
            return false;
        }
        if (action == "add" && (deviceId is null || signPublic is null))
        {
            error = "add entry missing device fields";
            return false;
        }
        if (action == "revoke" && deviceId is null)
        {
            error = "revoke entry missing deviceId";
            return false;
        }

        fields = new RosterFields((long)index.Value, vaultId, previousHash, action, deviceId, signPublic);
        return true;
    }

    private static ulong? GetUInt(CborValue.CborMapV map, string key)
        => map.GetText(key) switch
        {
            CborValue.CborUInt u => u.Value,
            CborValue.CborNInt n when n.Value >= 0 => (ulong)n.Value,
            _ => null,
        };

    private static string? GetText(CborValue.CborMapV map, string key)
        => map.GetText(key) is CborValue.CborTextV t ? t.Value : null;

    private static byte[]? GetBytes(CborValue.CborMapV map, string key)
        => map.GetText(key) is CborValue.CborBytesV b ? b.Value : null;
}

/// <summary>Parsed sync-item header (docs/design/crypto.md "Sync item").</summary>
public sealed record ItemHeaderFields(
    ulong Version,
    ulong Suite,
    string ItemId,
    string VaultId,
    string SenderId);

public static class ItemHeader
{
    public const ulong SupportedVersion = 1;
    public const ulong SupportedSuite = 1;

    public static bool TryParse(ReadOnlySpan<byte> header, out ItemHeaderFields fields, out string error)
    {
        fields = null!;
        error = "";
        CborValue.CborMapV map;
        try
        {
            map = CborReader.Decode(header) as CborValue.CborMapV
                ?? throw new FormatException("item header is not a map");
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException)
        {
            error = "malformed CBOR";
            return false;
        }

        var v = GetUInt(map, "v");
        var suite = GetUInt(map, "suite");
        var itemId = GetText(map, "itemId");
        var vaultId = GetText(map, "vaultId");
        var senderId = GetText(map, "senderId");
        if (v is null || suite is null || itemId is null || vaultId is null || senderId is null)
        {
            error = "missing required fields";
            return false;
        }
        fields = new ItemHeaderFields(v.Value, suite.Value, itemId, vaultId, senderId);
        return true;
    }

    private static ulong? GetUInt(CborValue.CborMapV map, string key)
        => map.GetText(key) switch
        {
            CborValue.CborUInt u => u.Value,
            CborValue.CborNInt n when n.Value >= 0 => (ulong)n.Value,
            _ => null,
        };

    private static string? GetText(CborValue.CborMapV map, string key)
        => map.GetText(key) is CborValue.CborTextV t ? t.Value : null;
}

/// <summary>Verifies the sync-item signature from docs/design/crypto.md:
/// Ed25519(senderSign, "pn/v1/item" || header || nonce || ciphertext).</summary>
public static class ItemSignature
{
    private static readonly byte[] Prefix = Encoding.ASCII.GetBytes("pn/v1/item");

    public static bool Verify(byte[] signPublic, byte[] header, byte[] nonce, byte[] ciphertext, byte[] signature)
    {
        try
        {
            var message = new byte[Prefix.Length + header.Length + nonce.Length + ciphertext.Length];
            Prefix.CopyTo(message, 0);
            header.CopyTo(message, Prefix.Length);
            nonce.CopyTo(message, Prefix.Length + header.Length);
            ciphertext.CopyTo(message, Prefix.Length + header.Length + nonce.Length);
            var publicKey = PublicKey.Import(SignatureAlgorithm.Ed25519, signPublic, KeyBlobFormat.RawPublicKey);
            return SignatureAlgorithm.Ed25519.Verify(publicKey, message, signature);
        }
        catch (Exception)
        {
            // Malformed keys or signatures must fail closed, never throw.
            return false;
        }
    }
}
