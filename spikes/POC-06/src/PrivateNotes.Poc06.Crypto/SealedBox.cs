using NSec.Cryptography;

namespace PrivateNotes.Poc06.Crypto;

/// <summary>
/// Anonymous sealed box per docs/design/crypto.md: ephemeral X25519 pair (e, E);
/// k = HKDF(X25519(e,R), salt = E || R, info = "pn/v1/seal"); XChaCha20-Poly1305
/// with associated data = context header; output E || nonce || ciphertext.
/// </summary>
public static class SealedBox
{
    private const string Info = "pn/v1/seal";

    /// <summary>Seals <paramref name="plaintext"/> to the recipient's X25519
    /// public key. <paramref name="contextHeader"/> is the caller's canonical
    /// CBOR context, used verbatim as AEAD associated data.</summary>
    public static byte[] Seal(ReadOnlySpan<byte> recipientPublicKey,
        ReadOnlySpan<byte> contextHeader, ReadOnlySpan<byte> plaintext)
    {
        var recipient = Primitives.ImportX25519PublicKey(recipientPublicKey);
        using var ephemeral = Primitives.RandomKey(KeyAgreementAlgorithm.X25519);
        var ephemeralPublic = Primitives.PublicKeyBytes(ephemeral);

        var shared = Primitives.AgreeX25519(ephemeral, recipient);
        var salt = new byte[ephemeralPublic.Length + recipientPublicKey.Length];
        ephemeralPublic.CopyTo(salt);
        recipientPublicKey.CopyTo(salt.AsSpan(ephemeralPublic.Length));
        var keyBytes = Primitives.HkdfSha256(shared, salt, Infou8, VaultKeys.KeySize);
        using var key = Primitives.ImportAeadKey(keyBytes);
        CryptographicOperationsZero(keyBytes);

        var sealed_ = Primitives.AeadSeal(key, plaintext, contextHeader);
        var output = new byte[ephemeralPublic.Length + sealed_.Length];
        ephemeralPublic.CopyTo(output);
        sealed_.CopyTo(output.AsSpan(ephemeralPublic.Length));
        return output;
    }

    /// <summary>Opens a sealed box with the recipient's X25519 private key.
    /// Returns null on wrong key, wrong context or any tampering.</summary>
    public static byte[]? Open(Key recipientPrivateKey, ReadOnlySpan<byte> contextHeader,
        ReadOnlySpan<byte> sealedBox)
    {
        const int publicSize = 32;
        if (sealedBox.Length <= publicSize + Primitives.AeadNonceSize) return null;
        var ephemeralPublic = sealedBox[..publicSize];
        var ephemeral = Primitives.ImportX25519PublicKey(ephemeralPublic);

        var shared = Primitives.AgreeX25519(recipientPrivateKey, ephemeral);
        var recipientPublic = Primitives.PublicKeyBytes(recipientPrivateKey);
        var salt = new byte[ephemeralPublic.Length + recipientPublic.Length];
        ephemeralPublic.CopyTo(salt);
        recipientPublic.CopyTo(salt.AsSpan(ephemeralPublic.Length));
        var keyBytes = Primitives.HkdfSha256(shared, salt, Infou8, VaultKeys.KeySize);
        using var key = Primitives.ImportAeadKey(keyBytes);
        CryptographicOperationsZero(keyBytes);

        return Primitives.AeadOpen(key, sealedBox[publicSize..], contextHeader);
    }

    private static readonly byte[] Infou8 = "pn/v1/seal"u8.ToArray();

    private static void CryptographicOperationsZero(byte[] data)
        => System.Security.Cryptography.CryptographicOperations.ZeroMemory(data);
}
