using Microsoft.Data.Sqlite;

namespace Lumen.Core;

public sealed partial class FileIndex
{
    // A single warm reader keeps SQLite pages hot. Writers commit independently in WAL mode.
    readonly SemaphoreSlim readerLock=new(1,1);
    readonly Dictionary<FileQuery,Match[]> hot=[];
    SqliteConnection? readerDb;
    Preferences? lastSettings;
    long revision,lastRead;
    bool disposed;
    public Match[] Query(FileQuery q, Preferences prefs, CancellationToken token)
    {
        if(!q.Valid)return [];
        readerLock.Wait(token);
        try
        {
            if(disposed)return [];
            var version=Interlocked.Read(ref revision);
            if(version!=lastRead || !ReferenceEquals(prefs,lastSettings))
            {
                hot.Clear();
                lastSettings=prefs;
                lastRead=version;
            }
            if(hot.TryGetValue(q,out var cached))return cached;
            var rows=ReadRows(q,prefs,token);
            token.ThrowIfCancellationRequested();
            // Cache navigation prefixes only. Never retain typed prose or long paths.
            if((q.Name.Length is >0 and <=3 || q.Recent && q.Name.Length==0) && q.Parent=="" && q.Extension=="" && q.After==null && q.Before==null)
            {
                if(hot.Count>=32)hot.Remove(hot.Keys.First());
                hot[q]=rows;
            }
            return rows;
        }
        finally {readerLock.Release();}
    }
    Match[] ReadRows(FileQuery q, Preferences prefs, CancellationToken token)
    {
        if (!q.Valid) return [];
        token.ThrowIfCancellationRequested();
        var conn = readerDb ??= new SqliteConnection(read);
        if(conn.State!=System.Data.ConnectionState.Open)
        {
            conn.Open();
            using var pragma = conn.CreateCommand();
            pragma.CommandText = "PRAGMA cache_size=-16384; PRAGMA temp_store=MEMORY; PRAGMA mmap_size=268435456;";
            pragma.ExecuteNonQuery();
        }
        using var cancel = token.Register(() => SQLitePCL.raw.sqlite3_interrupt(conn.Handle));
        var start=System.Diagnostics.Stopwatch.GetTimestamp();
        SQLitePCL.raw.sqlite3_progress_handler(conn.Handle,4096,_=>token.IsCancellationRequested || System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds>300 ? 1:0,null);
        var key = new Lexeme(q.Name).Text;
        List<Entry> candidates = [];
        try
        {
            if (key.Length > 0) Select(true);
            if (key.Length == 0 || key.Length >= 3 && candidates.Count < 48) Select(false);
        }
        catch (SqliteException) when (token.IsCancellationRequested) { throw new OperationCanceledException(token); }
        catch (SqliteException e) when(e.SqliteErrorCode==9 && candidates.Count>0) { }
        finally { SQLitePCL.raw.sqlite3_progress_handler(conn.Handle,0,null,null); }
        token.ThrowIfCancellationRequested();
        if (key.Length == 0 || q.Recent)
            return candidates.DistinctBy(x => x.Id).Take(48).Select((x,i) => new Match(x,800-i,[])).ToArray();
        return Search.Rank(candidates,q.Name,prefs,token);
        void Select(bool prefix)
        {
            using var cmd = conn.CreateCommand();
            List<string> conditions = [];
            bool grams = false;
            void Filter(string clause,string parameter,object value)
            {
                conditions.Add(clause);
                cmd.Parameters.AddWithValue(parameter,value);
            }
            if (q.Kind >= 0) Filter("f.folder=$d","$d",q.Kind);
            if (q.Extension != "") Filter("f.ext=$e","$e",q.Extension);
            if (q.After.HasValue) Filter("f.modified >= $a","$a",q.After.Value);
            if (q.Before.HasValue) Filter("f.modified < $b","$b",q.Before.Value);
            if (prefix)
            {
                Filter("f.key >= $start","$start",key);
                Filter("f.key < $end","$end",key + "\U0010FFFF");
            }
            else if (key.Length > 0)
            {
                grams = true;
                Filter("grams.key LIKE $like","$like","%" + key + "%");
                Filter("f.key < $exclude OR f.key >= $other","$exclude",key);
                cmd.Parameters.AddWithValue("$other",key + "\U0010FFFF");
                Filter("instr(f.key,$literal)>0","$literal",key);
            }
            if (q.Parent.Length > 0)
            {
                if (q.Parent.Length >= 3)
                {
                    grams = true;
                    Filter("grams.path LIKE $dir","$dir","%" + q.Parent + "%\\%");
                }
                Filter("instr(upper(f.path),upper($literalDir))>0","$literalDir",q.Parent);
            }
            bool forceNameIndex = prefix && q.Extension == "" && !q.After.HasValue && !q.Before.HasValue;
            cmd.CommandText = "SELECT f.path,f.folder FROM " + (grams ? "grams CROSS JOIN files f ON f.id=grams.rowid" : "files f" + (forceNameIndex ? " INDEXED BY byname" : "")) +
                (conditions.Count > 0 ? " WHERE (" + string.Join(") AND (",conditions) + ")" : "") +
                (grams ? "" : prefix ? " ORDER BY f.key" : " ORDER BY f.modified DESC") + " LIMIT 96";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                token.ThrowIfCancellationRequested();
                string path = reader.GetString(0);
                if (q.Parent.Length > 0 && Path.GetDirectoryName(path)?.Contains(q.Parent,StringComparison.OrdinalIgnoreCase) != true) continue;
                candidates.Add(IndexedPath.Entry(path,reader.GetBoolean(1)));
            }
        }
    }
}
