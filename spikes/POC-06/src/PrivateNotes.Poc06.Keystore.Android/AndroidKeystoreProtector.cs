using System.Runtime.Versioning;
using System.Security.Cryptography;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using PrivateNotes.Poc06.Crypto;

namespace PrivateNotes.Poc06.Keystore.Android;

/// <summary>
/// Android Keystore protector: a non-exportable AES-256/GCM key generated inside
/// the AndroidKeyStore wraps the LMK. Blob layout: iv(12) || ciphertext||tag.
/// Compile-checked for net10.0-android; device verification is an owner check.
/// </summary>
[SupportedOSPlatform("android23.0")]
public sealed class AndroidKeystoreProtector : IKeyProtector
{
    private const string Alias = "PrivateNotes.LmkKey";
    private const string Transformation = "AES/GCM/NoPadding";
    private const int IvSize = 12;

    public string StoreId => "android-keystore:aes-gcm";

    public byte[] Protect(ReadOnlySpan<byte> plaintext)
    {
        var cipher = Cipher.GetInstance(Transformation)!;
        cipher.Init(Javax.Crypto.CipherMode.EncryptMode, GetOrCreateKey());
        var iv = cipher.GetIV()!;
        var ct = cipher.DoFinal(plaintext.ToArray())!;
        var output = new byte[iv.Length + ct.Length];
        iv.CopyTo(output, 0);
        ct.CopyTo(output, iv.Length);
        return output;
    }

    public byte[] Unprotect(ReadOnlySpan<byte> protectedBlob)
    {
        if (protectedBlob.Length <= IvSize)
            throw new CryptographicException("malformed Android Keystore blob");
        var cipher = Cipher.GetInstance(Transformation)!;
        cipher.Init(Javax.Crypto.CipherMode.DecryptMode, GetOrCreateKey(),
            new GCMParameterSpec(128, protectedBlob[..IvSize].ToArray()));
        return cipher.DoFinal(protectedBlob[IvSize..].ToArray())!;
    }

    private static IKey GetOrCreateKey()
    {
        var keyStore = KeyStore.GetInstance("AndroidKeyStore")!;
        keyStore.Load(null);
        if (keyStore.GetKey(Alias, null) is IKey existing)
            return existing;

        var generator = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, "AndroidKeyStore")!;
        var spec = new KeyGenParameterSpec.Builder(
                Alias,
                KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetBlockModes(KeyProperties.BlockModeGcm)
            .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)
            .SetKeySize(256)
            .Build();
        generator.Init(spec);
        return generator.GenerateKey()!;
    }
}
