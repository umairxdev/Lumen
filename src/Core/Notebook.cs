using Microsoft.Data.Sqlite;

namespace Lumen.Core;

public record Note(string Id,string Body,bool Pinned,long Modified)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string Folds {get;init;}="";
    public string Title => Body.Split('\n',2)[0].Trim(' ','#','\r') is { Length:>0 } title ? title[..Math.Min(title.Length,128)] : "Untitled note";
    public string Preview
    {
        get
        {
            int titleEnd=Body.IndexOf('\n');
            if(titleEnd<0)return "No additional text";
            foreach(var line in Body.AsSpan(titleEnd+1).EnumerateLines())
            {
                var text=line.Trim().TrimStart("#> -*".AsSpan());
                if(text.StartsWith("[ ] ") || text.StartsWith("[x] ") || text.StartsWith("[X] "))text=text[4..].TrimStart();
                if(text.IsEmpty || text.StartsWith("\u0060\u0060\u0060") || text.StartsWith("~~~"))continue;
                int length=Math.Min(96,text.Length);
                if(char.IsHighSurrogate(text[length-1]))length--;
                return text[..length].ToString();
            }
            return "No additional text";
        }
    }
    public string Date=>DateTimeOffset.FromUnixTimeSeconds(Modified).LocalDateTime is var local && local.Date==DateTime.Today
        ?local.ToString("HH:mm"):local.ToString("MMM d");
    public Entry Entry() => new("note:"+Id,Kind.Note,Title,Id,Pinned ? "Pinned note" : DateTimeOffset.FromUnixTimeSeconds(Modified).LocalDateTime.ToString("d"));
}
public enum NoteScope { All,Pinned,Tasks,Trash }
public sealed record NoteRevision(long Revision,string Body,long At)
{
    public string Label=>DateTimeOffset.FromUnixTimeSeconds(At).LocalDateTime.ToString("g")+"    "+Body.ReplaceLineEndings(" ").Trim()[..Math.Min(45,Body.ReplaceLineEndings(" ").Trim().Length)];
}
public sealed partial class Notebook
{
    readonly string settings;
    readonly Lock write = new();
    public Notebook(string root)
    {
        Directory.CreateDirectory(root);
        settings=new SqliteConnectionStringBuilder { DataSource=Path.Combine(root,"notes.db"),Pooling=false }.ToString();
        using var db=Connect();
        using var cmd=db.CreateCommand();
        cmd.CommandText="PRAGMA user_version";
        if((long)cmd.ExecuteScalar()!>2)throw new InvalidDataException("A newer version of Lumen saved these notes.");
        cmd.CommandText="""
            PRAGMA journal_mode=WAL;
            PRAGMA synchronous=NORMAL;
            PRAGMA temp_store=MEMORY;
            CREATE TABLE IF NOT EXISTS notes(id TEXT PRIMARY KEY,body TEXT NOT NULL,pinned INTEGER,modified INTEGER,previous TEXT);
            CREATE VIRTUAL TABLE IF NOT EXISTS words USING fts5(body,content='notes',content_rowid='rowid',tokenize='unicode61');
            CREATE TRIGGER IF NOT EXISTS noteAdded AFTER INSERT ON notes BEGIN
               INSERT INTO words(rowid,body)VALUES(new.rowid,new.body);
            END;
            CREATE TRIGGER IF NOT EXISTS noteUpdated AFTER UPDATE OF body ON notes BEGIN
               INSERT INTO words(words,rowid,body)VALUES('delete',old.rowid,old.body);
               INSERT INTO words(rowid,body)VALUES(new.rowid,new.body);
            END;
            CREATE TRIGGER IF NOT EXISTS noteRemoved AFTER DELETE ON notes BEGIN
               INSERT INTO words(words,rowid,body)VALUES('delete',old.rowid,old.body);
            END;
            CREATE TABLE IF NOT EXISTS noteViews(note TEXT PRIMARY KEY,folds TEXT NOT NULL);
            CREATE TRIGGER IF NOT EXISTS noteViewRemoved AFTER DELETE ON notes BEGIN
               DELETE FROM noteViews WHERE note=old.id;
            END;
            CREATE TRIGGER IF NOT EXISTS noteViewReset AFTER UPDATE OF body ON notes WHEN old.body<>new.body BEGIN
               DELETE FROM noteViews WHERE note=new.id;
            END;
            CREATE TABLE IF NOT EXISTS trash(note TEXT PRIMARY KEY,removed INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS versions(revision INTEGER PRIMARY KEY,note TEXT NOT NULL,body TEXT NOT NULL,at INTEGER NOT NULL);
            CREATE INDEX IF NOT EXISTS history ON versions(note,revision DESC);
            CREATE TABLE IF NOT EXISTS removedNotes(id TEXT PRIMARY KEY,deleted INTEGER NOT NULL);
            CREATE INDEX IF NOT EXISTS recentNotes ON notes(pinned DESC,modified DESC);
            PRAGMA user_version=2;
            """;
        cmd.ExecuteNonQuery();
    }
    SqliteConnection Connect()
    {
        var db=new SqliteConnection(settings);
        db.Open();
        return db;
    }
    public bool SaveView(string id,string expectedBody,string folds)
    {
        lock(write)
        {
            using var db=Connect();
            using var cmd=db.CreateCommand();
            cmd.CommandText="""
                INSERT OR REPLACE INTO noteViews(note,folds)
                SELECT id,$folds FROM notes WHERE id=$id AND body=$body AND NOT EXISTS(SELECT 1 FROM trash WHERE note=$id)
                """;
            cmd.Parameters.AddWithValue("$id",id);
            cmd.Parameters.AddWithValue("$body",expectedBody);
            cmd.Parameters.AddWithValue("$folds",folds);
            return cmd.ExecuteNonQuery()==1;
        }
    }
    public Note Save(string id,string body,bool pinned,string folds="")
    {
        lock(write)
        {
            using var db=Connect();
            using var cmd=db.CreateCommand();
            using var tx=db.BeginTransaction();
            cmd.Transaction=tx;
            cmd.CommandText="SELECT 1 FROM trash WHERE note=$id";
            cmd.Parameters.AddWithValue("$id",id);
            if(cmd.ExecuteScalar()!=null)throw new InvalidOperationException("This note is in Trash. Restore it first.");
            cmd.CommandText="""
                INSERT INTO versions(note,body,at)
                SELECT id,body,modified FROM notes WHERE id=$id AND body!=$body AND length(trim(body))>0
                  AND (NOT EXISTS(SELECT 1 FROM versions WHERE note=$id) OR
                    $time-(SELECT at FROM versions WHERE note=$id ORDER BY revision DESC LIMIT 1)>=30);
                DELETE FROM versions WHERE note=$id AND revision NOT IN
                  (SELECT revision FROM versions WHERE note=$id ORDER BY revision DESC LIMIT 50);
                DELETE FROM removedNotes WHERE id=$id;
                INSERT INTO notes(id,body,pinned,modified,previous) VALUES($id,$body,$pin,$time,NULL) ON CONFLICT(id) DO UPDATE SET
                previous=CASE WHEN notes.body!=excluded.body THEN notes.body ELSE notes.previous END,
                body=excluded.body,pinned=excluded.pinned,modified=excluded.modified
                """;
            long time=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            cmd.Parameters.AddWithValue("$body",body);
            cmd.Parameters.AddWithValue("$pin",pinned);
            cmd.Parameters.AddWithValue("$time",time);
            cmd.ExecuteNonQuery();
            cmd.CommandText=folds==""?"DELETE FROM noteViews WHERE note=$id":"INSERT OR REPLACE INTO noteViews(note,folds) VALUES($id,$folds)";
            cmd.Parameters.AddWithValue("$folds",folds);
            cmd.ExecuteNonQuery();
            tx.Commit();
            return new(id,body,pinned,time){Folds=folds};
        }
    }
    public List<NoteRevision> Revisions(string id)
    {
        using var db=Connect();using var cmd=db.CreateCommand();
        cmd.CommandText="""
            SELECT -1,previous,modified FROM notes WHERE id=$id AND previous IS NOT NULL
            UNION ALL
            SELECT revision,body,at FROM (SELECT * FROM versions WHERE note=$id ORDER BY revision DESC)
            """;
        cmd.Parameters.AddWithValue("$id",id);
        using var reader=cmd.ExecuteReader();
        var versions=new List<NoteRevision>();
        while(reader.Read())versions.Add(new(reader.GetInt64(0),reader.GetString(1),reader.GetInt64(2)));
        return versions.DistinctBy(x=>x.Body).ToList();
    }
    public bool IsTrashed(string id)
    {
        using var db=Connect();using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT 1 FROM trash WHERE note=$id";cmd.Parameters.AddWithValue("$id",id);
        return cmd.ExecuteScalar()!=null;
    }
    public void Trash(string id,bool restore=false,bool permanent=false)
    {
        lock(write)
        {
            using var db=Connect();using var tx=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=tx;
            cmd.CommandText=permanent?"""
                INSERT OR REPLACE INTO removedNotes(id,deleted) SELECT note,$time FROM trash WHERE note=$id;
                DELETE FROM versions WHERE note=$id AND EXISTS(SELECT 1 FROM trash WHERE note=$id);
                DELETE FROM notes WHERE id=$id AND EXISTS(SELECT 1 FROM trash WHERE note=$id);
                DELETE FROM trash WHERE note=$id;
                """:restore?"""
                UPDATE notes SET modified=$time WHERE id=$id;
                DELETE FROM trash WHERE note=$id;
                """:"""
                INSERT OR REPLACE INTO trash(note,removed) SELECT id,$time FROM notes WHERE id=$id;
                """;
            cmd.Parameters.AddWithValue("$id",id);
            cmd.Parameters.AddWithValue("$time",DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            cmd.ExecuteNonQuery();tx.Commit();
        }
    }
    public Note? Get(string id,bool previous=false,bool includeTrash=false)
    {
        using var db=Connect();
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT "+(previous?"previous":"body")+",pinned,modified,COALESCE((SELECT folds FROM noteViews WHERE note=$id),'') FROM notes WHERE id=$id"+(includeTrash?"":" AND NOT EXISTS(SELECT 1 FROM trash WHERE note=$id)");
        cmd.Parameters.AddWithValue("$id",id);
        using var r=cmd.ExecuteReader();
        return !r.Read() || r.IsDBNull(0) ? null : new Note(id,r.GetString(0),r.GetBoolean(1),r.GetInt64(2)){Folds=previous?"":r.GetString(3)};
    }
    public List<Note> Search(string needle,CancellationToken token,int limit=100,int offset=0,NoteScope scope=NoteScope.All)
    {
        using var db=Connect();
        using var cancel=token.Register(()=>SQLitePCL.raw.sqlite3_interrupt(db.Handle));
        using var cmd=db.CreateCommand();
        var words=needle.Split(' ',StringSplitOptions.RemoveEmptyEntries).Where(s=>s.Any(char.IsLetterOrDigit)).Select(s=>"\""+s.Replace("\"","\"\"")+"\"*").ToArray();
        string show=scope switch
        {
            NoteScope.Trash=>"trash.note IS NOT NULL",
            NoteScope.Pinned=>"trash.note IS NULL AND pinned=1",
            NoteScope.Tasks=>"trash.note IS NULL AND (instr(body,'[ ] ')>0 OR instr(body,'[] ')>0)",
            _=>"trash.note IS NULL"
        };
        cmd.CommandText="SELECT id,substr(body,1,300),pinned,modified FROM notes LEFT JOIN trash ON trash.note=notes.id WHERE "+show+
            (words.Length>0?" AND notes.rowid IN (SELECT rowid FROM words WHERE words MATCH $q) ":"")+
            " ORDER BY "+(scope==NoteScope.Trash?"removed DESC":"pinned DESC,modified DESC")+",notes.rowid DESC LIMIT $n OFFSET $offset";
        if(words.Length>0) cmd.Parameters.AddWithValue("$q",string.Join(" AND ",words));
        cmd.Parameters.AddWithValue("$n",limit);
        cmd.Parameters.AddWithValue("$offset",offset);
        using var r=cmd.ExecuteReader();
        List<Note> results=[];
        while(r.Read())
        {
            token.ThrowIfCancellationRequested();
            results.Add(new(r.GetString(0),r.GetString(1),r.GetBoolean(2),r.GetInt64(3)));
        }
        return results;
    }
}
