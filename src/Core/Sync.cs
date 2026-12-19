using System.Security.Cryptography;
using System.Text;

namespace Lumen.Core;

public sealed record ExchangeChange(string Action,ExchangeItem Item,ExchangeItem? Previous);
public sealed record ExchangePlan(ExchangeDocument Result,ExchangeChange[] Changes,ExchangeItem[] Conflicts)
{
    public ExchangeDocument Active()=>new(1,"backup","",Result.Items.Where(x=>x.Value.HasValue).Select(x=>x with{Clock=null}).ToArray());
}

/// <summary>
/// Each profile owns a single file per folder. Versions are causal per item, independent of wall clocks.
/// Tombstones continue to participate in merges even after both profiles have deleted an item.
/// </summary>
public static class Sync
{
    static bool Later(Dictionary<string,long> a,Dictionary<string,long> b)
    {
        if(b.Count>a.Count)return false;
        bool greater=a.Count>b.Count;
        foreach(var (key,version) in b)
        {
            long local=a.GetValueOrDefault(key);
            if(local<version)return false;
            if(local>version)greater=true;
        }
        return greater;
    }

    public static ExchangeDocument Observe(ExchangeDocument current,ExchangeDocument previous)
    {
        current.Validate();previous.Validate();
        if(current.Purpose!="backup" || previous.Purpose!="sync")throw new ArgumentException("Invalid sync input.");
        var items=current.Items.ToDictionary(x=>x.Key);
        var known=previous.Items.ToDictionary(x=>x.Key);
        var result=new List<ExchangeItem>();
        foreach(var key in items.Keys.Union(known.Keys).Order(StringComparer.Ordinal))
        {
            items.TryGetValue(key,out var now);
            known.TryGetValue(key,out var old);
            var version=old?.Clock==null?new Dictionary<string,long>():new(old.Clock);
            if(old==null || (now?.Digest??"-")!=old.Digest)
                version[previous.Source]=checked(version.GetValueOrDefault(previous.Source)+1);
            var value=now??old! with{Value=null};
            result.Add(value with{Clock=version});
        }
        return previous with{Items=[..result]};
    }
    public static string ConflictId(ExchangeItem item)
    {
        byte[] hash=SHA256.HashData(Encoding.UTF8.GetBytes(item.Key+"\n"+item.Digest));
        return Convert.ToHexString(hash.AsSpan(0,16)).ToLowerInvariant();
    }

    public static ExchangePlan Merge(ExchangeDocument local,IEnumerable<ExchangeDocument> peers,Func<ExchangeItem,ExchangeItem?> copy)
    {
        var documents=peers.Prepend(local).ToArray();
        foreach(var doc in documents)
        {
            doc.Validate();
            if(doc.Purpose!="sync")throw new FormatException("Expected a sync snapshot.");
        }
        var conflicts=new List<ExchangeItem>();
        var copies=new List<ExchangeItem>();
        var result=new Dictionary<string,ExchangeItem>();
        foreach(var group in documents.SelectMany(d=>d.Items).GroupBy(x=>x.Key))
        {
            var records=group.ToArray();
            var latest=records.Where(x=>!records.Any(y=>Later(y.Clock!,x.Clock!))).ToArray();
            var versions=latest.SelectMany(x=>x.Clock!).GroupBy(x=>x.Key).OrderBy(g=>g.Key,StringComparer.Ordinal)
                .ToDictionary(x=>x.Key,x=>x.Max(k=>k.Value));
            var distinct=latest.DistinctBy(x=>x.Digest).OrderBy(x=>x.Value==null).ThenBy(x=>x.Digest,StringComparer.Ordinal).ToArray();
            // An edit concurrent with deletion remains visible. Resolve competing edits identically on every peer.
            result.Add(group.Key,distinct[0] with{Clock=versions});
            foreach(var other in distinct.Skip(1))
            {
                conflicts.Add(other with{Clock=null});
                if(other.Value!=null && copy(other) is ExchangeItem extra)copies.Add(extra with{Clock=versions});
            }
        }
        foreach(var extra in copies)result.TryAdd(extra.Key,extra);
        var snapshot=local with{Items=result.Values.OrderBy(x=>x.Key,StringComparer.Ordinal).ToArray()};
        snapshot.Validate();
        return Diff(local,snapshot,[..conflicts]);
    }

    public static ExchangePlan Import(ExchangeDocument local,ExchangeDocument incoming,Func<ExchangeItem,ExchangeItem?> copy)
    {
        local.Validate();incoming.Validate();
        if(local.Purpose!="backup" || incoming.Purpose=="sync")throw new FormatException("Choose a backup or community pack.");
        var result=local.Items.ToDictionary(x=>x.Key);
        var conflicts=new List<ExchangeItem>();
        var supplied=incoming.Items.Select(x=>x.Key).ToHashSet();
        foreach(var item in incoming.Items)
        {
            if(result.TryGetValue(item.Key,out var old) && old.Digest!=item.Digest)
            {
                conflicts.Add(old);
                if(copy(old) is ExchangeItem extra && !supplied.Contains(extra.Key))result.TryAdd(extra.Key,extra);
            }
            result[item.Key]=item;
        }
        return Diff(local,local with{Items=result.Values.OrderBy(x=>x.Key,StringComparer.Ordinal).ToArray()},[..conflicts]);
    }
    public static ExchangePlan Diff(ExchangeDocument local,ExchangeDocument next,ExchangeItem[] conflicts)
    {
        var old=local.Items.Where(x=>x.Value.HasValue).ToDictionary(x=>x.Key);
        var changes=new List<ExchangeChange>();
        foreach(var entry in next.Items)
        {
            old.Remove(entry.Key,out var previous);
            if((previous?.Digest??"-")==entry.Digest)continue;
            changes.Add(new(entry.Value==null?"Remove":previous==null?"Add":"Update",entry,previous));
        }
        foreach(var entry in old.Values)changes.Add(new("Remove",entry with{Value=null},entry));
        return new(next,[..changes],[..conflicts]);
    }
}
