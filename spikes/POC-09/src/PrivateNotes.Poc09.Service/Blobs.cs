namespace PrivateNotes.Poc09.Service;

/// <summary>Blob chunks are stored as files per D-12 ("files for blob
/// chunks"). Layout: {root}/{vaultId}/{blobId}/{index}. Chunks are opaque
/// ciphertext; they expire 30 days after upload, matching the item lifetime
/// in docs/design/sync-protocol.md. Expiry uses file creation time.</summary>
public sealed class BlobStore(string root)
{
    public const int MaxChunkBytes = 1024 * 1024 + 1024; // 1 MiB + overhead
    public static readonly TimeSpan ChunkLifetime = TimeSpan.FromDays(30);

    private static readonly System.Text.RegularExpressions.Regex SafeId =
        new("^[A-Za-z0-9_-]{1,128}$", System.Text.RegularExpressions.RegexOptions.Compiled);

    public static bool IsSafeId(string id) => SafeId.IsMatch(id);

    private string ChunkPath(string vaultId, string blobId, long index)
        => Path.Combine(root, vaultId, blobId, index.ToString(System.Globalization.CultureInfo.InvariantCulture));

    public async Task PutAsync(string vaultId, string blobId, long index, byte[] data, CancellationToken ct = default)
    {
        var path = ChunkPath(vaultId, blobId, index);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        await File.WriteAllBytesAsync(tmp, data, ct);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Returns the chunk bytes, or null when missing or expired.</summary>
    public async Task<byte[]?> GetAsync(string vaultId, string blobId, long index, DateTimeOffset now, CancellationToken ct = default)
    {
        var path = ChunkPath(vaultId, blobId, index);
        if (!File.Exists(path)) return null;
        var created = new DateTimeOffset(File.GetCreationTimeUtc(path), TimeSpan.Zero);
        if (now - created > ChunkLifetime) return null;
        return await File.ReadAllBytesAsync(path, ct);
    }
}
