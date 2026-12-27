using NSec.Cryptography;

namespace PrivateNotes.Poc06.Crypto;

/// <summary>
/// The key hierarchy from docs/design/crypto.md: a random 32-byte local master
/// key (LMK) per device; database and object-wrap keys are HKDF subkeys that
/// are never stored; device signing/agreement pairs and the epoch key are
/// random; the 32-byte recovery secret derives the recovery agreement and
/// authority signing pairs by HKDF.
/// </summary>
public sealed class VaultKeys : IDisposable
{
    public const int KeySize = 32;

    private VaultKeys() { }

    /// <summary>32-byte local master key. Never persisted outside envelopes.</summary>
    public byte[] Lmk { get; private set; } = [];

    /// <summary>HKDF(LMK, "pn/v1/db"); never stored.</summary>
    public byte[] DbKey { get; private set; } = [];

    /// <summary>HKDF(LMK, "pn/v1/object"); wraps one random key per attachment.</summary>
    public byte[] ObjectWrapKey { get; private set; } = [];

    /// <summary>Random per-device Ed25519 signing pair.</summary>
    public Key DeviceSign { get; private set; } = null!;

    /// <summary>Random per-device X25519 agreement pair.</summary>
    public Key DeviceKx { get; private set; } = null!;

    /// <summary>Random 32-byte sync epoch key (epoch 1 at vault creation).</summary>
    public byte[] EpochKey { get; private set; } = [];

    /// <summary>Random 32-byte recovery secret; shown once, never stored.</summary>
    public byte[] RecoverySecret { get; private set; } = [];

    /// <summary>X25519 pair from seed HKDF(secret, "pn/v1/recovery-kx").</summary>
    public Key RecoveryKx { get; private set; } = null!;

    /// <summary>Ed25519 pair from seed HKDF(secret, "pn/v1/authority").</summary>
    public Key Authority { get; private set; } = null!;

    public byte[] DeviceSignPublic => Primitives.PublicKeyBytes(DeviceSign);
    public byte[] DeviceKxPublic => Primitives.PublicKeyBytes(DeviceKx);
    public byte[] RecoveryKxPublic => Primitives.PublicKeyBytes(RecoveryKx);
    public byte[] AuthorityPublic => Primitives.PublicKeyBytes(Authority);

    /// <summary>Creates a fresh vault key set: random LMK, device pairs, epoch
    /// key and recovery secret; derives all specified subkeys.</summary>
    public static VaultKeys Create()
    {
        return FromLmk(Primitives.RandomBytes(KeySize), createDeviceKeys: true,
            recoverySecret: Primitives.RandomBytes(KeySize));
    }

    /// <summary>Rebuilds derived keys from an unlocked LMK. Device pairs and the
    /// recovery secret are only meaningful at creation/restore time.</summary>
    public static VaultKeys FromLmk(byte[] lmk, bool createDeviceKeys = false,
        byte[]? recoverySecret = null)
    {
        if (lmk.Length != KeySize) throw new ArgumentException("LMK must be 32 bytes", nameof(lmk));
        var keys = new VaultKeys
        {
            Lmk = lmk,
            DbKey = Primitives.HkdfSha256(lmk, ReadOnlySpan<byte>.Empty, "pn/v1/db"u8, KeySize),
            ObjectWrapKey = Primitives.HkdfSha256(lmk, ReadOnlySpan<byte>.Empty, "pn/v1/object"u8, KeySize),
            EpochKey = Primitives.RandomBytes(KeySize),
        };
        keys.DeviceSign = createDeviceKeys
            ? Primitives.RandomKey(SignatureAlgorithm.Ed25519)
            : Primitives.Ed25519FromSeed(new byte[KeySize]);
        keys.DeviceKx = createDeviceKeys
            ? Primitives.RandomKey(KeyAgreementAlgorithm.X25519)
            : Primitives.X25519FromScalar(new byte[KeySize]);
        if (recoverySecret != null)
        {
            keys.RecoverySecret = recoverySecret;
            var (kx, auth) = DeriveRecoveryPairs(recoverySecret);
            keys.RecoveryKx = kx;
            keys.Authority = auth;
        }
        else
        {
            keys.RecoverySecret = [];
            keys.RecoveryKx = Primitives.X25519FromScalar(new byte[KeySize]);
            keys.Authority = Primitives.Ed25519FromSeed(new byte[KeySize]);
        }
        return keys;
    }

    /// <summary>Derives only the recovery agreement and authority pairs from a
    /// recovery secret (used at vault creation and at restore).</summary>
    public static (Key RecoveryKx, Key Authority) DeriveRecoveryPairs(byte[] recoverySecret)
    {
        if (recoverySecret.Length != KeySize)
            throw new ArgumentException("recovery secret must be 32 bytes", nameof(recoverySecret));
        var kxSeed = Primitives.HkdfSha256(recoverySecret, ReadOnlySpan<byte>.Empty,
            "pn/v1/recovery-kx"u8, KeySize);
        var authSeed = Primitives.HkdfSha256(recoverySecret, ReadOnlySpan<byte>.Empty,
            "pn/v1/authority"u8, KeySize);
        return (Primitives.X25519FromScalar(kxSeed), Primitives.Ed25519FromSeed(authSeed));
    }

    public void Dispose()
    {
        DeviceSign.Dispose();
        DeviceKx.Dispose();
        RecoveryKx.Dispose();
        Authority.Dispose();
    }
}
