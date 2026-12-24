using System.Security.Cryptography;
using NSec.Cryptography;
using PrivateNotes.Poc06.Crypto;
using Xunit;

namespace PrivateNotes.Poc06.Tests;

/// <summary>Test double: AES-256-GCM "keystore" so envelope logic is exercised
/// without an OS keystore.</summary>
internal sealed class AesProtector : IKeyProtector
{
    private readonly Key _key;
    public string StoreId { get; }

    public AesProtector(byte[] keyBytes, string storeId = "test:aes-gcm")
    {
        StoreId = storeId;
        _key = Key.Import(AeadAlgorithm.XChaCha20Poly1305, keyBytes, KeyBlobFormat.RawSymmetricKey);
    }

    public byte[] Protect(ReadOnlySpan<byte> plaintext)
    {
        var nonce = RandomNumberGenerator.GetBytes(24);
        var ct = AeadAlgorithm.XChaCha20Poly1305.Encrypt(_key, nonce, [], plaintext);
        var output = new byte[nonce.Length + ct.Length];
        nonce.CopyTo(output);
        ct.CopyTo(output.AsSpan(nonce.Length));
        return output;
    }

    public byte[] Unprotect(ReadOnlySpan<byte> blob)
        => AeadAlgorithm.XChaCha20Poly1305.Decrypt(_key, blob[..24], [], blob[24..])
            ?? throw new CryptographicException("bad blob");
}

public class EnvelopeTests
{
    private const string Password = "correct horse battery staple";

    [Fact]
    public void PassphraseEnvelope_RoundTrips_AndWrongPasswordFails()
    {
        var lmk = RandomNumberGenerator.GetBytes(32);
        var envelope = PassphraseEnvelope.Seal(Password, lmk);
        var opened = PassphraseEnvelope.Open(Password, envelope);
        Assert.NotNull(opened);
        Assert.Equal(lmk, opened);

        Assert.Null(PassphraseEnvelope.Open("wrong password", envelope));
    }

    [Fact]
    public void PassphraseEnvelope_TamperFailsClosed()
    {
        var lmk = RandomNumberGenerator.GetBytes(32);
        var envelope = PassphraseEnvelope.Seal(Password, lmk);

        // Flip a byte inside the AEAD payload (past the CBOR header).
        var tampered = envelope.ToArray();
        tampered[^1] ^= 0x01;
        Assert.Null(PassphraseEnvelope.Open(Password, tampered));

        // Truncated envelope fails, never throws plaintext.
        Assert.Null(PassphraseEnvelope.Open(Password, envelope[..^10]));
    }

    [Fact]
    public void NonceUniqueness_SamePlaintextSealsDifferently()
    {
        var lmk = RandomNumberGenerator.GetBytes(32);
        var a = PassphraseEnvelope.Seal(Password, lmk);
        var b = PassphraseEnvelope.Seal(Password, lmk);
        Assert.NotEqual(a, b); // random salt + random nonce
    }

    [Fact]
    public void RecoverySecret_FormatParseRoundTrips_AndRejectsTypos()
    {
        var secret = RecoverySecret.Generate();
        var formatted = RecoverySecret.Format(secret);
        Assert.Matches(@"^[A-Z2-7]{5}(-[A-Z2-7]{5})+$", formatted);

        Assert.True(RecoverySecret.TryParse(formatted, out var parsed));
        Assert.Equal(secret, parsed);

        // Grouping/whitespace/case-insensitive parse.
        var messy = formatted.ToLowerInvariant().Replace('-', ' ');
        Assert.True(RecoverySecret.TryParse(messy, out var parsed2));
        Assert.Equal(secret, parsed2);

        // Single-character corruption fails the checksum.
        var chars = formatted.ToCharArray();
        chars[0] = chars[0] == 'A' ? 'B' : 'A';
        Assert.False(RecoverySecret.TryParse(new string(chars), out _));
    }

    [Fact]
    public void Vault_AllUnlockPathsYieldSameLmk()
    {
        var protector = new AesProtector(RandomNumberGenerator.GetBytes(32));
        var (doc, recoverySecret) = Vault.CreateNew(Password, protector);
        var vaultBytes = doc.Serialize();

        var lmkPass = Vault.UnlockWithPassphrase(vaultBytes, Password);
        var lmkOs = Vault.UnlockWithOsKeystore(vaultBytes, protector);
        var lmkRecovery = Vault.UnlockWithRecoverySecret(vaultBytes, recoverySecret);

        Assert.Equal(lmkPass, lmkOs);
        Assert.Equal(lmkPass, lmkRecovery);
        Assert.Equal(32, lmkPass.Length);

        // Derived db key identical across unlock paths.
        using var k1 = VaultKeys.FromLmk(lmkPass);
        using var k2 = VaultKeys.FromLmk(lmkRecovery);
        Assert.Equal(k1.DbKey, k2.DbKey);
    }

    [Fact]
    public void Vault_RecoverySecretRestoresWithoutPassphraseOrKeystore()
    {
        // Vault created with NO passphrase and NO keystore — recovery only.
        var (doc, recoverySecret) = Vault.CreateNew();
        var vaultBytes = doc.Serialize();

        Assert.Throws<VaultUnlockException>(() => Vault.UnlockWithPassphrase(vaultBytes, Password));
        var lmk = Vault.UnlockWithRecoverySecret(vaultBytes, recoverySecret);
        Assert.Equal(32, lmk.Length);
    }

    [Fact]
    public void Vault_WrongRecoverySecretFailsClosed()
    {
        var (doc, _) = Vault.CreateNew(Password);
        var vaultBytes = doc.Serialize();
        var wrong = RandomNumberGenerator.GetBytes(32);
        Assert.Throws<VaultUnlockException>(() => Vault.UnlockWithRecoverySecret(vaultBytes, wrong));
    }

    [Fact]
    public void Vault_TamperedEnvelopesFailClosed()
    {
        var protector = new AesProtector(RandomNumberGenerator.GetBytes(32));
        var (doc, recoverySecret) = Vault.CreateNew(Password, protector);
        var vaultBytes = doc.Serialize();

        // Tamper inside each LMK envelope; public keys are not integrity-
        // protected by design, so only envelope bytes are meaningful targets.
        Assert.Throws<VaultUnlockException>(() =>
            Vault.UnlockWithPassphrase(TamperInside(vaultBytes, doc.PassphraseEnvelope!), Password));
        Assert.Throws<VaultUnlockException>(() =>
            Vault.UnlockWithOsKeystore(TamperInside(vaultBytes, doc.KeystoreEnvelope!), protector));
        Assert.Throws<VaultUnlockException>(() =>
            Vault.UnlockWithRecoverySecret(TamperInside(vaultBytes, doc.RecoveryEnvelope!), recoverySecret));

        // Truncated document fails to parse.
        Assert.Throws<VaultUnlockException>(() =>
            Vault.UnlockWithPassphrase(vaultBytes[..^5], Password));
    }

    private static byte[] TamperInside(byte[] document, byte[] envelope)
    {
        var offset = IndexOf(document, envelope);
        Assert.True(offset >= 0, "envelope not found in serialized vault");
        var tampered = document.ToArray();
        tampered[offset + envelope.Length / 2] ^= 0x40;
        return tampered;
    }

    private static int IndexOf(byte[] haystack, byte[] needle)
    {
        for (var i = 0; i + needle.Length <= haystack.Length; i++)
        {
            var match = true;
            for (var j = 0; j < needle.Length; j++)
                if (haystack[i + j] != needle[j]) { match = false; break; }
            if (match) return i;
        }
        return -1;
    }

    [Fact]
    public void Vault_KeystoreEnvelopeRejectsForeignStore()
    {
        var protector = new AesProtector(RandomNumberGenerator.GetBytes(32), "test:store-a");
        var other = new AesProtector(RandomNumberGenerator.GetBytes(32), "test:store-b");
        var (doc, _) = Vault.CreateNew(osProtector: protector);
        var vaultBytes = doc.Serialize();

        Assert.Throws<VaultUnlockException>(() => Vault.UnlockWithOsKeystore(vaultBytes, other));
    }

    [Fact]
    public void SealedBox_RoundTrips_AndRejectsWrongKeyAndTamper()
    {
        using var recipient = Primitives.RandomKey(KeyAgreementAlgorithm.X25519);
        using var wrong = Primitives.RandomKey(KeyAgreementAlgorithm.X25519);
        var recipPub = recipient.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        var context = Vault.RecoveryContextHeader();
        var plaintext = RandomNumberGenerator.GetBytes(48);

        var box = SealedBox.Seal(recipPub, context, plaintext);
        var opened = SealedBox.Open(recipient, context, box);
        Assert.NotNull(opened);
        Assert.Equal(plaintext, opened);

        Assert.Null(SealedBox.Open(wrong, context, box));
        Assert.Null(SealedBox.Open(recipient, [0xa1], box)); // wrong context

        var tampered = box.ToArray();
        tampered[^1] ^= 1;
        Assert.Null(SealedBox.Open(recipient, context, tampered));
    }
}
