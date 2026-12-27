using System.Security.Cryptography;
using System.Text;
using NSec.Cryptography;
using PrivateNotes.Poc06.Crypto;

namespace PrivateNotes.Poc09.Tests;

/// <summary>Builds roster entries per docs/design/crypto.md and tracks the
/// hash chain the service enforces: head hash = SHA-256(entry bytes),
/// each entry's previousHash = prior head hash (empty for entry 0).</summary>
public sealed class RosterChain
{
    public string VaultId { get; }
    public int Count { get; private set; }
    public byte[] HeadHash { get; private set; } = [];

    public RosterChain(string vaultId) => VaultId = vaultId;

    /// <summary>Entry 0: authority-signed genesis add for the creator device.</summary>
    public byte[] GenesisEntry(TestDevice device)
    {
        var entry = BuildEntry(0, [], "add", device.Id, device.SignPublic, device.KxPublic, "authority");
        HeadHash = SHA256.HashData(entry);
        Count = 1;
        return entry;
    }

    /// <summary>Appended entry for POST /roster. Updates chain state only on success —
    /// callers should advance manually when a submission is rejected.</summary>
    public byte[] NextEntry(string action, TestDevice target, string signerId = "authority")
    {
        var entry = BuildEntry(Count, HeadHash, action, target.Id, target.SignPublic, target.KxPublic, signerId);
        return entry;
    }

    public void Commit(byte[] entry)
    {
        HeadHash = SHA256.HashData(entry);
        Count++;
    }

    private byte[] BuildEntry(long index, byte[] previousHash, string action,
        string deviceId, byte[] signPublic, byte[] kxPublic, string signerId)
    {
        var pairs = new List<(byte[] Key, byte[] Value)>
        {
            (CanonicalCbor.EncodeText("v"), CanonicalCbor.EncodeUInt(1)),
            (CanonicalCbor.EncodeText("vaultId"), CanonicalCbor.EncodeText(VaultId)),
            (CanonicalCbor.EncodeText("index"), CanonicalCbor.EncodeUInt((ulong)index)),
            (CanonicalCbor.EncodeText("previousHash"), CanonicalCbor.EncodeBytes(previousHash)),
            (CanonicalCbor.EncodeText("action"), CanonicalCbor.EncodeText(action)),
            (CanonicalCbor.EncodeText("deviceId"), CanonicalCbor.EncodeText(deviceId)),
            (CanonicalCbor.EncodeText("signPublic"), CanonicalCbor.EncodeBytes(signPublic)),
            (CanonicalCbor.EncodeText("kxPublic"), CanonicalCbor.EncodeBytes(kxPublic)),
            (CanonicalCbor.EncodeText("label"), CanonicalCbor.EncodeText("test-device")),
            (CanonicalCbor.EncodeText("epoch"), CanonicalCbor.EncodeUInt(1)),
            (CanonicalCbor.EncodeText("signerId"), CanonicalCbor.EncodeText(signerId)),
            // The service does not verify roster signatures (clients do); a
            // fixed 64-byte placeholder keeps the field shape honest.
            (CanonicalCbor.EncodeText("signature"), CanonicalCbor.EncodeBytes(new byte[64])),
        };
        return CanonicalCbor.EncodeMap(pairs);
    }
}

/// <summary>Builds sync items per docs/design/crypto.md "Sync item":
/// header CBOR, AEAD ciphertext, Ed25519 signature over
/// "pn/v1/item" || header || nonce || ciphertext.</summary>
public sealed class SyncItemFactory
{
    private readonly AeadAlgorithm _aead = AeadAlgorithm.XChaCha20Poly1305;
    private readonly Key _itemKey;

    public SyncItemFactory()
    {
        _itemKey = Key.Import(_aead, RandomNumberGenerator.GetBytes(32), KeyBlobFormat.RawSymmetricKey);
    }

    public (byte[] Header, byte[] Nonce, byte[] Ciphertext, byte[] Signature) Create(
        TestDevice sender, string vaultId, string itemId, byte[] plaintext, ulong senderSeq = 1, ulong epoch = 1)
    {
        var header = CanonicalCbor.EncodeMap(new List<(byte[], byte[])>
        {
            (CanonicalCbor.EncodeText("v"), CanonicalCbor.EncodeUInt(1)),
            (CanonicalCbor.EncodeText("suite"), CanonicalCbor.EncodeUInt(1)),
            (CanonicalCbor.EncodeText("itemId"), CanonicalCbor.EncodeText(itemId)),
            (CanonicalCbor.EncodeText("vaultId"), CanonicalCbor.EncodeText(vaultId)),
            (CanonicalCbor.EncodeText("senderId"), CanonicalCbor.EncodeText(sender.Id)),
            (CanonicalCbor.EncodeText("senderSeq"), CanonicalCbor.EncodeUInt(senderSeq)),
            (CanonicalCbor.EncodeText("epoch"), CanonicalCbor.EncodeUInt(epoch)),
            (CanonicalCbor.EncodeText("kind"), CanonicalCbor.EncodeText("note")),
        });

        var nonce = RandomNumberGenerator.GetBytes(24);
        var ciphertext = _aead.Encrypt(_itemKey, nonce, header, plaintext);
        var signature = sender.SignBytes(
            Encoding.ASCII.GetBytes("pn/v1/item").Concat(header).Concat(nonce).Concat(ciphertext).ToArray());

        return (header, nonce, ciphertext, signature);
    }

    public ServiceClient.ItemRequest ToRequest(
        (byte[] Header, byte[] Nonce, byte[] Ciphertext, byte[] Signature) item)
        => new(ServiceClient.B64(item.Header), ServiceClient.B64(item.Nonce),
               ServiceClient.B64(item.Ciphertext), ServiceClient.B64(item.Signature));

    public byte[] Decrypt(byte[] nonce, byte[] ciphertext, byte[] header)
        => _aead.Decrypt(_itemKey, nonce, header, ciphertext)!;
}
