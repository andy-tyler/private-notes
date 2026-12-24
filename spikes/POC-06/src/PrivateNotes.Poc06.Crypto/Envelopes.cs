using NSec.Cryptography;

namespace PrivateNotes.Poc06.Crypto;

/// <summary>Thrown when a vault cannot be unlocked. Messages never contain
/// key material, passwords or secret bytes.</summary>
public sealed class VaultUnlockException : Exception
{
    public VaultUnlockException(string message) : base(message) { }
    public VaultUnlockException(string message, Exception inner) : base(message, inner) { }
}

/// <summary>
/// Passphrase envelope: Argon2id (t=3, m=64 MiB, p=1 per design/crypto.md)
/// derives the KEK that wraps the LMK with XChaCha20-Poly1305. Layout:
/// canonical-CBOR header || nonce(24) || ciphertext. The header is the AEAD
/// associated data, so parameter or salt tampering fails closed.
/// </summary>
public static class PassphraseEnvelope
{
    public const int OpsLimit = 3;
    public const long MemoryKiB = 64 * 1024; // 64 MiB
    public const int SaltSize = 16;          // crypto_pwhash_argon2id_SALTBYTES
    private const string KdfName = "argon2id";

    public static byte[] Seal(string password, ReadOnlySpan<byte> lmk)
    {
        if (string.IsNullOrEmpty(password)) throw new ArgumentException("password required", nameof(password));
        var salt = Primitives.RandomBytes(SaltSize);
        var header = Header(OpsLimit, MemoryKiB, salt);

        using var kek = Primitives.Argon2idKey(password, salt, OpsLimit, MemoryKiB);
        var sealedLmk = Primitives.AeadSeal(kek, lmk, header);

        var output = new byte[header.Length + sealedLmk.Length];
        header.CopyTo(output);
        sealedLmk.CopyTo(output.AsSpan(header.Length));
        return output;
    }

    /// <summary>Opens the envelope; returns null on wrong password or tampering.</summary>
    public static byte[]? Open(string password, ReadOnlySpan<byte> envelope)
    {
        CborReader.DecodePrefix(envelope, out var headerLen);
        var header = envelope[..headerLen];
        var (ops, memKiB, salt) = ParseHeader(header);
        if (ops is null || memKiB is null || salt is null) return null;

        using var kek = Primitives.Argon2idKey(password, salt, ops.Value, memKiB.Value);
        return Primitives.AeadOpen(kek, envelope[headerLen..], header);
    }

    private static byte[] Header(int ops, long memKiB, byte[] salt)
        => CanonicalCbor.EncodeMap(new (byte[], byte[])[]
        {
            (CanonicalCbor.EncodeText("v"), CanonicalCbor.EncodeUInt(1)),
            (CanonicalCbor.EncodeText("kdf"), CanonicalCbor.EncodeText(KdfName)),
            (CanonicalCbor.EncodeText("ops"), CanonicalCbor.EncodeUInt((ulong)ops)),
            (CanonicalCbor.EncodeText("memKiB"), CanonicalCbor.EncodeUInt((ulong)memKiB)),
            (CanonicalCbor.EncodeText("salt"), CanonicalCbor.EncodeBytes(salt)),
        });

    private static (int? Ops, long? MemKiB, byte[]? Salt) ParseHeader(ReadOnlySpan<byte> header)
    {
        try
        {
            if (CborReader.Decode(header) is not CborValue.CborMapV map) return (null, null, null);
            if (map.GetText("v") is not CborValue.CborUInt { Value: 1 }) return (null, null, null);
            if (map.GetText("kdf") is not CborValue.CborTextV { Value: KdfName }) return (null, null, null);
            var ops = map.GetText("ops") as CborValue.CborUInt;
            var mem = map.GetText("memKiB") as CborValue.CborUInt;
            var salt = map.GetText("salt") as CborValue.CborBytesV;
            if (ops is null || mem is null || salt is null || salt.Value.Length != SaltSize) return (null, null, null);
            return ((int)ops.Value, (long)mem.Value, salt.Value);
        }
        catch { return (null, null, null); }
    }
}

/// <summary>
/// OS-keystore envelope: the LMK protected directly by the platform keystore
/// (DPAPI / Secret Service / Android Keystore). Layout:
/// canonical-CBOR {v, store} || protector blob.
/// </summary>
public static class KeystoreEnvelope
{
    public static byte[] Seal(IKeyProtector protector, ReadOnlySpan<byte> lmk)
    {
        var header = CanonicalCbor.EncodeMap(new (byte[], byte[])[]
        {
            (CanonicalCbor.EncodeText("v"), CanonicalCbor.EncodeUInt(1)),
            (CanonicalCbor.EncodeText("store"), CanonicalCbor.EncodeText(protector.StoreId)),
        });
        var blob = protector.Protect(lmk);
        var output = new byte[header.Length + blob.Length];
        header.CopyTo(output);
        blob.CopyTo(output.AsSpan(header.Length));
        return output;
    }

    /// <summary>Returns (storeId, blob). Null on malformed input.</summary>
    public static (string StoreId, byte[] Blob)? Parse(ReadOnlySpan<byte> envelope)
    {
        try
        {
            var header = CborReader.DecodePrefix(envelope, out var headerLen);
            _ = header;
            if (header is not CborValue.CborMapV map) return null;
            if (map.GetText("v") is not CborValue.CborUInt { Value: 1 }) return null;
            if (map.GetText("store") is not CborValue.CborTextV store) return null;
            return (store.Value, envelope[headerLen..].ToArray());
        }
        catch { return null; }
    }
}

/// <summary>
/// The vault document: canonical CBOR map holding whichever LMK envelopes exist
/// plus the public halves of the device and recovery key pairs.
/// </summary>
public sealed class VaultDocument
{
    public byte[]? PassphraseEnvelope { get; init; }
    public byte[]? KeystoreEnvelope { get; init; }
    public byte[]? RecoveryEnvelope { get; init; }
    public required byte[] DeviceSignPublic { get; init; }
    public required byte[] DeviceKxPublic { get; init; }
    public required byte[] RecoveryKxPublic { get; init; }
    public required byte[] AuthorityPublic { get; init; }

    public byte[] Serialize()
    {
        var lmkPairs = new List<(byte[], byte[])>();
        if (PassphraseEnvelope is { } p) lmkPairs.Add((T("passphrase"), CanonicalCbor.EncodeBytes(p)));
        if (KeystoreEnvelope is { } k) lmkPairs.Add((T("keystore"), CanonicalCbor.EncodeBytes(k)));
        if (RecoveryEnvelope is { } r) lmkPairs.Add((T("recovery"), CanonicalCbor.EncodeBytes(r)));

        return CanonicalCbor.EncodeMap(new (byte[], byte[])[]
        {
            (T("v"), CanonicalCbor.EncodeUInt(1)),
            (T("lmk"), CanonicalCbor.EncodeMap(lmkPairs)),
            (T("pub"), CanonicalCbor.EncodeMap(new (byte[], byte[])[]
            {
                (T("sign"), CanonicalCbor.EncodeBytes(DeviceSignPublic)),
                (T("kx"), CanonicalCbor.EncodeBytes(DeviceKxPublic)),
                (T("recoveryKx"), CanonicalCbor.EncodeBytes(RecoveryKxPublic)),
                (T("authority"), CanonicalCbor.EncodeBytes(AuthorityPublic)),
            })),
        });
    }

    public static VaultDocument Parse(ReadOnlySpan<byte> data)
    {
        CborValue value;
        try
        {
            value = CborReader.Decode(data);
        }
        catch (Exception e) when (e is FormatException or ArgumentException)
        {
            throw new VaultUnlockException("vault document is not valid CBOR", e);
        }
        if (value is not CborValue.CborMapV map) throw new VaultUnlockException("vault document is not a CBOR map");
        if (map.GetText("v") is not CborValue.CborUInt { Value: 1 })
            throw new VaultUnlockException("unsupported vault document version");
        var lmk = map.GetText("lmk") as CborValue.CborMapV
            ?? throw new VaultUnlockException("vault document missing lmk section");
        var pub = map.GetText("pub") as CborValue.CborMapV
            ?? throw new VaultUnlockException("vault document missing pub section");

        static byte[]? OptBytes(CborValue.CborMapV m, string key)
            => (m.GetText(key) as CborValue.CborBytesV)?.Value;
        static byte[] ReqBytes(CborValue.CborMapV m, string key)
            => OptBytes(m, key) ?? throw new VaultUnlockException($"vault document missing pub.{key}");

        return new VaultDocument
        {
            PassphraseEnvelope = OptBytes(lmk, "passphrase"),
            KeystoreEnvelope = OptBytes(lmk, "keystore"),
            RecoveryEnvelope = OptBytes(lmk, "recovery"),
            DeviceSignPublic = ReqBytes(pub, "sign"),
            DeviceKxPublic = ReqBytes(pub, "kx"),
            RecoveryKxPublic = ReqBytes(pub, "recoveryKx"),
            AuthorityPublic = ReqBytes(pub, "authority"),
        };
    }

    private static byte[] T(string s) => CanonicalCbor.EncodeText(s);
}

/// <summary>Vault lifecycle: create, persist, unlock via passphrase, OS
/// keystore or recovery secret.</summary>
public static class Vault
{
    /// <summary>Creates a new vault document. Passphrase and/or OS keystore
    /// envelopes are optional; the recovery envelope is always created so the
    /// vault can be restored from the recovery secret alone. Returns the vault
    /// document plus the raw 32-byte recovery secret, which the caller must
    /// display once (see <see cref="RecoverySecret.Format"/>) and never store.</summary>
    public static (VaultDocument Document, byte[] RecoverySecret) CreateNew(
        string? passphrase = null, IKeyProtector? osProtector = null)
    {
        using var keys = VaultKeys.Create();
        var recoverySecret = keys.RecoverySecret.ToArray();
        var recoveryContext = RecoveryContextHeader();
        var document = new VaultDocument
        {
            PassphraseEnvelope = passphrase is null ? null : PassphraseEnvelope.Seal(passphrase, keys.Lmk),
            KeystoreEnvelope = osProtector is null ? null : KeystoreEnvelope.Seal(osProtector, keys.Lmk),
            RecoveryEnvelope = SealedBox.Seal(keys.RecoveryKxPublic, recoveryContext, keys.Lmk),
            DeviceSignPublic = keys.DeviceSignPublic,
            DeviceKxPublic = keys.DeviceKxPublic,
            RecoveryKxPublic = keys.RecoveryKxPublic,
            AuthorityPublic = keys.AuthorityPublic,
        };
        return (document, recoverySecret);
    }

    /// <summary>Recovery-envelope context header; must match at open time.</summary>
    public static byte[] RecoveryContextHeader()
        => CanonicalCbor.EncodeMap(new (byte[], byte[])[]
        {
            (CanonicalCbor.EncodeText("v"), CanonicalCbor.EncodeUInt(1)),
            (CanonicalCbor.EncodeText("purpose"), CanonicalCbor.EncodeText("pn/v1/lmk-recovery")),
        });

    public static byte[] UnlockWithPassphrase(byte[] vaultBytes, string password)
    {
        var doc = VaultDocument.Parse(vaultBytes);
        if (doc.PassphraseEnvelope is not { } env)
            throw new VaultUnlockException("vault has no passphrase envelope");
        return PassphraseEnvelope.Open(password, env)
            ?? throw new VaultUnlockException("passphrase unlock failed");
    }

    public static byte[] UnlockWithOsKeystore(byte[] vaultBytes, IKeyProtector protector)
    {
        var doc = VaultDocument.Parse(vaultBytes);
        if (doc.KeystoreEnvelope is not { } env)
            throw new VaultUnlockException("vault has no OS-keystore envelope");
        var parsed = KeystoreEnvelope.Parse(env)
            ?? throw new VaultUnlockException("malformed keystore envelope");
        if (!string.Equals(parsed.StoreId, protector.StoreId, StringComparison.Ordinal))
            throw new VaultUnlockException("keystore envelope was sealed by a different store");
        try
        {
            return protector.Unprotect(parsed.Blob);
        }
        catch (Exception e) when (e is not VaultUnlockException)
        {
            throw new VaultUnlockException("OS-keystore unlock failed", e);
        }
    }

    /// <summary>Restores the LMK from the 32-byte recovery secret. Fails closed
    /// on a wrong secret or any tampering.</summary>
    public static byte[] UnlockWithRecoverySecret(byte[] vaultBytes, byte[] recoverySecret)
    {
        var doc = VaultDocument.Parse(vaultBytes);
        if (doc.RecoveryEnvelope is not { } env)
            throw new VaultUnlockException("vault has no recovery envelope");
        var (kx, _) = VaultKeys.DeriveRecoveryPairs(recoverySecret);
        var lmk = SealedBox.Open(kx, RecoveryContextHeader(), env);
        kx.Dispose();
        return lmk ?? throw new VaultUnlockException("recovery unlock failed");
    }
}
