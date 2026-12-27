using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace PrivateNotes.Poc09.Service;

public sealed record DeviceRow(byte[] SignPublic, bool Revoked);

public sealed record ItemRow(
    string Id,
    string VaultId,
    string SenderId,
    byte[] Header,
    byte[] Nonce,
    byte[]? Ciphertext,
    byte[] Signature,
    DateTimeOffset ExpiresAt);

public sealed record DeliveryRow(long Cursor, string DeviceId, string ItemId, bool Acked);

public enum PutItemResult { Created, Duplicate, Conflict, VaultNotFound, QuotaExceeded }

public enum AppendRosterResult { Ok, VaultNotFound, Conflict }

public enum SaveJoinResult { Saved, NotFound, Expired, AlreadyUsed }

public sealed record InboxResult(bool ExpiredPending, List<DeliveryRow> Deliveries, bool More);

/// <summary>SQLite store over db/server.sql. Holds routing metadata and
/// ciphertext only; never sees plaintext or keys.</summary>
public sealed class Store
{
    public static readonly TimeSpan ItemLifetime = TimeSpan.FromDays(30);
    public const long MaxCiphertextBytesPerItem = 1024 * 1024;
    public const long MaxVaultCiphertextBytes = 2L * 1024 * 1024 * 1024;

    private readonly string _connectionString;
    private readonly string _schemaSql;

    public Store(string databasePath, string schemaSql)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString();
        _schemaSql = schemaSql;
    }

    public async Task InitAsync(CancellationToken ct = default)
    {
        await using var conn = Open();
        // Idempotent: a failed host start may have already applied the schema.
        await using (var check = conn.CreateCommand())
        {
            check.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'vault'";
            if (Convert.ToInt64(await check.ExecuteScalarAsync(ct)) > 0)
                return;
        }
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = _schemaSql;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    private static string Now(DateTimeOffset t) => t.UtcDateTime.ToString("O");

    private static byte[] Sha256(ReadOnlySpan<byte> data) => SHA256.HashData(data);

    // ---------- vaults and roster ----------

    public async Task<bool> CreateVaultAsync(
        string vaultId, byte[] genesisEntry, RosterFields genesis, DeviceRow? genesisDevice,
        DateTimeOffset now, CancellationToken ct = default)
    {
        await using var conn = Open();
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);
        try
        {
            await Exec(conn, tx, "INSERT INTO vault(id, created_at) VALUES ($id, $now)", ct,
                ("$id", vaultId), ("$now", Now(now)));
            var hash = Sha256(genesisEntry);
            await Exec(conn, tx,
                "INSERT INTO roster(vault_id, idx, entry, hash) VALUES ($v, 0, $e, $h)", ct,
                ("$v", vaultId), ("$e", genesisEntry), ("$h", hash));
            if (genesisDevice is not null && genesis.DeviceId is not null)
            {
                await Exec(conn, tx,
                    "INSERT INTO device(vault_id, id, sign_public, revoked) VALUES ($v, $d, $k, 0)", ct,
                    ("$v", vaultId), ("$d", genesis.DeviceId), ("$k", genesisDevice.SignPublic));
            }
            await tx.CommitAsync(ct);
            return true;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19) // SQLITE_CONSTRAINT
        {
            return false;
        }
    }

    public async Task<List<byte[]>> GetRosterAsync(string vaultId, CancellationToken ct = default)
    {
        var entries = new List<byte[]>();
        await using var conn = Open();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT entry FROM roster WHERE vault_id = $v ORDER BY idx";
        cmd.Parameters.AddWithValue("$v", vaultId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            entries.Add((byte[])reader.GetValue(0));
        return entries;
    }

    public async Task<AppendRosterResult> AppendRosterAsync(
        string vaultId, byte[] entry, RosterFields fields, DateTimeOffset now, CancellationToken ct = default)
    {
        await using var conn = Open();
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

        var count = await Scalar<long>(conn, tx,
            "SELECT COUNT(*) FROM roster WHERE vault_id = $v", ct, ("$v", vaultId));
        if (count < 0) return AppendRosterResult.VaultNotFound;
        if (fields.Index != count) return AppendRosterResult.Conflict;

        if (count > 0)
        {
            var head = await Scalar<byte[]>(conn, tx,
                "SELECT hash FROM roster WHERE vault_id = $v AND idx = $i", ct,
                ("$v", vaultId), ("$i", count - 1));
            if (head is null || !head.AsSpan().SequenceEqual(fields.PreviousHash))
                return AppendRosterResult.Conflict;
        }
        else if (fields.PreviousHash.Length != 0)
        {
            return AppendRosterResult.Conflict;
        }

        var hash = Sha256(entry);
        await Exec(conn, tx,
            "INSERT INTO roster(vault_id, idx, entry, hash) VALUES ($v, $i, $e, $h)", ct,
            ("$v", vaultId), ("$i", count), ("$e", entry), ("$h", hash));

        if (fields.Action == "add" && fields.DeviceId is not null && fields.SignPublic is not null)
        {
            // Revocation is sticky: a later add refreshes keys but does not clear revoked.
            await Exec(conn, tx,
                "INSERT INTO device(vault_id, id, sign_public, revoked) VALUES ($v, $d, $k, 0) " +
                "ON CONFLICT(vault_id, id) DO UPDATE SET sign_public = excluded.sign_public", ct,
                ("$v", vaultId), ("$d", fields.DeviceId), ("$k", fields.SignPublic));
        }
        else if (fields.Action == "revoke" && fields.DeviceId is not null)
        {
            await Exec(conn, tx,
                "UPDATE device SET revoked = 1 WHERE vault_id = $v AND id = $d", ct,
                ("$v", vaultId), ("$d", fields.DeviceId));
        }

        await tx.CommitAsync(ct);
        return AppendRosterResult.Ok;
    }

    // ---------- devices ----------

    public async Task<DeviceRow?> GetDeviceAsync(string vaultId, string deviceId, CancellationToken ct = default)
    {
        await using var conn = Open();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT sign_public, revoked FROM device WHERE vault_id = $v AND id = $d";
        cmd.Parameters.AddWithValue("$v", vaultId);
        cmd.Parameters.AddWithValue("$d", deviceId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        return new DeviceRow((byte[])reader.GetValue(0), reader.GetInt32(1) != 0);
    }

    public async Task<bool> DeviceExistsAsync(string vaultId, string deviceId, CancellationToken ct = default)
        => await GetDeviceAsync(vaultId, deviceId, ct) is not null;

    // ---------- invitations ----------

    public async Task<bool> CreateInvitationAsync(
        string vaultId, string invitationId, DateTimeOffset expiresAt, CancellationToken ct = default)
    {
        await using var conn = Open();
        try
        {
            await Exec(conn, null,
                "INSERT INTO invitation(id, vault_id, expires_at, join_request) VALUES ($i, $v, $e, NULL)", ct,
                ("$i", invitationId), ("$v", vaultId), ("$e", Now(expiresAt)));
            return true;
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            return false;
        }
    }

    public async Task<(string VaultId, DateTimeOffset ExpiresAt, byte[]? JoinRequest)?> GetInvitationAsync(
        string invitationId, CancellationToken ct = default)
    {
        await using var conn = Open();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT vault_id, expires_at, join_request FROM invitation WHERE id = $i";
        cmd.Parameters.AddWithValue("$i", invitationId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        var vaultId = reader.GetString(0);
        var expiresAt = DateTimeOffset.Parse(reader.GetString(1));
        var join = reader.IsDBNull(2) ? null : (byte[])reader.GetValue(2);
        return (vaultId, expiresAt, join);
    }

    /// <summary>Stores the join request atomically: only when the invitation is
    /// unexpired and unused. Returns why it failed otherwise.</summary>
    public async Task<SaveJoinResult> SaveJoinAsync(
        string invitationId, byte[] joinRequest, DateTimeOffset now, CancellationToken ct = default)
    {
        await using var conn = Open();
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);
        var inv = await GetInvitationAsync(invitationId, ct);
        if (inv is null) return SaveJoinResult.NotFound;
        if (inv.Value.ExpiresAt <= now) return SaveJoinResult.Expired;
        if (inv.Value.JoinRequest is not null) return SaveJoinResult.AlreadyUsed;
        await Exec(conn, tx,
            "UPDATE invitation SET join_request = $j WHERE id = $i AND join_request IS NULL", ct,
            ("$j", joinRequest), ("$i", invitationId));
        await tx.CommitAsync(ct);
        return SaveJoinResult.Saved;
    }

    // ---------- items and delivery ----------

    public async Task<PutItemResult> PutItemAsync(
        string vaultId, string itemId, string senderId, ItemBody item, DateTimeOffset now,
        CancellationToken ct = default)
    {
        await using var conn = Open();
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

        var existing = await GetItemAsync(conn, tx, itemId, ct);
        if (existing is not null)
        {
            var identical = existing.VaultId == vaultId
                && existing.Header.AsSpan().SequenceEqual(item.Header)
                && existing.Nonce.AsSpan().SequenceEqual(item.Nonce)
                && (existing.Ciphertext is null ? item.Ciphertext is null
                        : existing.Ciphertext.AsSpan().SequenceEqual(item.Ciphertext))
                && existing.Signature.AsSpan().SequenceEqual(item.Signature);
            return identical ? PutItemResult.Duplicate : PutItemResult.Conflict;
        }

        var vaultExists = await Scalar<long>(conn, tx,
            "SELECT COUNT(*) FROM vault WHERE id = $v", ct, ("$v", vaultId)) > 0;
        if (!vaultExists) return PutItemResult.VaultNotFound;

        var used = await Scalar<long>(conn, tx,
            "SELECT COALESCE(SUM(LENGTH(ciphertext)), 0) FROM item WHERE vault_id = $v", ct,
            ("$v", vaultId));
        if (used + item.Ciphertext.Length > MaxVaultCiphertextBytes)
            return PutItemResult.QuotaExceeded;

        var expiresAt = Now(now + ItemLifetime);
        await Exec(conn, tx,
            "INSERT INTO item(id, vault_id, sender_id, header, nonce, ciphertext, signature, expires_at) " +
            "VALUES ($id, $v, $s, $h, $n, $c, $g, $e)", ct,
            ("$id", itemId), ("$v", vaultId), ("$s", senderId),
            ("$h", item.Header), ("$n", item.Nonce), ("$c", item.Ciphertext),
            ("$g", item.Signature), ("$e", expiresAt));

        // Fan out to every active device except the sender.
        await using (var fan = conn.CreateCommand())
        {
            fan.Transaction = tx;
            fan.CommandText =
                "INSERT INTO delivery(device_id, item_id) " +
                "SELECT id, $item FROM device WHERE vault_id = $v AND revoked = 0 AND id != $sender";
            fan.Parameters.AddWithValue("$item", itemId);
            fan.Parameters.AddWithValue("$v", vaultId);
            fan.Parameters.AddWithValue("$sender", senderId);
            await fan.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
        return PutItemResult.Created;
    }

    public async Task<ItemRow?> GetItemAsync(string itemId, CancellationToken ct = default)
    {
        await using var conn = Open();
        return await GetItemAsync(conn, null, itemId, ct);
    }

    private static async Task<ItemRow?> GetItemAsync(SqliteConnection conn, SqliteTransaction? tx, string itemId, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText =
            "SELECT id, vault_id, sender_id, header, nonce, ciphertext, signature, expires_at FROM item WHERE id = $id";
        cmd.Parameters.AddWithValue("$id", itemId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;
        return new ItemRow(
            reader.GetString(0), reader.GetString(1), reader.GetString(2),
            (byte[])reader.GetValue(3), (byte[])reader.GetValue(4),
            reader.IsDBNull(5) ? null : (byte[])reader.GetValue(5),
            (byte[])reader.GetValue(6),
            DateTimeOffset.Parse(reader.GetString(7)));
    }

    /// <summary>Pending = delivered but unacknowledged; acknowledged = acked.
    /// Only devices that were active at upload time have delivery rows.</summary>
    public async Task<(List<string> Pending, List<string> Acknowledged, string ExpiresAt)?> GetItemStatusAsync(
        string vaultId, string itemId, CancellationToken ct = default)
    {
        var item = await GetItemAsync(itemId, ct);
        if (item is null || item.VaultId != vaultId) return null;

        var pending = new List<string>();
        var acked = new List<string>();
        await using var conn = Open();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            "SELECT device_id, acked_at FROM delivery WHERE item_id = $i";
        cmd.Parameters.AddWithValue("$i", itemId);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            (reader.IsDBNull(1) ? pending : acked).Add(reader.GetString(0));
        }
        return (pending, acked, item.ExpiresAt.UtcDateTime.ToString("O"));
    }

    /// <summary>Fetch unacknowledged deliveries after a cursor. If the device
    /// has an unacknowledged delivery to an expired item, reports
    /// <see cref="InboxResult.ExpiredPending"/> so the caller can answer 410.</summary>
    public async Task<InboxResult> GetInboxAsync(
        string vaultId, string deviceId, long after, int limit, DateTimeOffset now,
        CancellationToken ct = default)
    {
        await using var conn = Open();
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);

        var expiredPending = await Scalar<long>(conn, tx,
            "SELECT COUNT(*) FROM delivery d JOIN item i ON d.item_id = i.id " +
            "WHERE d.device_id = $d AND d.acked_at IS NULL AND i.vault_id = $v AND i.expires_at < $now",
            ct, ("$d", deviceId), ("$v", vaultId), ("$now", Now(now))) > 0;
        if (expiredPending)
        {
            await tx.CommitAsync(ct);
            return new InboxResult(true, [], false);
        }

        // Purge expired items that nobody is still waiting on.
        await Exec(conn, tx,
            "DELETE FROM delivery WHERE acked_at IS NOT NULL AND item_id IN " +
            "(SELECT id FROM item WHERE vault_id = $v AND expires_at < $now)", ct,
            ("$v", vaultId), ("$now", Now(now)));
        await Exec(conn, tx,
            "DELETE FROM item WHERE vault_id = $v AND expires_at < $now AND NOT EXISTS " +
            "(SELECT 1 FROM delivery d WHERE d.item_id = item.id AND d.acked_at IS NULL)", ct,
            ("$v", vaultId), ("$now", Now(now)));

        var deliveries = new List<DeliveryRow>();
        await using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText =
                "SELECT d.cursor, d.device_id, d.item_id, d.acked_at FROM delivery d " +
                "JOIN item i ON d.item_id = i.id " +
                "WHERE d.device_id = $d AND i.vault_id = $v AND d.acked_at IS NULL AND d.cursor > $after " +
                "ORDER BY d.cursor LIMIT $limit";
            cmd.Parameters.AddWithValue("$d", deviceId);
            cmd.Parameters.AddWithValue("$v", vaultId);
            cmd.Parameters.AddWithValue("$after", after);
            cmd.Parameters.AddWithValue("$limit", limit + 1);
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                deliveries.Add(new DeliveryRow(
                    reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                    !reader.IsDBNull(3)));
            }
        }

        var more = deliveries.Count > limit;
        if (more) deliveries.RemoveAt(deliveries.Count - 1);
        await tx.CommitAsync(ct);
        return new InboxResult(false, deliveries, more);
    }

    /// <summary>Returns deliveries with their items for the inbox response.</summary>
    public async Task<InboxBody> BuildInboxAsync(
        InboxResult result, CancellationToken ct = default)
    {
        var items = new List<InboxEntryBody>();
        foreach (var d in result.Deliveries)
        {
            var item = await GetItemAsync(d.ItemId, ct);
            if (item is null) continue;
            items.Add(new InboxEntryBody(d.Cursor, new ItemBody(
                item.Header, item.Nonce, item.Ciphertext ?? [], item.Signature)));
        }
        return new InboxBody(items, result.More);
    }

    public async Task AckAsync(
        string vaultId, string deviceId, long throughCursor, DateTimeOffset now, CancellationToken ct = default)
    {
        await using var conn = Open();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText =
            "UPDATE delivery SET acked_at = $now WHERE device_id = $d AND acked_at IS NULL " +
            "AND cursor <= $c AND item_id IN (SELECT id FROM item WHERE vault_id = $v)";
        cmd.Parameters.AddWithValue("$now", Now(now));
        cmd.Parameters.AddWithValue("$d", deviceId);
        cmd.Parameters.AddWithValue("$c", throughCursor);
        cmd.Parameters.AddWithValue("$v", vaultId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    // ---------- request nonces ----------

    /// <summary>Records a request nonce; false when it was already seen
    /// (replay). Nonces older than a day are pruned opportunistically.</summary>
    public async Task<bool> TryRecordNonceAsync(
        string deviceId, string nonce, DateTimeOffset now, CancellationToken ct = default)
    {
        await using var conn = Open();
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync(ct);
        await Exec(conn, tx,
            "DELETE FROM nonce WHERE seen_at < $cutoff", ct,
            ("$cutoff", Now(now - TimeSpan.FromDays(1))));
        try
        {
            await Exec(conn, tx,
                "INSERT INTO nonce(device_id, value, seen_at) VALUES ($d, $n, $t)", ct,
                ("$d", deviceId), ("$n", nonce), ("$t", Now(now)));
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            return false;
        }
        await tx.CommitAsync(ct);
        return true;
    }

    // ---------- helpers ----------

    private static async Task Exec(
        SqliteConnection conn, SqliteTransaction? tx, string sql, CancellationToken ct,
        params (string Name, object? Value)[] parameters)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static Task Exec(
        SqliteConnection conn, SqliteTransaction? tx, string sql,
        params (string Name, object? Value)[] parameters)
        => Exec(conn, tx, sql, CancellationToken.None, parameters);

    private static async Task<T?> Scalar<T>(
        SqliteConnection conn, SqliteTransaction tx, string sql, CancellationToken ct,
        params (string Name, object? Value)[] parameters)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        var result = await cmd.ExecuteScalarAsync(ct);
        if (result is null || result == DBNull.Value) return default;
        if (typeof(T) == typeof(byte[]) && result is byte[] bytes)
            return (T)(object)bytes;
        return (T)Convert.ChangeType(result, typeof(T));
    }

    private static string HexLower(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();

    internal static string BuildRequestSignatureMessage(
        string method, string pathAndQuery, string vault, string device,
        string time, string nonce, byte[] bodySha256)
    {
        var sb = new StringBuilder("pn/v1/req\n")
            .Append(method).Append('\n')
            .Append(pathAndQuery).Append('\n')
            .Append(vault).Append('\n')
            .Append(device).Append('\n')
            .Append(time).Append('\n')
            .Append(nonce).Append('\n')
            .Append(HexLower(bodySha256));
        return sb.ToString();
    }
}
