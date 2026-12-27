namespace PrivateNotes.Poc09.Service;

public sealed record ErrorBody(string Code, string Message);

public sealed record CreateVaultBody(string SetupToken, string VaultId, byte[] GenesisEntry);

public sealed record RosterEntryBody(byte[] Entry);

public sealed record RosterResponse(List<byte[]> Entries);

public sealed record InvitationBody(string InvitationId, string ExpiresAt);

public sealed record JoinBody(
    string DeviceId,
    byte[] SignPublic,
    byte[] KxPublic,
    string Label,
    byte[] Mac);

public sealed record ItemBody(
    byte[] Header,
    byte[] Nonce,
    byte[] Ciphertext,
    byte[] Signature);

public sealed record ItemStatusBody(
    List<string> Pending,
    List<string> Acknowledged,
    string ExpiresAt);

public sealed record InboxEntryBody(long Cursor, ItemBody Item);

public sealed record InboxBody(List<InboxEntryBody> Items, bool More);

public sealed record AckBody(long ThroughCursor);
