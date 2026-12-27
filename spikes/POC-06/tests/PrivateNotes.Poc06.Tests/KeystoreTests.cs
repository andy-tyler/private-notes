using System.Security.Cryptography;
using System.Text;
using PrivateNotes.Poc06.Crypto;
using PrivateNotes.Poc06.Keystore;
using Xunit;

namespace PrivateNotes.Poc06.Tests;

public class KeystoreTests
{
    [Fact]
    public void Dpapi_RoundTrips_OnWindows()
    {
        if (!OperatingSystem.IsWindows()) return;
#pragma warning disable CA1416 // guarded by OperatingSystem.IsWindows() above

        var protector = new DpapiProtector();
        var lmk = RandomNumberGenerator.GetBytes(32);
        var blob = protector.Protect(lmk);

        // Blob must not contain the plaintext.
        Assert.DoesNotContain(lmk, blob);

        var opened = protector.Unprotect(blob);
        Assert.Equal(lmk, opened);

        // Tampered blob fails closed.
        var tampered = blob.ToArray();
        tampered[^1] ^= 1;
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(tampered));
#pragma warning restore CA1416
    }

    [Fact]
    public void Factory_ReturnsProtectorOrNull_NeverPlaintext()
    {
        var protector = KeystoreFactory.CreateBestAvailable();
        if (protector is null) return; // no OS keystore: passphrase-only vault is valid

        var lmk = RandomNumberGenerator.GetBytes(32);
        var envelope = KeystoreEnvelope.Seal(protector, lmk);
        var parsed = KeystoreEnvelope.Parse(envelope);
        Assert.NotNull(parsed);
        Assert.Equal(protector.StoreId, parsed!.Value.StoreId);

        var opened = Vault.UnlockWithOsKeystore(BuildVaultWith(protector), protector);
        Assert.Equal(32, opened.Length);
    }

    [Fact]
    public async Task SecretService_RoundTrips_WhenServiceAvailable()
    {
        // Exercises the real Secret Service path when a session bus with an
        // unlocked collection exists (e.g. gnome-keyring in a desktop session
        // or dbus-run-session + gnome-keyring-daemon in CI). Skips cleanly
        // otherwise — passphrase-only unlock is the documented fallback.
        if (!OperatingSystem.IsLinux()) return;

        SecretServiceProtector protector;
        try { protector = await SecretServiceProtector.CreateAsync(); }
        catch (KeystoreUnavailableException) { return; }

        var lmk = RandomNumberGenerator.GetBytes(32);
        protector.Protect(lmk);
        var opened = protector.Unprotect([]);
        Assert.Equal(lmk, opened);
        await protector.DisposeAsync();
    }

    private static byte[] BuildVaultWith(IKeyProtector protector)
    {
        var (doc, _) = Vault.CreateNew(osProtector: protector);
        return doc.Serialize();
    }
}
