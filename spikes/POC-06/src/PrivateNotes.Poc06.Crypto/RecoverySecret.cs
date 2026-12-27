using System.Security.Cryptography;
using System.Text;

namespace PrivateNotes.Poc06.Crypto;

/// <summary>
/// The 32-byte recovery secret, displayed as Base32 groups with a checksum per
/// docs/design/crypto.md. Encoding: payload = secret(32) || SHA-256(secret)[0..2]
/// → RFC 4648 Base32 (no padding, uppercase) → groups of 5 separated by '-'.
/// </summary>
public static class RecoverySecret
{
    private const int GroupSize = 5;
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static byte[] Generate() => System.Security.Cryptography.RandomNumberGenerator.GetBytes(VaultKeys.KeySize);

    public static string Format(byte[] secret)
    {
        if (secret.Length != VaultKeys.KeySize)
            throw new ArgumentException("recovery secret must be 32 bytes", nameof(secret));
        var payload = new byte[VaultKeys.KeySize + 2];
        secret.CopyTo(payload, 0);
        var hash = SHA256.HashData(secret);
        payload[VaultKeys.KeySize] = hash[0];
        payload[VaultKeys.KeySize + 1] = hash[1];

        var base32 = ToBase32(payload);
        var groups = new List<string>();
        for (var i = 0; i < base32.Length; i += GroupSize)
            groups.Add(base32.Substring(i, Math.Min(GroupSize, base32.Length - i)));
        return string.Join('-', groups);
    }

    /// <summary>Parses a formatted recovery secret. Returns false on any
    /// malformed input or checksum mismatch.</summary>
    public static bool TryParse(string formatted, out byte[] secret)
    {
        secret = [];
        if (string.IsNullOrWhiteSpace(formatted)) return false;
        var compact = new string(formatted.Where(c => c != '-' && !char.IsWhiteSpace(c)).ToArray());
        if (compact.Length == 0 || compact.Length % 8 == 1) return false; // invalid base32 length
        var payload = FromBase32(compact);
        if (payload is null || payload.Length != VaultKeys.KeySize + 2) return false;
        var candidate = payload[..VaultKeys.KeySize];
        var hash = SHA256.HashData(candidate);
        if (payload[VaultKeys.KeySize] != hash[0] || payload[VaultKeys.KeySize + 1] != hash[1])
            return false;
        secret = candidate;
        return true;
    }

    private static string ToBase32(byte[] data)
    {
        var sb = new StringBuilder((data.Length * 8 + 4) / 5);
        var buffer = 0;
        var bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                sb.Append(Alphabet[(buffer >> bits) & 0x1f]);
            }
        }
        if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 0x1f]);
        return sb.ToString();
    }

    private static byte[]? FromBase32(string s)
    {
        var outList = new List<byte>((s.Length * 5) / 8);
        var buffer = 0;
        var bits = 0;
        foreach (var c in s)
        {
            var v = Alphabet.IndexOf(char.ToUpperInvariant(c));
            if (v < 0) return null;
            buffer = (buffer << 5) | v;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                outList.Add((byte)((buffer >> bits) & 0xff));
            }
        }
        // leftover bits must be zero padding
        if (bits > 0 && (buffer & ((1 << bits) - 1)) != 0) return null;
        return outList.ToArray();
    }
}
