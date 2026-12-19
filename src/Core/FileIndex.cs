using Microsoft.Data.Sqlite;

namespace Lumen.Core;

/// <summary>Writer methods belong to the scan worker. Readers use independent read-only connections.</summary>
public sealed partial class FileIndex : IDisposable
{
    readonly SqliteConnection writer;
    readonly SqliteCommand upsert;
    readonly string read;
    public FileIndex(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var options = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, DefaultTimeout = 1 };
        read = new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false, DefaultTimeout = 1 }.ToString();
        writer = new(options.ToString());
        try { Initialize(); }
        catch (SqliteException e) when (e.SqliteErrorCode is 11 or 26)
        {
            writer.Close();
            var bad = path + ".bad-" + Guid.NewGuid().ToString("N");
            foreach (var part in new[] { "", "-wal", "-shm" })
                if (File.Exists(path + part)) File.Move(path + part,bad + part);
            Initialize();
        }
        upsert = writer.CreateCommand();
        upsert.CommandText = """
            INSERT INTO files(path,key,folder,ext,modified,stamp) VALUES($p,$k,$d,$e,$m,$s)
            ON CONFLICT(path) DO UPDATE SET path=excluded.path,key=excluded.key,folder=excluded.folder,
              ext=excluded.ext,modified=excluded.modified,stamp=excluded.stamp
            """;
        foreach (string key in new[] {"$p","$k","$e"}) upsert.Parameters.Add(key,SqliteType.Text);
        foreach (string key in new[] {"$d","$m","$s"}) upsert.Parameters.Add(key,SqliteType.Integer);
        upsert.Prepare();
    }
    void Initialize()
    {
        writer.Open();
        using var cmd = writer.CreateCommand();
        cmd.CommandText = "PRAGMA user_version";
        long version = (long)cmd.ExecuteScalar()!;
        if (version > 1) throw new InvalidDataException("This index was created by a newer version.");
        cmd.CommandText = """
            PRAGMA journal_mode=WAL;
            PRAGMA synchronous=NORMAL;
            PRAGMA cache_size=-16384;
            PRAGMA temp_store=MEMORY;
            PRAGMA journal_size_limit=67108864;
            """;
        cmd.ExecuteNonQuery();
        if (version == 1)
        {
            cmd.CommandText = "CREATE INDEX IF NOT EXISTS bystamp ON files(stamp);";
            cmd.ExecuteNonQuery();
            return;
        }
        cmd.CommandText = """
            BEGIN;
            CREATE TABLE files(id INTEGER PRIMARY KEY,path TEXT COLLATE NOCASE UNIQUE NOT NULL,
               key TEXT NOT NULL,folder INTEGER NOT NULL,ext TEXT NOT NULL,modified INTEGER NOT NULL,stamp INTEGER NOT NULL);
            CREATE INDEX byname ON files(key,folder);
            CREATE INDEX bytime ON files(modified DESC);
            CREATE INDEX bykind ON files(folder,modified DESC);
            CREATE INDEX byext ON files(ext,modified DESC);
            CREATE INDEX bystamp ON files(stamp);
            CREATE VIRTUAL TABLE grams USING fts5(key,path,content='files',content_rowid='id',tokenize='trigram',detail=none,columnsize=0);
            CREATE TRIGGER added AFTER INSERT ON files BEGIN
              INSERT INTO grams(rowid,key,path) VALUES(new.id,new.key,new.path);
            END;
            CREATE TRIGGER removed AFTER DELETE ON files BEGIN
              INSERT INTO grams(grams,rowid,key,path) VALUES('delete',old.id,old.key,old.path);
            END;
            CREATE TRIGGER renamed AFTER UPDATE ON files WHEN old.path COLLATE BINARY != new.path OR old.key != new.key BEGIN
              INSERT INTO grams(grams,rowid,key,path) VALUES('delete',old.id,old.key,old.path);
              INSERT INTO grams(rowid,key,path) VALUES(new.id,new.key,new.path);
            END;
            CREATE TABLE volumes(root TEXT PRIMARY KEY,identity TEXT,journal TEXT,checkpoint INTEGER);
            PRAGMA user_version=1;
            COMMIT;
            """;
        cmd.ExecuteNonQuery();
    }
    public void Put(IEnumerable<IndexedPath> items, long stamp, CancellationToken token)
    {
        using var tx = writer.BeginTransaction();
        upsert.Transaction = tx;
        foreach (var item in items)
        {
            token.ThrowIfCancellationRequested();
            var name = Path.GetFileName(item.Path);
            upsert.Parameters["$p"].Value = item.Path;
            upsert.Parameters["$k"].Value = new Lexeme(name).Text;
            upsert.Parameters["$d"].Value = item.Folder ? 1 : 0;
            upsert.Parameters["$e"].Value = item.Folder ? "" : Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
            upsert.Parameters["$m"].Value = item.Modified;
            upsert.Parameters["$s"].Value = stamp;
            upsert.ExecuteNonQuery();
        }
        tx.Commit();
        Interlocked.Increment(ref revision);
        upsert.Transaction = null;
    }
    public void Remove(string? root, long? older = null)
    {
        using var cmd = writer.CreateCommand();
        var prefix = root == null ? "" : Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        cmd.CommandText = "DELETE FROM files WHERE " + (root == null ? "1" : "(path=$p OR (path >= $lo AND path < $hi))") +
            (older.HasValue ? " AND stamp <> $s" : "");
        if (root != null)
        {
            cmd.Parameters.AddWithValue("$p",root);
            cmd.Parameters.AddWithValue("$lo",prefix);
            cmd.Parameters.AddWithValue("$hi",prefix[..^1] + (char)(prefix[^1]+1));
        }
        if (older.HasValue) cmd.Parameters.AddWithValue("$s",older);
        cmd.ExecuteNonQuery();
        Interlocked.Increment(ref revision);
    }
    public string? Checkpoint(string profile)
    {
        using var cmd = writer.CreateCommand();
        cmd.CommandText = "SELECT journal FROM volumes WHERE root='profile' AND identity=$p";
        cmd.Parameters.AddWithValue("$p",profile);
        return cmd.ExecuteScalar() as string;
    }
    public void SetCheckpoint(string profile,string? value)
    {
        using var cmd = writer.CreateCommand();
        cmd.CommandText = "INSERT OR REPLACE INTO volumes VALUES('profile',$p,$v,0)";
        cmd.Parameters.AddWithValue("$p",profile);
        cmd.Parameters.AddWithValue("$v",(object?)value ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }
    public long Count()
    {
        using var cmd = writer.CreateCommand();
        cmd.CommandText = "SELECT count(*) FROM files";
        return (long)cmd.ExecuteScalar()!;
    }
    public void Dispose()
    {
        readerLock.Wait();
        try { disposed=true;readerDb?.Dispose();hot.Clear(); }
        finally {readerLock.Release();}
        upsert.Dispose();
        writer.Dispose();
    }
}
