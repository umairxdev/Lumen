using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Lumen.Windows;

// A disposable speed-up for small previews. The DPAPI-protected originals remain
// authoritative and readable by older builds. No plaintext or search tokens reach SQLite.
public sealed partial class Vault
{
    const int LookupBytes=16*1024;
    AesGcm? lookup;
    void PrepareLookup()
    {
        using var sql=db.CreateCommand();
        sql.CommandText="SELECT COUNT(*) FROM pragma_table_info('clips') WHERE name='lookup_v1'";
        if((long)sql.ExecuteScalar()! == 0)
        {
            sql.CommandText="""
                BEGIN IMMEDIATE;
                ALTER TABLE clips ADD COLUMN lookup_v1 BLOB;
                CREATE TRIGGER invalidateLookup AFTER UPDATE OF signature,summary,source,title ON clips
                WHEN OLD.lookup_v1 IS NOT NULL BEGIN
                    UPDATE clips SET lookup_v1=NULL WHERE id=NEW.id;
                END;
                COMMIT;
                """;
            sql.ExecuteNonQuery();
        }
        sql.CommandText="SELECT data FROM secret WHERE id=2";
        byte[]? previewKey=null;
        if(sql.ExecuteScalar() is byte[] wrapped)
        {
            try {previewKey=Open(wrapped);}
            catch(CryptographicException) { /* Discard only the rebuildable cache below. */ }
        }
        if(previewKey is not {Length:32})
        {
            if(previewKey!=null)CryptographicOperations.ZeroMemory(previewKey);
            previewKey=RandomNumberGenerator.GetBytes(32);
            using var tx=db.BeginTransaction();
            sql.Transaction=tx;
            sql.CommandText="UPDATE clips SET lookup_v1=NULL WHERE lookup_v1 IS NOT NULL; INSERT OR REPLACE INTO secret(id,data) VALUES(2,$data)";
            sql.Parameters.AddWithValue("$data",Seal(previewKey));
            sql.ExecuteNonQuery();
            tx.Commit();
        }
        try{lookup=new AesGcm(previewKey,16);}
        finally{CryptographicOperations.ZeroMemory(previewKey);}
    }

    byte[]? PackLookup(string[] data,string source,string name,byte[] signature)
    {
        if(lookup==null || data.Sum(x=>x.Length)+source.Length+name.Length>LookupBytes)return null;
        byte[] plain=JsonSerializer.SerializeToUtf8Bytes(new[]{data[0],data[1],data.ElementAtOrDefault(2)??"",data.ElementAtOrDefault(3)??"",source,name});
        try
        {
            if(plain.Length>LookupBytes)return null;
            var packet=new byte[28+plain.Length];
            RandomNumberGenerator.Fill(packet.AsSpan(0,12));
            lookup.Encrypt(packet.AsSpan(0,12),plain,packet.AsSpan(28),packet.AsSpan(12,16),signature);
            return packet;
        }
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
    bool TryLookup(SqliteDataReader reader,int index,out (string[] Data,string Source,string Title) summary)
    {
        summary=default;
        if(lookup==null || reader.IsDBNull(index) || reader[index] is not byte[] packet || packet.Length is <=28 or >LookupBytes+28 ||
            reader[index+1] is not byte[] {Length:32} signature)return false;
        var plain=new byte[packet.Length-28];
        try
        {
            lookup.Decrypt(packet.AsSpan(0,12),packet.AsSpan(28),packet.AsSpan(12,16),plain,signature);
            var data=JsonSerializer.Deserialize<string[]>(plain);
            if(data is not {Length:6} || data.Any(x=>x==null))return false;
            summary=(data[..4],data[4],data[5]);
            return true;
        }
        catch(Exception e)when(e is CryptographicException or JsonException){return false;}
        finally{CryptographicOperations.ZeroMemory(plain);}
    }
    void SaveLookup(List<(long Id,byte[] Packet)> entries)
    {
        if(entries.Count==0)return;
        // The same serial worker owns all writes. Failures here must never prevent browsing.
        try
        {
            using var tx=db.BeginTransaction();
            using var cmd=db.CreateCommand();
            cmd.Transaction=tx;
            cmd.CommandText="UPDATE clips SET lookup_v1=$packet WHERE id=$id";
            var id=cmd.Parameters.Add("$id",SqliteType.Integer);
            var data=cmd.Parameters.Add("$packet",SqliteType.Blob);
            cmd.Prepare();
            foreach(var item in entries){id.Value=item.Id;data.Value=item.Packet;cmd.ExecuteNonQuery();}
            tx.Commit();
        }
        catch(SqliteException){ }
    }
}
