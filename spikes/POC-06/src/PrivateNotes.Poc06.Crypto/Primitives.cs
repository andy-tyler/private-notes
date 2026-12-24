using System.Security.Cryptography;
using NSec.Cryptography;

namespace PrivateNotes.Poc06.Crypto;

/// <summary>
/// Thin wrappers over the reviewed primitives selected in docs/design/crypto.md,
/// backed by libsodium through NSec.Cryptography. All outputs are raw bytes;
/// callers own zeroisation concerns for long-lived secrets.
/// </summary>
internal static class Primitives
{
    internal static readonly AeadAlgorithm Aead = AeadAlgorithm.XChaCha20Poly1305;
    internal const int AeadKeySize = 32;
    internal const int AeadNonceSize = 24;

    internal static byte[] RandomBytes(int count) => RandomNumberGenerator.GetBytes(count);

    internal static Key ImportAeadKey(ReadOnlySpan<byte> keyBytes)
        => Key.Import(Aead, keyBytes, KeyBlobFormat.RawSymmetricKey);

    /// <summary>XChaCha20-Poly1305 encrypt; returns nonce || ciphertext||tag.</summary>
    internal static byte[] AeadSeal(Key key, ReadOnlySpan<byte> plaintext, ReadOnlySpan<byte> aad)
    {
        var nonce = RandomBytes(AeadNonceSize);
        var ct = Aead.Encrypt(key, nonce, aad, plaintext);
        var output = new byte[AeadNonceSize + ct.Length];
        nonce.CopyTo(output);
        ct.CopyTo(output.AsSpan(AeadNonceSize));
        return output;
    }

    /// <summary>Deterministic nonce||ciphertext form used by KAT verification.</summary>
    internal static byte[] AeadEncryptDeterministic(Key key, ReadOnlySpan<byte> nonce,
        ReadOnlySpan<byte> aad, ReadOnlySpan<byte> plaintext)
    {
        var ct = Aead.Encrypt(key, nonce, aad, plaintext);
        var output = new byte[nonce.Length + ct.Length];
        nonce.CopyTo(output);
        ct.CopyTo(output.AsSpan(nonce.Length));
        return output;
    }

    /// <summary>Reverses <see cref="AeadSeal"/>; returns null on any authentication failure.</summary>
    internal static byte[]? AeadOpen(Key key, ReadOnlySpan<byte> sealedData, ReadOnlySpan<byte> aad)
    {
        if (sealedData.Length <= AeadNonceSize) return null;
        var nonce = sealedData[..AeadNonceSize];
        var ct = sealedData[AeadNonceSize..];
        return Aead.Decrypt(key, nonce, aad, ct);
    }

    /// <summary>Argon2id per design/crypto.md: t=3 passes, m=64 MiB, p=1, 32-byte output.
    /// Password is UTF-8 encoded (NSec's string overload uses UTF-16).</summary>
    internal static Key Argon2idKey(string password, ReadOnlySpan<byte> salt,
        int opsLimit = 3, long memoryKiB = 64 * 1024)
    {
        var alg = Argon2idAlg(opsLimit, memoryKiB);
        return alg.DeriveKey(System.Text.Encoding.UTF8.GetBytes(password), salt, Aead);
    }

    /// <summary>Raw Argon2id output for KAT verification.</summary>
    internal static byte[] Argon2idBytes(string password, ReadOnlySpan<byte> salt,
        int opsLimit, long memoryKiB, int length = 32)
    {
        var alg = Argon2idAlg(opsLimit, memoryKiB);
        return alg.DeriveBytes(System.Text.Encoding.UTF8.GetBytes(password), salt, length);
    }

    private static PasswordBasedKeyDerivationAlgorithm Argon2idAlg(int opsLimit, long memoryKiB)
        => PasswordBasedKeyDerivationAlgorithm.Argon2id(new Argon2Parameters
        {
            DegreeOfParallelism = 1,
            MemorySize = memoryKiB,
            NumberOfPasses = opsLimit,
        });

    internal static byte[] HkdfSha256(ReadOnlySpan<byte> ikm, ReadOnlySpan<byte> salt,
        ReadOnlySpan<byte> info, int length)
        => KeyDerivationAlgorithm.HkdfSha256.DeriveBytes(ikm, salt, info, length);

    internal static Key Ed25519FromSeed(ReadOnlySpan<byte> seed)
        => Key.Import(SignatureAlgorithm.Ed25519, seed, KeyBlobFormat.RawPrivateKey);

    internal static Key X25519FromScalar(ReadOnlySpan<byte> scalar)
        => Key.Import(KeyAgreementAlgorithm.X25519, scalar, KeyBlobFormat.RawPrivateKey);

    internal static Key RandomKey(Algorithm algorithm)
        => Key.Create(algorithm);

    internal static byte[] PublicKeyBytes(Key key)
        => key.PublicKey.Export(KeyBlobFormat.RawPublicKey);

    internal static PublicKey ImportX25519PublicKey(ReadOnlySpan<byte> bytes)
        => PublicKey.Import(KeyAgreementAlgorithm.X25519, bytes, KeyBlobFormat.RawPublicKey);

    internal static PublicKey ImportEd25519PublicKey(ReadOnlySpan<byte> bytes)
        => PublicKey.Import(SignatureAlgorithm.Ed25519, bytes, KeyBlobFormat.RawPublicKey);

    internal static byte[] SignEd25519(Key privateKey, ReadOnlySpan<byte> message)
        => SignatureAlgorithm.Ed25519.Sign(privateKey, message);

    internal static bool VerifyEd25519(PublicKey publicKey, ReadOnlySpan<byte> message, ReadOnlySpan<byte> signature)
        => SignatureAlgorithm.Ed25519.Verify(publicKey, message, signature);

    /// <summary>X25519 agreement; exports the raw shared secret.</summary>
    internal static byte[] AgreeX25519(Key privateKey, PublicKey peerPublicKey)
    {
        var parameters = new SharedSecretCreationParameters
        {
            ExportPolicy = KeyExportPolicies.AllowPlaintextExport,
        };
        using var shared = KeyAgreementAlgorithm.X25519.Agree(
            privateKey, peerPublicKey, in parameters)
            ?? throw new CryptographicException("X25519 agreement failed");
        return shared.Export(SharedSecretBlobFormat.RawSharedSecret);
    }
}
