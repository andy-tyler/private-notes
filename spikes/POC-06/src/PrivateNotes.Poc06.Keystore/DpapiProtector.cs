using System.Runtime.Versioning;
using System.Security.Cryptography;
using PrivateNotes.Poc06.Crypto;

namespace PrivateNotes.Poc06.Keystore;

/// <summary>
/// Windows DPAPI protector: <see cref="ProtectedData"/> with CurrentUser scope.
/// The LMK blob is bound to the Windows user account and machine; it cannot be
/// moved to another device or user, which is the intended property per
/// docs/design/crypto.md (the recovery secret covers device loss).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiProtector : IKeyProtector
{
    public const string StoreIdValue = "dpapi:windows-currentuser";

    public string StoreId => StoreIdValue;

    public byte[] Protect(ReadOnlySpan<byte> plaintext)
        => ProtectedData.Protect(plaintext.ToArray(), null, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(ReadOnlySpan<byte> protectedBlob)
        => ProtectedData.Unprotect(protectedBlob.ToArray(), null, DataProtectionScope.CurrentUser);
}
