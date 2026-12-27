namespace PrivateNotes.Poc06.Crypto;

/// <summary>
/// Protects the local master key with an OS-level keystore (DPAPI,
/// freedesktop Secret Service, Android Keystore). Implemented per platform in
/// PrivateNotes.Poc06.Keystore.
/// </summary>
public interface IKeyProtector
{
    /// <summary>Stable identifier recorded in the keystore envelope header.</summary>
    string StoreId { get; }

    /// <summary>Protects plaintext and returns an opaque, self-contained blob.</summary>
    byte[] Protect(ReadOnlySpan<byte> plaintext);

    /// <summary>Reverses <see cref="Protect"/>. Throws on tampered or foreign blobs.</summary>
    byte[] Unprotect(ReadOnlySpan<byte> protectedBlob);
}
