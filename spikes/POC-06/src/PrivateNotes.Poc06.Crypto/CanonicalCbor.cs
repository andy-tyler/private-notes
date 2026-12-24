using System.Text;

namespace PrivateNotes.Poc06.Crypto;

/// <summary>
/// Deterministic CBOR per RFC 8949 "core deterministic encoding": definite-length
/// items only, shortest-form integers, map keys sorted by (encoded length,
/// bytewise). Used for everything signed or used as AEAD associated data, per
/// docs/design/crypto.md. (System.Formats.Cbor in .NET 10 has no canonical
/// mode; this writer covers the subset Private Notes needs.)
/// </summary>
public static class CanonicalCbor
{
    public static byte[] EncodeUInt(ulong value) => Head(0, value);

    public static byte[] EncodeInt(long value)
        => value >= 0 ? Head(0, (ulong)value) : Head(1, (ulong)(-1 - value));

    public static byte[] EncodeBool(bool value) => value ? new byte[] { 0xf5 } : new byte[] { 0xf4 };

    public static byte[] EncodeNull() => new byte[] { 0xf6 };

    public static byte[] EncodeBytes(ReadOnlySpan<byte> data)
    {
        var head = Head(2, (ulong)data.Length);
        var result = new byte[head.Length + data.Length];
        head.CopyTo(result);
        data.CopyTo(result.AsSpan(head.Length));
        return result;
    }

    public static byte[] EncodeText(string text)
    {
        var utf8 = Encoding.UTF8.GetBytes(text);
        var head = Head(3, (ulong)utf8.Length);
        var result = new byte[head.Length + utf8.Length];
        head.CopyTo(result);
        utf8.CopyTo(result.AsSpan(head.Length));
        return result;
    }

    public static byte[] EncodeArray(IReadOnlyList<byte[]> items)
    {
        var head = Head(4, (ulong)items.Count);
        var size = head.Length;
        foreach (var i in items) size += i.Length;
        var result = new byte[size];
        var pos = 0;
        head.CopyTo(result);
        pos += head.Length;
        foreach (var i in items) { i.CopyTo(result.AsSpan(pos)); pos += i.Length; }
        return result;
    }

    /// <summary>Deterministic map: keys are pre-encoded CBOR items, sorted by
    /// (length, bytes) per RFC 8949 §4.2.1 core deterministic encoding.</summary>
    public static byte[] EncodeMap(IReadOnlyList<(byte[] Key, byte[] Value)> pairs)
    {
        var sorted = pairs.OrderBy(p => p.Key.Length).ThenBy(p => p.Key, ByteArrayComparer.Instance).ToArray();
        var head = Head(5, (ulong)sorted.Length);
        var size = head.Length;
        foreach (var (k, v) in sorted) size += k.Length + v.Length;
        var result = new byte[size];
        var pos = 0;
        head.CopyTo(result);
        pos += head.Length;
        foreach (var (k, v) in sorted)
        {
            k.CopyTo(result.AsSpan(pos)); pos += k.Length;
            v.CopyTo(result.AsSpan(pos)); pos += v.Length;
        }
        return result;
    }

    /// <summary>Re-encodes a decoded value canonically (used to normalise map keys).</summary>
    public static byte[] EncodeValue(CborValue value) => value switch
    {
        CborValue.CborUInt u => EncodeUInt(u.Value),
        CborValue.CborNInt n => EncodeInt(n.Value),
        CborValue.CborBytesV b => EncodeBytes(b.Value),
        CborValue.CborTextV t => EncodeText(t.Value),
        CborValue.CborBoolV b => EncodeBool(b.Value),
        CborValue.CborNullV => EncodeNull(),
        CborValue.CborArrayV a => EncodeArray(a.Value.Select(EncodeValue).ToArray()),
        CborValue.CborMapV m => EncodeMap(m.Value.Select(p => (p.Key, EncodeValue(p.Item))).ToArray()),
        _ => throw new FormatException("unsupported CBOR value"),
    };

    private static byte[] Head(ulong majorType, ulong value)
    {
        if (value < 24) return [(byte)((majorType << 5) | value)];
        if (value < 256) return [(byte)((majorType << 5) | 24), (byte)value];
        if (value < 65536)
        {
            var b = new byte[3];
            b[0] = (byte)((majorType << 5) | 25);
            b[1] = (byte)(value >> 8);
            b[2] = (byte)value;
            return b;
        }
        if (value <= uint.MaxValue)
        {
            var b = new byte[5];
            b[0] = (byte)((majorType << 5) | 26);
            WriteUInt32BE(b.AsSpan(1), (uint)value);
            return b;
        }
        var b8 = new byte[9];
        b8[0] = (byte)((majorType << 5) | 27);
        WriteUInt64BE(b8.AsSpan(1), value);
        return b8;
    }

    private static void WriteUInt32BE(Span<byte> s, uint v)
    {
        s[0] = (byte)(v >> 24); s[1] = (byte)(v >> 16); s[2] = (byte)(v >> 8); s[3] = (byte)v;
    }

    private static void WriteUInt64BE(Span<byte> s, ulong v)
    {
        for (var i = 0; i < 8; i++) s[i] = (byte)(v >> (56 - 8 * i));
    }

    private sealed class ByteArrayComparer : IComparer<byte[]>
    {
        internal static readonly ByteArrayComparer Instance = new();
        public int Compare(byte[]? x, byte[]? y)
        {
            var n = Math.Min(x!.Length, y!.Length);
            for (var i = 0; i < n; i++)
            {
                var c = x[i].CompareTo(y[i]);
                if (c != 0) return c;
            }
            return x.Length.CompareTo(y.Length);
        }
    }
}
