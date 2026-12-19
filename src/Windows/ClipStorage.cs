using Microsoft.Data.Sqlite;

namespace Lumen.Windows;

public sealed record ClipUsage(int Count,long Bytes,int Pinned,long PinnedBytes)
{
    public int Regular=>Count-Pinned;
    public long RegularBytes=>Bytes-PinnedBytes;
    public static ClipUsage Empty=>new(0,0,0,0);
}

public sealed partial class Vault
{
    const string StoredSize="length(payload)+length(summary)+COALESCE(length(lookup_v1),0)+COALESCE(length(title),0)+COALESCE(length(source),0)";
    public sealed class Removal
    {
        internal readonly Vault Owner;
        internal readonly long Changes,Version,Since;
        internal readonly bool Pins;
        public ClipUsage Items {get;}
        internal Removal(Vault owner,long changes,long version,long since,bool pins,ClipUsage items)
        { Owner=owner;Changes=changes;Version=version;Since=since;Pins=pins;Items=items; }
    }

    const string Selection=" FROM clips WHERE at >= $since AND ($all=1 OR pinned=0)";
    SqliteCommand ForRange(string sql,long since,bool includePins,SqliteTransaction? tx=null)
    {
        var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText=sql+Selection;
        cmd.Parameters.AddWithValue("$since",since);
        cmd.Parameters.AddWithValue("$all",includePins?1:0);
        return cmd;
    }
    public ClipUsage Usage(long since=long.MinValue,bool includePins=true)
    {
        using var cmd=ForRange("SELECT COUNT(*),COALESCE(SUM("+StoredSize+"),0),COUNT(*) FILTER (WHERE pinned=1),"+
            "COALESCE(SUM("+StoredSize+") FILTER (WHERE pinned=1),0)",since,includePins);
        using var rows=cmd.ExecuteReader();rows.Read();
        return new(rows.GetInt32(0),rows.GetInt64(1),rows.GetInt32(2),rows.GetInt64(3));
    }
    (long Changes,long Version) Revision(SqliteTransaction? tx=null)
    {
        using var cmd=db.CreateCommand();cmd.Transaction=tx;
        cmd.CommandText="SELECT total_changes(),data_version FROM pragma_data_version";
        using var row=cmd.ExecuteReader();row.Read();return (row.GetInt64(0),row.GetInt64(1));
    }
    public Removal PreviewRemoval(long since,bool includePins)
    {
        var revision=Revision();
        return new(this,revision.Changes,revision.Version,since,includePins,Usage(since,includePins));
    }
    public bool RemoveReviewed(Removal review)
    {
        if(review.Owner!=this || review.Items.Count==0)return false;
        using var tx=db.BeginTransaction();
        if(Revision(tx)!=(review.Changes,review.Version))return false;
        using var cmd=ForRange("DELETE",review.Since,review.Pins,tx);
        if(cmd.ExecuteNonQuery()!=review.Items.Count)return false;
        tx.Commit();
        ForgetPreviews();
        if(review.Since==long.MinValue)
        {
            try{Run("VACUUM");Run("PRAGMA wal_checkpoint(TRUNCATE)");}
            catch(SqliteException){ /* Deletion committed. Space can be reused in the database. */ }
        }
        return true;
    }
}
