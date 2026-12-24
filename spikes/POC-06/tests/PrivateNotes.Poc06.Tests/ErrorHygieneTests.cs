using System.Security.Cryptography;
using System.Text;
using PrivateNotes.Poc06.Crypto;
using Xunit;

namespace PrivateNotes.Poc06.Tests;

/// <summary>AGENTS.md "never log content or keys": failure messages must never
/// contain passwords, LMKs, secrets or key bytes.</summary>
public class ErrorHygieneTests
{
    private const string Password = "sup3r-s3cret-passphrase-!";

    [Fact]
    public void UnlockFailures_DoNotLeakSecrets()
    {
        var protector = new AesProtector(RandomNumberGenerator.GetBytes(32));
        var (doc, recoverySecret) = Vault.CreateNew(Password, protector);
        var vaultBytes = doc.Serialize();

        var failures = new List<Exception>
        {
            Record.Exception(() => Vault.UnlockWithPassphrase(vaultBytes, "wrong")),
            Record.Exception(() => Vault.UnlockWithRecoverySecret(vaultBytes, RandomNumberGenerator.GetBytes(32))),
            Record.Exception(() => Vault.UnlockWithOsKeystore(vaultBytes,
                new AesProtector(RandomNumberGenerator.GetBytes(32), "test:other"))),
        };

        var hexLmkCandidates = new[]
        {
            Convert.ToHexString(recoverySecret).ToLowerInvariant(),
            Convert.ToHexString(recoverySecret).ToUpperInvariant(),
        };

        foreach (var ex in failures)
        {
            Assert.NotNull(ex);
            var text = ex!.ToString();
            Assert.DoesNotContain(Password, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("wrong", text, StringComparison.OrdinalIgnoreCase);
            foreach (var hex in hexLmkCandidates)
                Assert.DoesNotContain(hex, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void EnvelopeFailures_DoNotLeakKeyMaterial()
    {
        var lmk = RandomNumberGenerator.GetBytes(32);
        var envelope = PassphraseEnvelope.Seal(Password, lmk);
        var ex = Record.Exception(() => PassphraseEnvelope.Open("nope", envelope));
        Assert.Null(ex); // returns null, does not throw

        var vaultBytes = Vault.CreateNew(Password).Document.Serialize();
        var thrown = Assert.Throws<VaultUnlockException>(() => Vault.UnlockWithPassphrase(vaultBytes, "nope"));
        var text = thrown.ToString();
        Assert.DoesNotContain(Convert.ToHexString(lmk).ToLowerInvariant(), text);
        Assert.DoesNotContain(Password, text);
    }
}
