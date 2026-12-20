using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Lumen.Core;

namespace Lumen.Windows;

public sealed record Clip(string Type,string Text,byte[]? Png=null,string[]? Files=null)
{
    // Omit absent formats to keep deduplication signatures compatible with earlier stores.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Html {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Rtf {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Formatted=>Html!=null || Rtf!=null;
    public Clip As(string format)=>format switch
    {
        "original"=>this,
        "plain" when Png==null=>FromText(Text),
        "html" when Html!=null=>this with{Rtf=null},
        "rtf" when Rtf!=null=>this with{Html=null},
        _=>throw new InvalidOperationException("This format is not available for the selected entry.")
    };
    public static string? Swatch(string value)
    {
        var s=value.Trim();
        if(s.Length>96)return null;
        if(s.Length is 4 or 5 or 7 or 9 && s[0]=='#' && s[1..].All(char.IsAsciiHexDigit))
        {
            // CSS shorthand and trailing alpha. Display on the panel's background.
            if(s.Length<=5)s="#"+string.Concat(s[1..].Select(c=>new string(c,2)));
            return s.Length==9 ? "#"+s[7..]+s[1..7] : s;
        }
        if(s.EndsWith(')') && (s.StartsWith("rgb(",StringComparison.OrdinalIgnoreCase) || s.StartsWith("hsl(",StringComparison.OrdinalIgnoreCase)))
        {
            try {return Developer.ConvertText("Convert Color",s)[..7];}
            catch(Exception e) when (e is FormatException or OverflowException){ }
        }
        return null;
    }
    public static Clip FromText(string text)
    {
        string sample=text.Trim();
        if(sample.Length is 0 or >8192 || sample.Any(char.IsControl))return new("Text",text);
        if(Swatch(sample)!=null)return new("Color",text);
        if(!sample.Any(char.IsWhiteSpace))
        {
            if(Uri.TryCreate(sample,UriKind.Absolute,out var address) && address.Scheme is "http" or "https" && !string.IsNullOrEmpty(address.Host))return new("Link",text);
            if(sample.Contains('@') && sample.Length<=320 && System.Net.Mail.MailAddress.TryCreate(sample,out var mail) &&
                mail.Address==sample && mail.Host.Contains('.'))return new("Email",text);
        }
        return new("Text",text);
    }
}
public sealed record ClipSummary(long Id,bool Pinned,string Type,string Text,long At,string Source="",string Name="",long First=0,int Copies=1,bool Rich=false,bool Recognized=false)
{
    public string Display => Name!=""?Name:Type switch
    {
        "Image"=>"Image  ·  "+Text,
        "Files"=>Path.GetFileName(Text.Split('\r','\n')[0]),
        _=>Text.ReplaceLineEndings(" ").Trim()
    };
    public string Section(DateTime now)
    {
        if(Pinned)return "Pinned";
        var days=(now.Date-DateTimeOffset.FromUnixTimeSeconds(At).LocalDateTime.Date).Days;
        return days switch { <=0=>"Today",1=>"Yesterday",<7=>"Previous 7 days",<31=>"Previous 30 days",_=>"Earlier" };
    }
}

/// <summary>SQL holds only sealed blobs, an HMAC for deduplication, and retention metadata.</summary>
public sealed partial class Vault : IDisposable
{
    readonly SqliteConnection db;
    readonly byte[] key;
    // Decrypted summaries live only while a user is browsing, never in a disk index.
    readonly Dictionary<long,(string[] Data,string Source,string Title)> summaries=[];
    int cachedChars;
    long? unpinnedEstimate;
    public void ForgetPreviews(){ClearOrder();summaries.Clear();cachedChars=0;}
    void Invalidate(long id)
    {
        ClearOrder();
        unpinnedEstimate=null;
        if(summaries.Remove(id,out var item))cachedChars-=item.Data.Sum(s=>s.Length)+item.Source.Length+item.Title.Length;
    }
    static byte[] Summary(Clip clip,string recognized="")
    {
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new[] {clip.Type,clip.Text,recognized,clip.Formatted?"rich":""});
        try { return Seal(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
    static byte[] Seal(byte[] payload) => ProtectedData.Protect(payload,null,DataProtectionScope.CurrentUser);
    static byte[] Open(byte[] payload) => ProtectedData.Unprotect(payload,null,DataProtectionScope.CurrentUser);
    static string OpenString(byte[] payload)
    {
        var clear=Open(payload);
        try { return Encoding.UTF8.GetString(clear); }
        finally { CryptographicOperations.ZeroMemory(clear); }
    }
    static T? OpenJson<T>(byte[] payload)
    {
        var clear=Open(payload);
        try { return JsonSerializer.Deserialize<T>(clear); }
        finally { CryptographicOperations.ZeroMemory(clear); }
    }
    public Vault(string root)
    {
        Directory.CreateDirectory(root);
        db = new(new SqliteConnectionStringBuilder { DataSource=Path.Combine(root,"clipboard.db"),Pooling=false }.ToString());
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode=WAL;
            PRAGMA synchronous=NORMAL;
            PRAGMA wal_autocheckpoint=512;
            PRAGMA journal_size_limit=4194304;
            PRAGMA secure_delete=ON;
            CREATE TABLE IF NOT EXISTS secret(id INTEGER PRIMARY KEY,data BLOB NOT NULL);
            CREATE TABLE IF NOT EXISTS clips(id INTEGER PRIMARY KEY AUTOINCREMENT,signature BLOB UNIQUE NOT NULL,
              payload BLOB NOT NULL,summary BLOB NOT NULL,pinned INTEGER NOT NULL DEFAULT 0,at INTEGER NOT NULL);
            """;
        cmd.ExecuteNonQuery();
        cmd.CommandText="PRAGMA user_version";
        long version=(long)cmd.ExecuteScalar()!;
        if(version>2)throw new InvalidDataException("This clipboard was saved by a newer version.");
        if(version<2)
        {
            cmd.CommandText="SELECT COUNT(*) FROM pragma_table_info('clips') WHERE name='copies';";
            bool alreadyMigrated=(long)cmd.ExecuteScalar()!>0;
            cmd.CommandText=alreadyMigrated?"PRAGMA user_version=2;":"""
                BEGIN IMMEDIATE;
                ALTER TABLE clips ADD COLUMN source BLOB;
                ALTER TABLE clips ADD COLUMN title BLOB;
                ALTER TABLE clips ADD COLUMN first_at INTEGER;
                ALTER TABLE clips ADD COLUMN copies INTEGER NOT NULL DEFAULT 1;
                UPDATE clips SET first_at=at;
                PRAGMA user_version=2;
                COMMIT;
                """;
            cmd.ExecuteNonQuery();
        }
        // Seconds remain the display/retention unit. A monotonic tie-breaker puts a
        // repeated copy first even when multiple clipboard changes share a timestamp.
        // The triggers also cover inserts from pre-migration versions of the app.
        cmd.CommandText="SELECT COUNT(*) FROM pragma_table_info('clips') WHERE name='copy_order'";
        if((long)cmd.ExecuteScalar()! == 0)
        {
            cmd.CommandText="""
                BEGIN IMMEDIATE;
                ALTER TABLE clips ADD COLUMN copy_order INTEGER NOT NULL DEFAULT 0;
                UPDATE clips SET copy_order=id;
                CREATE INDEX IF NOT EXISTS latestCopy ON clips(copy_order DESC);
                CREATE INDEX IF NOT EXISTS sequenceOrder ON clips(at DESC,copy_order DESC);
                CREATE INDEX IF NOT EXISTS historyOrder ON clips(pinned DESC,at DESC,copy_order DESC);
                DROP INDEX IF EXISTS bydate;
                CREATE TRIGGER clipInserted AFTER INSERT ON clips BEGIN
                    UPDATE clips SET copy_order=(SELECT MAX(copy_order)+1 FROM clips) WHERE id=NEW.id;
                END;
                CREATE TRIGGER clipCopied AFTER UPDATE OF copies ON clips BEGIN
                    UPDATE clips SET copy_order=(SELECT MAX(copy_order)+1 FROM clips) WHERE id=NEW.id;
                END;
                COMMIT;
                """;
            cmd.ExecuteNonQuery();
        }
        cmd.CommandText="SELECT data FROM secret WHERE id=1;";
        if (cmd.ExecuteScalar() is byte[] data) key=Open(data);
        else
        {
            key=RandomNumberGenerator.GetBytes(32);
            cmd.CommandText="INSERT INTO secret VALUES(1,$data)";
            cmd.Parameters.AddWithValue("$data",Seal(key));
            cmd.ExecuteNonQuery();
        }
        PrepareLookup();
    }
    public long Put(Clip item,long at,string source="")
    {
        byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(item);
        using var cmd = db.CreateCommand();
        cmd.CommandText="""
            INSERT INTO clips(signature,payload,summary,at,first_at,source,lookup_v1) VALUES($signature,$data,$summary,$at,$at,$source,$lookup)
            ON CONFLICT(signature) DO UPDATE SET at=excluded.at,source=excluded.source,copies=copies+1 RETURNING id;
            """;
        var signature=HMACSHA256.HashData(key,bytes);
        cmd.Parameters.AddWithValue("$signature",signature);
        var packed=PackLookup([item.Type,item.Text,"",item.Formatted?"rich":""],source,"",signature);
        cmd.Parameters.AddWithValue("$lookup",(object?)packed??DBNull.Value);
        var sealedData=Seal(bytes);
        var sealedSummary=Summary(item);
        var sealedSource=Seal(Encoding.UTF8.GetBytes(source));
        cmd.Parameters.AddWithValue("$data",sealedData);
        cmd.Parameters.AddWithValue("$summary",sealedSummary);
        cmd.Parameters.AddWithValue("$at",at);
        cmd.Parameters.AddWithValue("$source",sealedSource);
        CryptographicOperations.ZeroMemory(bytes);
        // Step through SQLITE_DONE. Leaving RETURNING at its first row can bypass
        // the automatic WAL checkpoint even after the reader is disposed.
        using var rows=cmd.ExecuteReader();
        if(!rows.Read())throw new InvalidDataException("Clipboard entry was not recorded.");
        long id=rows.GetInt64(0);
        if(rows.Read())throw new InvalidDataException("Unexpected clipboard write result.");
        long? prevEstimate=unpinnedEstimate;
        Invalidate(id);
        if(prevEstimate.HasValue)unpinnedEstimate=prevEstimate.Value+sealedData.Length+sealedSummary.Length+sealedSource.Length+(packed?.Length??0)+signature.Length;
        return id;
    }
    public void SaveRecognition(long id,string text)
    {
        if(string.IsNullOrWhiteSpace(text))return;
        var item=Get(id);
        if(item.Type!="Image")throw new InvalidOperationException("Select an image.");
        using var cmd=db.CreateCommand();
        cmd.CommandText="UPDATE clips SET summary=$data WHERE id=$id";
        cmd.Parameters.AddWithValue("$id",id);
        cmd.Parameters.AddWithValue("$data",Summary(item,text[..Math.Min(1_000_000,text.Length)]));
        cmd.ExecuteNonQuery();
        Invalidate(id);
    }
    public string RecognizedText(long id)
    {
        using var cmd=db.CreateCommand();cmd.CommandText="SELECT summary FROM clips WHERE id=$id";cmd.Parameters.AddWithValue("$id",id);
        return cmd.ExecuteScalar() is byte[] data ? OpenJson<string[]>(data)?.ElementAtOrDefault(2)??"" : "";
    }
    public record Sequence(long Head,int Revision,int Offset,long At);
    public (Clip Item,Sequence Next) Sequential(Sequence? current,long now,int seconds)
    {
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT id,copies FROM clips ORDER BY at DESC,copy_order DESC LIMIT 1";
        long head;int revision;
        using(var r=cmd.ExecuteReader())
        {
            if(!r.Read())throw new InvalidOperationException("Clipboard history is empty.");
            head=r.GetInt64(0);revision=r.GetInt32(1);
        }
        int index=current!=null && current.Head==head && current.Revision==revision &&
            now>=current.At && now-current.At<Math.Clamp(seconds,1,300)*1000L ? current.Offset : 0;
        cmd.CommandText="SELECT id FROM clips ORDER BY at DESC,copy_order DESC LIMIT 1 OFFSET $offset";
        cmd.Parameters.AddWithValue("$offset",index);
        if(cmd.ExecuteScalar() is not long id){id=head;index=0;}
        return (Get(id),new(head,revision,index+1,now));
    }
    public int UnreadableEntries{get;private set;}
    public string[] RecentSources(CancellationToken token)
    {
        CheckVersion();
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT id,source,lookup_v1,signature FROM clips WHERE source IS NOT NULL ORDER BY at DESC,copy_order DESC LIMIT 256";
        using var reader=cmd.ExecuteReader();
        var found=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result=new List<string>();
        while(reader.Read() && result.Count<16)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                string source=summaries.TryGetValue(reader.GetInt64(0),out var saved)?saved.Source:
                    TryLookup(reader,2,out var summary)?summary.Source:OpenString((byte[])reader[1]);
                if(!string.IsNullOrWhiteSpace(source) && found.Add(source))result.Add(source);
            }
            catch(Exception e)when(e is CryptographicException or InvalidCastException){ }
        }
        return result.ToArray();
    }
    public List<ClipSummary> Search(string query,CancellationToken token,int offset=0,string type="",int limit=100,bool cache=false,ClipScope? scope=null)
    {
        token.ThrowIfCancellationRequested();
        UnreadableEntries=0;
        var filter=new ClipQuery(query,type,scope);
        if(filter.Impossible || limit<=0)return [];
        CheckVersion();
        if(cache && complete)return FromMemory(filter,token,offset,limit);
        using var cmd=db.CreateCommand();
        var where=new List<string>();
        if(filter.Pinned is bool required)where.Add(required?"pinned=1":"pinned=0");
        if(filter.Since!=long.MinValue){where.Add("at>=$since");cmd.Parameters.AddWithValue("$since",filter.Since);}
        if(filter.Before!=long.MaxValue){where.Add("at<$before");cmd.Parameters.AddWithValue("$before",filter.Before);}
        cmd.CommandText="SELECT id,pinned,summary,at,source,title,COALESCE(first_at,at),copies,lookup_v1,signature FROM clips"+
            (where.Count>0?" WHERE "+string.Join(" AND ",where):"")+" ORDER BY pinned DESC,at DESC,copy_order DESC";
        using var cancel=token.Register(()=>SQLitePCL.raw.sqlite3_interrupt(db.Handle));
        List<ClipSummary> rows=[];
        List<(long,byte[])> missing=[];
        int buffered=0;
        try
        {
            using var reader=cmd.ExecuteReader();
            while(reader.Read())
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    string Decrypt(int index)=>reader.IsDBNull(index)?"":OpenString((byte[])reader[index]);
                    var id=reader.GetInt64(0);
                    var pin=reader.GetBoolean(1);
                    long at=reader.GetInt64(3),first=reader.GetInt64(6);
                    if(at is <-62135596800 or >253402300799 || first is <-62135596800 or >253402300799)
                        throw new InvalidDataException("Invalid copy date.");
                    if(!summaries.TryGetValue(id,out var summary))
                    {
                        if(!TryLookup(reader,8,out summary))
                        {
                            var data=OpenJson<string[]>((byte[])reader[2]);
                            if(data==null || data.Length<2 || data.Any(x=>x==null))throw new InvalidDataException("Missing clipboard data.");
                            summary=(data,Decrypt(4),Decrypt(5));
                            if(missing.Count<1024 && buffered<1048576 && reader[9] is byte[] {Length:32} sig &&
                               PackLookup(data,summary.Source,summary.Title,sig) is byte[] packet)
                            {
                                missing.Add((id,packet));buffered+=packet.Length;
                            }
                        }
                        if(summary.Data[0]=="Text")summary.Data[0]=Clip.FromText(summary.Data[1]).Type;
                        if(cache)Remember(id,summary);
                    }
                    var info=summary.Data;
                    if(!filter.Matches(info,summary.Source,summary.Title))continue;
                    if(offset-->0)continue;
                    rows.Add(Result(new(id,pin,at,first,reader.GetInt32(7)),summary));
                    if(rows.Count==limit)break;
                }
                catch(Exception e)when(e is CryptographicException or JsonException or InvalidDataException or InvalidCastException or OverflowException)
                {
                    // Keep the original protected item. One damaged entry must not hide the rest.
                    UnreadableEntries++;
                }
            }
        }
        catch(SqliteException) when(token.IsCancellationRequested) { throw new OperationCanceledException(token); }
        token.ThrowIfCancellationRequested();
        SaveLookup(missing);
        return rows;
    }
    public string[] CollectText(IReadOnlyList<long> ids,CancellationToken token)
    {
        var values=new List<string>(ids.Count);
        long size=0;
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT summary FROM clips WHERE id=$id";
        var keyParam=cmd.Parameters.Add("$id",SqliteType.Integer);
        foreach(long id in ids)
        {
            token.ThrowIfCancellationRequested();
            keyParam.Value=id;
            if(cmd.ExecuteScalar() is not byte[] data)throw new InvalidOperationException("One of the selected entries has expired.");
            var summary=OpenJson<string[]>(data)!;
            string text=summary[0]=="Image"?summary.ElementAtOrDefault(2)??"":summary[1];
            if(summary[0]=="Image" && string.IsNullOrWhiteSpace(text))throw new InvalidOperationException("Choose images with recognized text.");
            size+=text.Length;
            if(size>16_777_216)throw new InvalidOperationException("The combined text is too large. Try fewer selections.");
            values.Add(text);
        }
        return values.ToArray();
    }
    public void ChangeSelection(IReadOnlyList<long> ids,bool? pinned)
    {
        ClearOrder();
        using var tx=db.BeginTransaction();
        using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText=pinned==null?"DELETE FROM clips WHERE id=$id":"UPDATE clips SET pinned=$pin WHERE id=$id";
        if(pinned.HasValue)cmd.Parameters.AddWithValue("$pin",pinned.Value);
        var keyParam=cmd.Parameters.Add("$id",SqliteType.Integer);
        foreach(var id in ids.Distinct())
        {
            keyParam.Value=id;
            if(cmd.ExecuteNonQuery()!=1)throw new InvalidOperationException("The selection changed. No changes were made.");
            if(pinned==null)Invalidate(id);
        }
        tx.Commit();
    }
    public Clip Get(long id)
    {
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT payload FROM clips WHERE id=$id";
        cmd.Parameters.AddWithValue("$id",id);
        if (cmd.ExecuteScalar() is not byte[] blob) throw new InvalidOperationException("Clip no longer available.");
        return OpenJson<Clip>(blob)!;
    }
    public void Rename(long id,string title)
    {
        if(title.Length>120 || title.Any(char.IsControl))throw new FormatException("Use a name of up to 120 characters.");
        using var cmd=db.CreateCommand();
        cmd.CommandText="UPDATE clips SET title=$title WHERE id=$id";
        Invalidate(id);
        cmd.Parameters.AddWithValue("$title",Seal(Encoding.UTF8.GetBytes(title.Trim())));
        cmd.Parameters.AddWithValue("$id",id);
        cmd.ExecuteNonQuery();
    }
    public void Edit(long id,string text)
    {
        if(string.IsNullOrWhiteSpace(text))throw new FormatException("An entry needs text.");
        Invalidate(id);
        var content=Clip.FromText(text);
        var bytes=JsonSerializer.SerializeToUtf8Bytes(content);
        try
        {
            using var cmd=db.CreateCommand();
            cmd.CommandText="UPDATE clips SET signature=$key,payload=$data,summary=$summary WHERE id=$id";
            cmd.Parameters.AddWithValue("$id",id);
            cmd.Parameters.AddWithValue("$key",HMACSHA256.HashData(key,bytes));
            cmd.Parameters.AddWithValue("$data",Seal(bytes));
            cmd.Parameters.AddWithValue("$summary",Summary(content));
            cmd.ExecuteNonQuery();
        }
        catch(SqliteException e) when(e.SqliteErrorCode==19){throw new InvalidOperationException("That entry already exists.");}
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
    public void Touch(long id,long now)
    {
        ClearOrder();
        using var cmd=db.CreateCommand();
        cmd.CommandText="UPDATE clips SET at=$at,copies=copies+1 WHERE id=$id";
        cmd.Parameters.AddWithValue("$id",id);
        cmd.Parameters.AddWithValue("$at",now);
        cmd.ExecuteNonQuery();
    }
    public void DeleteRecent(long since)
    {
        if(Run("DELETE FROM clips WHERE pinned=0 AND at >= $id",since)>0)ForgetPreviews();
    }
    public void Pin(long id) => Run("UPDATE clips SET pinned=1-pinned WHERE id=$id",id);
    public void Delete(long id) {Invalidate(id);Run("DELETE FROM clips WHERE id=$id",id);}
    public void Clear(bool includePins)
    {
        ForgetPreviews();
        Run("DELETE FROM clips"+(includePins ? "" : " WHERE pinned=0"));
        Run("VACUUM");
        Run("PRAGMA wal_checkpoint(TRUNCATE)");
    }
    public void Retain(int days,long bytes,long now)
    {
        if(days>0 && Run("DELETE FROM clips WHERE pinned=0 AND at<$id",now-days*86400L)>0){ForgetPreviews();unpinnedEstimate=null;}
        if (bytes<=0) return;
        if(unpinnedEstimate==null)
        {
            using var sum=db.CreateCommand();
            sum.CommandText=$"SELECT COALESCE(SUM({StoredSize}),0) FROM clips WHERE pinned=0";
            unpinnedEstimate=(long)sum.ExecuteScalar()!;
        }
        if(unpinnedEstimate<=bytes)return;
        if(Run($"""
            DELETE FROM clips WHERE id IN (SELECT id FROM (
                SELECT id,SUM({StoredSize}) OVER (ORDER BY at DESC,copy_order DESC) AS used FROM clips WHERE pinned=0
            ) WHERE used>$id)
            """,bytes)>0)ForgetPreviews();
        unpinnedEstimate=null;
    }
    int Run(string sql,long? id=null)
    {
        ClearOrder();
        unpinnedEstimate=null;
        using var cmd=db.CreateCommand();
        cmd.CommandText=sql;
        if(id.HasValue) cmd.Parameters.AddWithValue("$id",id.Value);
        return cmd.ExecuteNonQuery();
    }
    public void Dispose()
    {
        ForgetPreviews();
        lookup?.Dispose();
        CryptographicOperations.ZeroMemory(key);
        db.Dispose();
    }
}

public sealed record Snippet(string Id,string Name,string Alias,string Folder,string Tags,string Body)
{
    public Entry ToEntry() => new("snippet:"+Id,Kind.Snippet,Name,Id,$"{Folder} {Tags} {Alias}".Trim());
    public static Snippet[] Load(string root)
    {
        string file=Path.Combine(root,"snippets.dat");
        return PrivateStore.Read<Snippet[]>(file) ?? [];
    }
    public static void Save(string root,Snippet[] snippets)
    {
        PrivateStore.Write(Path.Combine(root,"snippets.dat"),snippets);
    }
    public (string Text,int Left) Expand(DateTime now,string clipboard,IReadOnlyDictionary<string,string> prompts)
    {
        var text=new StringBuilder();
        int cursor=-1;
        for (int i=0;i<Body.Length;)
        {
            int start=Body.IndexOf('{',i);
            int end=start<0 ? -1 : Body.IndexOf('}',start);
            if (end<0) { text.Append(Body.AsSpan(i)); break; }
            text.Append(Body.AsSpan(i,start-i));
            string key=Body[(start+1)..end];
            if (key=="cursor") cursor=text.Length;
            else text.Append(key switch
            {
                "date" => now.ToString("yyyy-MM-dd"), "time" => now.ToString("HH:mm"),"clipboard"=>clipboard,
                _ when key.StartsWith("ask:") && prompts.TryGetValue(key[4..],out var result) => result,
                _ => Body[start..(end+1)]
            });
            if (text.Length>2_000_000) throw new InvalidOperationException("Snippet expansion too large.");
            i=end+1;
        }
        var value=text.ToString();
        return (value,cursor<0?0:System.Globalization.StringInfo.ParseCombiningCharacters(value[cursor..].ReplaceLineEndings("\n")).Length);
    }
}
