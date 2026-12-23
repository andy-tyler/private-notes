using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;
using SQLitePCL;
using Xunit;

namespace PrivateNotes.Poc05.Tests;

/// <summary>
/// Loads the SQLCipher shared library built by spikes/POC-05/native/build.sh
/// through SQLitePCLRaw's dynamic_cdecl provider and Microsoft.Data.Sqlite.
/// </summary>
internal static class SqlCipher
{
    private static readonly object Gate = new();
    private static bool _initialized;

    public static void EnsureInitialized()
    {
        lock (Gate)
        {
            if (_initialized) return;
            var path = NativeLibraryPath();
            var handle = System.Runtime.InteropServices.NativeLibrary.Load(path);
            SQLite3Provider_dynamic_cdecl.Setup("sqlcipher", new Gfp(handle));
            raw.SetProvider(new SQLite3Provider_dynamic_cdecl());
            _initialized = true;
        }
    }

    private sealed class Gfp : IGetFunctionPointer
    {
        private readonly IntPtr _handle;
        public Gfp(IntPtr handle) => _handle = handle;
        public IntPtr GetFunctionPointer(string name) =>
            System.Runtime.InteropServices.NativeLibrary.TryGetExport(_handle, name, out var p) ? p : IntPtr.Zero;
    }

    private static string NativeLibraryPath()
    {
        var env = Environment.GetEnvironmentVariable("POC05_SQLCIPHER_PATH");
        if (!string.IsNullOrEmpty(env)) return Path.GetFullPath(env);

        var rid = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "win-x64" : "linux-x64";
        var file = rid == "win-x64" ? "sqlcipher.dll" : "sqlcipher.so";
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "native", "out", rid, file);
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException(
            $"sqlcipher native library not found; set POC05_SQLCIPHER_PATH or build native/out/{rid}/{file}");
    }
}

public sealed class SqlCipherTests : IDisposable
{
    private const string Key = "correct horse battery staple";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "poc05-" + Guid.NewGuid().ToString("N"));

    public SqlCipherTests()
    {
        Directory.CreateDirectory(_dir);
        SqlCipher.EnsureInitialized();
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private string DbPath(string name) => Path.Combine(_dir, name);

    private static SqliteConnection OpenEncrypted(string path, string key)
    {
        // Pooling=false is required: Microsoft.Data.Sqlite 10 pools connections
        // by default, so Dispose() returns the sqlite3 handle (with its codec
        // context and key already set) to the pool. A pooled handle silently
        // ignores a new PRAGMA key, letting a second "connection" read with the
        // first connection's key. Cache=Private additionally opts out of SQLite
        // shared-cache mode, which would share decrypted pages across
        // connections in the same process.
        var cn = new SqliteConnection($"Data Source={path};Cache=Private;Pooling=false");
        cn.Open();
        Exec(cn, $"PRAGMA key = '{key}';");
        return cn;
    }

    private static void Exec(SqliteConnection cn, string sql)
    {
        using var cmd = cn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection cn, string sql)
    {
        using var cmd = cn.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }

    [Fact]
    public void WrongKey_FailsClosed()
    {
        var path = DbPath("wrongkey.db");
        using (var cn = OpenEncrypted(path, Key))
        {
            Exec(cn, "CREATE TABLE t(x TEXT); INSERT INTO t VALUES('top secret');");
        }

        using var bad = OpenEncrypted(path, "a completely different passphrase");
        var ex = Assert.Throws<SqliteException>(() => Scalar(bad, "SELECT count(*) FROM t"));
        Assert.Contains("not a database", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Canary_NotPresentInDatabaseWalOrJournal()
    {
        var canary = "CANARY-POC05-" + Guid.NewGuid().ToString("N");
        var path = DbPath("canary.db");

        // WAL mode with autocheckpoint off keeps plaintext-sensitive frames in -wal.
        using (var cn = OpenEncrypted(path, Key))
        {
            Exec(cn, "PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0;");
            Exec(cn, "CREATE TABLE notes(body TEXT);" +
                     $"INSERT INTO notes VALUES('{canary}');" +
                     $"INSERT INTO notes VALUES('{canary}-padding-padding-padding');");

            var wal = path + "-wal";
            Assert.True(File.Exists(wal), "expected a live -wal file while the connection is open");

            var scanDir = Path.Combine(_dir, "scan-wal");
            Directory.CreateDirectory(scanDir);
            foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
            {
                var src = path + suffix;
                if (!File.Exists(src)) continue;
                File.Copy(src, Path.Combine(scanDir, Path.GetFileName(src)), overwrite: true);
            }
            AssertNoCanary(scanDir, canary);
            AssertNoPlainSqliteHeader(scanDir);

            Exec(cn, "PRAGMA wal_checkpoint(TRUNCATE);");
            var scanDir2 = Path.Combine(_dir, "scan-checkpoint");
            Directory.CreateDirectory(scanDir2);
            foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
            {
                var src = path + suffix;
                if (!File.Exists(src)) continue;
                File.Copy(src, Path.Combine(scanDir2, Path.GetFileName(src)), overwrite: true);
            }
            AssertNoCanary(scanDir2, canary);
        }

        // Rollback-journal mode: commit, then scan whatever remains on disk.
        var path2 = DbPath("canary-journal.db");
        using (var cn = OpenEncrypted(path2, Key))
        {
            Exec(cn, "PRAGMA journal_mode=DELETE;");
            Exec(cn, "CREATE TABLE notes(body TEXT);" + $"INSERT INTO notes VALUES('{canary}');");
        }
        var scanDir3 = Path.Combine(_dir, "scan-journal");
        Directory.CreateDirectory(scanDir3);
        foreach (var f in Directory.GetFiles(_dir, "canary-journal.db*"))
            File.Copy(f, Path.Combine(scanDir3, Path.GetFileName(f)), overwrite: true);
        AssertNoCanary(scanDir3, canary);
        AssertNoPlainSqliteHeader(scanDir3);
    }

    [Fact]
    public void ClientSchema_Loads_And_Fts5_Works()
    {
        var path = DbPath("schema.db");
        using var cn = OpenEncrypted(path, Key);

        var sqlPath = FindRepoFile("db", "client.sql");
        // Strip `--` comment lines first: comments may contain ';' which would
        // otherwise split a statement in the middle of the comment text.
        var sql = string.Join('\n', File.ReadAllLines(sqlPath)
            .Where(l => !l.TrimStart().StartsWith("--", StringComparison.Ordinal)));
        foreach (var stmt in sql.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = stmt.Trim();
            if (trimmed.Length == 0) continue;
            Exec(cn, trimmed);
        }

        Exec(cn, "INSERT INTO note_fts(note_id, title, body, tags) " +
                 "VALUES('n1', 'Shopping list', 'buy milk and eggs', 'home');");
        var hit = Scalar(cn, "SELECT note_id FROM note_fts WHERE note_fts MATCH 'milk';");
        Assert.Equal("n1", hit);
    }

    [Fact]
    public void Backup_VacuumInto_OpensWithSameKey()
    {
        var path = DbPath("main.db");
        var backup = DbPath("backup.db");
        using (var cn = OpenEncrypted(path, Key))
        {
            Exec(cn, "CREATE TABLE t(x TEXT); INSERT INTO t VALUES('payload');");
            Exec(cn, $"VACUUM INTO '{backup}';");
        }

        using (var cn = OpenEncrypted(backup, Key))
            Assert.Equal("payload", Scalar(cn, "SELECT x FROM t"));

        using var bad = OpenEncrypted(backup, "wrong passphrase here");
        Assert.Throws<SqliteException>(() => Scalar(bad, "SELECT x FROM t"));
    }

    private static void AssertNoCanary(string dir, string canary)
    {
        var needle = System.Text.Encoding.ASCII.GetBytes(canary);
        foreach (var f in Directory.GetFiles(dir))
        {
            var bytes = File.ReadAllBytes(f);
            Assert.False(Contains(bytes, needle), $"canary found in {Path.GetFileName(f)}");
        }
    }

    private static void AssertNoPlainSqliteHeader(string dir)
    {
        var magic = System.Text.Encoding.ASCII.GetBytes("SQLite format 3");
        foreach (var f in Directory.GetFiles(dir))
        {
            var bytes = File.ReadAllBytes(f);
            Assert.False(Contains(bytes, magic), $"plaintext SQLite header found in {Path.GetFileName(f)}");
        }
    }

    private static bool Contains(byte[] haystack, byte[] needle)
    {
        for (var i = 0; i + needle.Length <= haystack.Length; i++)
        {
            var ok = true;
            for (var j = 0; j < needle.Length; j++)
                if (haystack[i + j] != needle[j]) { ok = false; break; }
            if (ok) return true;
        }
        return false;
    }

    private static string FindRepoFile(params string[] parts)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(new[] { dir.FullName }.Concat(parts).ToArray());
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException("could not locate " + string.Join('/', parts));
    }
}
