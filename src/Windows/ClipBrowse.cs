using System.Diagnostics;
using Microsoft.Data.Sqlite;

namespace Lumen.Windows;

public sealed partial class Vault
{
    const int MaxSummaries=16384, MaxChars=2_000_000;
    readonly record struct IndexRow(long Id,bool Pinned,long At,long First,int Copies);
    List<IndexRow>? prepared;
    bool complete;
    long version,cursor;
    void ClearOrder()
    {
        prepared=null;
        complete=false;
        cursor=0;
    }
    void CheckVersion()
    {
        using var cmd=db.CreateCommand();
        cmd.CommandText="PRAGMA data_version";
        long current=(long)cmd.ExecuteScalar()!;
        if(version!=current && version!=0)ForgetPreviews();
        version=current;
    }
    bool Remember(long id,(string[] Data,string Source,string Title) summary)
    {
        int size=summary.Data.Sum(x=>x.Length)+summary.Source.Length+summary.Title.Length;
        if(summaries.Count>=MaxSummaries || cachedChars+size>MaxChars)return false;
        cachedChars+=size;
        summaries[id]=summary;
        return true;
    }
    static bool InRange(long time)=>time is >=-62135596800 and <=253402300799;

    // Yield to capture, preview and paste between small chunks. Stop at the first
    // uncached large entry. Searching always has the full database path available.
    public bool PrepareSearch(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        CheckVersion();
        if(complete)return false;
        long start=Stopwatch.GetTimestamp();
        prepared??=new();
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT id,pinned,at,COALESCE(first_at,at),copies,copy_order,lookup_v1,signature FROM clips "+
            (prepared.Count==0?"":"WHERE (pinned,at,copy_order)<($pin,$at,$seq) ")+
            "ORDER BY pinned DESC,at DESC,copy_order DESC LIMIT 128";
        if(prepared.Count>0)
        {
            var last=prepared[^1];
            cmd.Parameters.AddWithValue("$pin",last.Pinned?1:0);
            cmd.Parameters.AddWithValue("$at",last.At);
            cmd.Parameters.AddWithValue("$seq",cursor);
        }
        using var reader=cmd.ExecuteReader();
        int read=0;
        while(reader.Read())
        {
            token.ThrowIfCancellationRequested();
            var row=new IndexRow(reader.GetInt64(0),reader.GetBoolean(1),reader.GetInt64(2),reader.GetInt64(3),reader.GetInt32(4));
            if(!InRange(row.At) || !InRange(row.First)){ClearOrder();return false;}
            if(!summaries.ContainsKey(row.Id))
            {
                if(!TryLookup(reader,6,out var summary)){ClearOrder();return false;}
                if(summary.Data[0]=="Text")summary.Data[0]=Clip.FromText(summary.Data[1]).Type;
                if(!Remember(row.Id,summary)){ClearOrder();return false;}
            }
            prepared.Add(row);cursor=reader.GetInt64(5);read++;
            if((read&7)==0 && Stopwatch.GetElapsedTime(start).TotalMilliseconds>=4)return true;
        }
        if(read==128)return true;
        complete=true;
        return false;
    }
    static ClipSummary Result(IndexRow row,(string[] Data,string Source,string Title) item)
    {
        var info=item.Data;
        int length=Math.Min(320,info[1].Length);
        if(length>0 && length<info[1].Length && char.IsHighSurrogate(info[1][length-1]))length--;
        return new(row.Id,row.Pinned,info[0],info[1][..length],row.At,item.Source,item.Title,row.First,row.Copies,
            info.ElementAtOrDefault(3)=="rich",info.Length>2 && info[2].Length>0);
    }
    List<ClipSummary> FromMemory(ClipQuery filter,CancellationToken token,int offset,int limit)
    {
        List<ClipSummary> rows=[];
        foreach(var row in prepared!)
        {
            token.ThrowIfCancellationRequested();
            if(filter.Pinned is bool pin && pin!=row.Pinned || row.At<filter.Since || row.At>=filter.Before)continue;
            var item=summaries[row.Id];
            if(!filter.Matches(item.Data,item.Source,item.Title) || offset-->0)continue;
            rows.Add(Result(row,item));
            if(rows.Count==limit)break;
        }
        return rows;
    }
}
