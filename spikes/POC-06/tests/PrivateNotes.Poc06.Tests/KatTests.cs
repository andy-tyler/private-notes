using NSec.Cryptography;
using PrivateNotes.Poc06.Crypto;
using Xunit;

namespace PrivateNotes.Poc06.Tests;

/// <summary>Known-answer tests: every construction must reproduce the
/// independently generated libsodium/PyNaCl vectors byte-for-byte.</summary>
public class KatTests
{
    [Fact]
    public void Aead_Xchacha20Poly1305_MatchesVectors()
    {
        var vector = Vectors.Load("aead-xchacha20poly1305");
        foreach (var c in vector.GetProperty("cases").EnumerateArray())
        {
            var name = c.GetProperty("name").GetString();
            var keyBytes = Vectors.FromHex(c.GetProperty("key").GetString()!);
            var nonce = Vectors.FromHex(c.GetProperty("nonce").GetString()!);
            var aad = Vectors.FromHex(c.GetProperty("aad").GetString()!);
            var pt = Vectors.FromHex(c.GetProperty("plaintext").GetString()!);
            var expectedCt = c.GetProperty("ciphertext").GetString()!;

            using var key = Primitives.ImportAeadKey(keyBytes);
            var sealed_ = Primitives.AeadEncryptDeterministic(key, nonce, aad, pt);
            // Vector ciphertext excludes the nonce prefix our format adds.
            Assert.True(Vectors.ToHex(sealed_[Primitives.AeadNonceSize..]) == expectedCt, $"case {name}");

            var opened = Primitives.AeadOpen(key, sealed_, aad);
            Assert.NotNull(opened);
            Assert.Equal(pt, opened);
        }
    }

    [Fact]
    public void Argon2id_DerivesVectorKey()
    {
        var v = Vectors.Load("argon2id");
        var password = v.GetProperty("password").GetString()!;
        var salt = Vectors.FromHex(v.GetProperty("salt").GetString()!);
        var ops = v.GetProperty("params").GetProperty("opsLimit").GetInt32();
        var memKiB = v.GetProperty("params").GetProperty("memLimitBytes").GetInt64() / 1024;
        var expected = v.GetProperty("derivedKey").GetString()!;

        var raw = Primitives.Argon2idBytes(password, salt, ops, memKiB);
        Assert.Equal(expected, Vectors.ToHex(raw));
    }

    [Fact]
    public void HkdfSha256_MatchesVectors()
    {
        var v = Vectors.Load("hkdf-sha256");
        foreach (var c in v.GetProperty("cases").EnumerateArray())
        {
            var ikm = Vectors.FromHex(c.GetProperty("ikm").GetString()!);
            var salt = Vectors.FromHex(c.GetProperty("salt").GetString()!);
            var info = Vectors.FromHex(c.GetProperty("info").GetString()!);
            var len = c.GetProperty("length").GetInt32();
            var expected = c.GetProperty("okm").GetString()!;

            var okm = Primitives.HkdfSha256(ikm, salt, info, len);
            Assert.Equal(expected, Vectors.ToHex(okm));
        }
    }

    [Fact]
    public void Ed25519_SignVerifyMatchesVector()
    {
        var v = Vectors.Load("ed25519");
        var seed = Vectors.FromHex(v.GetProperty("seed").GetString()!);
        var expectedPub = v.GetProperty("publicKey").GetString()!;
        var message = Vectors.FromHex(v.GetProperty("message").GetString()!);
        var expectedSig = v.GetProperty("signature").GetString()!;

        using var key = Primitives.Ed25519FromSeed(seed);
        var pub = key.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        Assert.Equal(expectedPub, Vectors.ToHex(pub));

        var sig = Primitives.SignEd25519(key, message);
        Assert.Equal(expectedSig, Vectors.ToHex(sig));

        var pubKey = Primitives.ImportEd25519PublicKey(pub);
        Assert.True(Primitives.VerifyEd25519(pubKey, message, sig));
        var badSig = sig.ToArray();
        badSig[^1] ^= 1;
        Assert.False(Primitives.VerifyEd25519(pubKey, message, badSig));
    }

    [Fact]
    public void X25519_AgreementMatchesVector()
    {
        var v = Vectors.Load("x25519");
        var scalar = Vectors.FromHex(v.GetProperty("scalar").GetString()!);
        var expectedPub = v.GetProperty("publicKey").GetString()!;
        var peerScalar = Vectors.FromHex(v.GetProperty("peerScalar").GetString()!);
        var peerPubHex = v.GetProperty("peerPublicKey").GetString()!;
        var expectedShared = v.GetProperty("sharedSecret").GetString()!;

        using var priv = Primitives.X25519FromScalar(scalar);
        var pub = priv.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        Assert.Equal(expectedPub, Vectors.ToHex(pub));

        using var peer = Primitives.X25519FromScalar(peerScalar);
        var peerPub = peer.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        Assert.Equal(peerPubHex, Vectors.ToHex(peerPub));

        var peerPubKey = Primitives.ImportX25519PublicKey(Vectors.FromHex(peerPubHex));
        var shared = Primitives.AgreeX25519(priv, peerPubKey);
        Assert.Equal(expectedShared, Vectors.ToHex(shared));
    }

    [Fact]
    public void SealedBox_VectorConstructionVerified()
    {
        // The vector fixes the ephemeral scalar and nonce, so the whole
        // construction is deterministic and fully verifiable.
        var v = Vectors.Load("sealed-box");
        var ephScalar = Vectors.FromHex(v.GetProperty("ephemeralScalar").GetString()!);
        var ephPub = Vectors.FromHex(v.GetProperty("ephemeralPublic").GetString()!);
        var recipPub = Vectors.FromHex(v.GetProperty("recipientPublic").GetString()!);
        var context = Vectors.FromHex(v.GetProperty("contextHeader").GetString()!);
        var expectedKey = v.GetProperty("derivedKey").GetString()!;
        var sealedBox = Vectors.FromHex(v.GetProperty("sealedBox").GetString()!);
        var plaintext = Vectors.FromHex(v.GetProperty("plaintext").GetString()!);

        using var eph = Primitives.X25519FromScalar(ephScalar);
        Assert.Equal(ephPub, eph.PublicKey.Export(KeyBlobFormat.RawPublicKey));

        var recipPubKey = Primitives.ImportX25519PublicKey(recipPub);
        var shared = Primitives.AgreeX25519(eph, recipPubKey);
        Assert.Equal(v.GetProperty("sharedSecret").GetString(), Vectors.ToHex(shared));

        var salt = new byte[ephPub.Length + recipPub.Length];
        ephPub.CopyTo(salt, 0);
        recipPub.CopyTo(salt, ephPub.Length);
        var keyBytes = Primitives.HkdfSha256(shared,
            salt, "pn/v1/seal"u8, VaultKeys.KeySize);
        Assert.Equal(expectedKey, Vectors.ToHex(keyBytes));

        using var key = Primitives.ImportAeadKey(keyBytes);
        var opened = Primitives.AeadOpen(key, sealedBox[32..], context);
        Assert.NotNull(opened);
        Assert.Equal(plaintext, opened);

        // Wrong context must fail closed.
        Assert.Null(Primitives.AeadOpen(key, sealedBox[32..], [0xa1]));
    }

    [Fact]
    public void KeyHierarchy_DerivedKeysMatchVector()
    {
        var v = Vectors.Load("key-hierarchy");
        var lmk = Vectors.FromHex(v.GetProperty("lmk").GetString()!);
        var recoverySecret = Vectors.FromHex(v.GetProperty("recoverySecret").GetString()!);

        using var keys = VaultKeys.FromLmk(lmk);
        Assert.Equal(v.GetProperty("dbKey").GetString(), Vectors.ToHex(keys.DbKey));
        Assert.Equal(v.GetProperty("objectWrapKey").GetString(), Vectors.ToHex(keys.ObjectWrapKey));

        var (kx, auth) = VaultKeys.DeriveRecoveryPairs(recoverySecret);
        using (kx)
        using (auth)
        {
            Assert.Equal(v.GetProperty("recoveryKxPublic").GetString(),
                Vectors.ToHex(kx.PublicKey.Export(KeyBlobFormat.RawPublicKey)));
            Assert.Equal(v.GetProperty("authorityPublic").GetString(),
                Vectors.ToHex(auth.PublicKey.Export(KeyBlobFormat.RawPublicKey)));
        }
    }

    [Fact]
    public void CanonicalCbor_RoundTripsVectors()
    {
        var v = Vectors.Load("cbor-canonical");
        foreach (var c in v.GetProperty("cases").EnumerateArray())
        {
            var hex = c.GetProperty("hex").GetString()!;
            var decoded = CborReader.Decode(Vectors.FromHex(hex));
            var reencoded = CanonicalCbor.EncodeValue(decoded);
            Assert.Equal(hex, Vectors.ToHex(reencoded));
        }
    }
}
