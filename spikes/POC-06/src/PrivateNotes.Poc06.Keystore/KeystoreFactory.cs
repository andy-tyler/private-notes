using PrivateNotes.Poc06.Crypto;

namespace PrivateNotes.Poc06.Keystore;

/// <summary>
/// Selects the best available OS keystore protector for the current platform.
/// Returns null when none is usable; callers then create a passphrase-only
/// vault per docs/design/crypto.md.
/// </summary>
public static class KeystoreFactory
{
    public static IKeyProtector? CreateBestAvailable()
    {
        if (OperatingSystem.IsWindows())
        {
            try { return new DpapiProtector(); }
            catch { return null; }
        }

        if (OperatingSystem.IsLinux())
        {
            try { return SecretServiceProtector.Create(); }
            catch (KeystoreUnavailableException) { return null; }
            catch { return null; }
        }

        // Android is provided by PrivateNotes.Poc06.Keystore.Android.
        return null;
    }
}
