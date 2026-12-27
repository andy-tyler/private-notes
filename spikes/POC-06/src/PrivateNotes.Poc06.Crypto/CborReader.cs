namespace PrivateNotes.Poc06.Crypto;

/// <summary>Decoded CBOR value. Maps keep pairs in wire order; look up text
/// keys with <see cref="CborMap.GetText"/>.</summary>
public abstract record CborValue
{
    public sealed record CborUInt(ulong Value) : CborValue;
    public sealed record CborNInt(long Value) : CborValue; // major type 1 payload
    public sealed record CborBytesV(byte[] Value) : CborValue;
    public sealed record CborTextV(string Value) : CborValue;
    public sealed record CborBoolV(bool Value) : CborValue;
    public sealed record CborNullV : CborValue;
    public sealed record CborArrayV(IReadOnlyList<CborValue> Value) : CborValue;
    public sealed record CborMapV(IReadOnlyList<(byte[] Key, CborValue Item)> Value) : CborValue;
}

public static class CborMap
{
    /// <summary>Finds the value for a text-string key; returns null when absent.</summary>
    public static CborValue? GetText(this CborValue.CborMapV map, string key)
    {
        foreach (var (k, item) in map.Value)
        {
            if (TryDecodeTextKey(k) is { Value: var t } && t == key)
                return item;
        }
        return null;
    }

    private static CborValue.CborTextV? TryDecodeTextKey(byte[] encodedKey)
    {
        try
        {
            return CborReader.Decode(encodedKey) as CborValue.CborTextV;
        }
        catch { return null; }
    }
}

public static class CborReader
{
    public static CborValue Decode(ReadOnlySpan<byte> data)
    {
        var (value, consumed) = DecodeItem(data);
        if (consumed != data.Length)
            throw new FormatException("trailing bytes after CBOR item");
        return value;
    }

    public static CborValue DecodePrefix(ReadOnlySpan<byte> data, out int consumed)
    {
        var (value, c) = DecodeItem(data);
        consumed = c;
        return value;
    }

    private static (CborValue, int) DecodeItem(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty) throw new FormatException("empty CBOR input");
        var ib = data[0];
        var major = ib >> 5;
        var addl = ib & 0x1f;
        var (arg, head) = ReadArgument(data, addl);
        return major switch
        {
            0 => (new CborValue.CborUInt(arg), head),
            1 => (new CborValue.CborNInt(-1 - (long)arg), head),
            2 => ReadBytes(data, head, (int)arg, b => new CborValue.CborBytesV(b)),
            3 => ReadBytes(data, head, (int)arg, b => new CborValue.CborTextV(System.Text.Encoding.UTF8.GetString(b))),
            4 => ReadArray(data, head, (int)arg),
            5 => ReadMap(data, head, (int)arg),
            7 => addl switch
            {
                20 => (new CborValue.CborBoolV(false), head),
                21 => (new CborValue.CborBoolV(true), head),
                22 => (new CborValue.CborNullV(), head),
                23 => throw new FormatException("undefined CBOR value"),
                _ => ReadFloat(data, head, addl),
            },
            _ => throw new FormatException($"unsupported CBOR major type {major}"),
        };
    }

    private static (ulong, int) ReadArgument(ReadOnlySpan<byte> data, int addl)
    {
        if (addl < 24) return ((ulong)addl, 1);
        var n = addl switch { 24 => 1, 25 => 2, 26 => 4, 27 => 8, _ => throw new FormatException("bad additional info") };
        if (data.Length < 1 + n) throw new FormatException("truncated CBOR head");
        ulong v = 0;
        for (var i = 0; i < n; i++) v = (v << 8) | data[1 + i];
        return (v, 1 + n);
    }

    private static (CborValue, int) ReadBytes(ReadOnlySpan<byte> data, int head, int len,
        Func<byte[], CborValue> make)
    {
        if (len < 0 || data.Length < head + len) throw new FormatException("truncated CBOR bytes");
        var b = data.Slice(head, len).ToArray();
        return (make(b), head + len);
    }

    private static (CborValue, int) ReadArray(ReadOnlySpan<byte> data, int head, int count)
    {
        var items = new List<CborValue>(count);
        var pos = head;
        for (var i = 0; i < count; i++)
        {
            var (item, c) = DecodeItem(data[pos..]);
            items.Add(item);
            pos += c;
        }
        return (new CborValue.CborArrayV(items), pos);
    }

    private static (CborValue, int) ReadMap(ReadOnlySpan<byte> data, int head, int count)
    {
        var items = new List<(byte[], CborValue)>(count);
        var pos = head;
        for (var i = 0; i < count; i++)
        {
            var (key, kc) = DecodeItem(data[pos..]);
            pos += kc;
            // Re-encode the key to keep the original wire bytes.
            var keyBytes = CanonicalCbor.EncodeValue(key);
            var (val, vc) = DecodeItem(data[pos..]);
            pos += vc;
            items.Add((keyBytes, val));
        }
        return (new CborValue.CborMapV(items), pos);
    }

    private static (CborValue, int) ReadFloat(ReadOnlySpan<byte> data, int head, int addl)
    {
        // Floats are not used by Private Notes envelopes; reject rather than misparse.
        throw new FormatException($"unsupported CBOR simple/float value (ai={addl})");
    }
}
