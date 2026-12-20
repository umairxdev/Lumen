using System.Globalization;
using System.Text;

namespace Lumen.Windows;

public enum CopyPeriod {Any,Today,Yesterday,Week,Month,Quarter}
public sealed record ClipScope(string Source="",CopyPeriod Period=CopyPeriod.Any)
{
    public bool Active=>Source!="" || Period!=CopyPeriod.Any;
}

internal sealed class ClipQuery
{
    readonly List<string> terms=[];
    readonly List<string> kinds=[];
    readonly List<string> sources=[];
    readonly string exactSource;
    readonly bool recognized,rich;
    internal long Since{get;private set;}=long.MinValue;
    internal long Before{get;private set;}=long.MaxValue;
    internal bool? Pinned{get;}
    internal bool Impossible{get;}
    internal bool HasTerms=>terms.Count>0;
    static bool Has(string text,string part)=>text.Contains(part,StringComparison.OrdinalIgnoreCase);
    static string Kind(string name)=>name.ToLowerInvariant() switch
    {
        "images" or "image"=>"Image","links" or "link"=>"Link","emails" or "email"=>"Email",
        "colors" or "color" or "colours" or "colour"=>"Color","files" or "file"=>"Files","text"=>"Text",_=>name
    };
    static IEnumerable<string> Terms(string input)
    {
        bool quoted=false;
        var part=new StringBuilder();
        for(int i=0;i<input.Length;i++)
        {
            char c=input[i];
            if(c=='"' && (quoted || input.IndexOf('"',i+1)>=0))quoted=!quoted;
            else if(!quoted && char.IsWhiteSpace(c))
            {
                if(part.Length>0){yield return part.ToString();part.Clear();}
            }
            else part.Append(c);
        }
        if(part.Length>0)yield return part.ToString();
    }
    static bool Day(string text,DateTime today,out DateTime date)
    {
        if(text.Equals("today",StringComparison.OrdinalIgnoreCase)){date=today;return true;}
        if(text.Equals("yesterday",StringComparison.OrdinalIgnoreCase)){date=today.AddDays(-1);return true;}
        return DateTime.TryParseExact(text,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date) &&
            date.Year is >1 and <9999;
    }
    void Bound(DateTime? start,DateTime? end)
    {
        // Recompute local midnight separately for each end, including DST changes.
        if(start is DateTime a)Since=Math.Max(Since,new DateTimeOffset(a).ToUnixTimeSeconds());
        if(end is DateTime b)Before=Math.Min(Before,new DateTimeOffset(b).ToUnixTimeSeconds());
    }
    public ClipQuery(string input,string type,ClipScope? scope)
    {
        var today=DateTime.Today;
        exactSource=scope?.Source??"";
        if(scope!=null)
        {
            switch(scope.Period)
            {
                case CopyPeriod.Today:Bound(today,today.AddDays(1));break;
                case CopyPeriod.Yesterday:Bound(today.AddDays(-1),today);break;
                case CopyPeriod.Week:Bound(today.AddDays(-6),today.AddDays(1));break;
                case CopyPeriod.Month:Bound(today.AddDays(-29),today.AddDays(1));break;
                case CopyPeriod.Quarter:Bound(today.AddDays(-89),today.AddDays(1));break;
            }
        }
        if(type=="Pinned")Pinned=true;
        else if(type!="")kinds.Add(Kind(type));
        foreach(string word in Terms(input))
        {
            var colon=word.IndexOf(':');
            if(colon<=0 || colon==word.Length-1){terms.Add(word);continue;}
            string prefix=word[..colon].ToLowerInvariant(), value=word[(colon+1)..];
            if(prefix=="from"){sources.Add(value);continue;}
            if(prefix=="type"){kinds.Add(Kind(value));continue;}
            if(prefix=="is")
            {
                switch(value.ToLowerInvariant())
                {
                    case "pinned":if(Pinned==false)Impossible=true;Pinned=true;continue;
                    case "unpinned":if(Pinned==true)Impossible=true;Pinned=false;continue;
                    case "rich":rich=true;continue;
                    case "ocr":recognized=true;continue;
                }
            }
            if(prefix is "on" or "since" or "before" && Day(value,today,out var day))
            {
                Bound(prefix=="before"?null:day,prefix=="since"?null:prefix=="before"?day:day.AddDays(1));continue;
            }
            terms.Add(word);
        }
        if(Before<=Since)Impossible=true;
    }
    public bool Matches(string[] data,string source,string title)
    {
        if(exactSource!="" && !exactSource.Equals(source,StringComparison.OrdinalIgnoreCase))return false;
        foreach(var part in sources)if(!Has(source,part))return false;
        string type=data[0];
        foreach(var kind in kinds)if(!Has(type,kind))return false;
        string ocr=data.Length>2?data[2]:"";
        if(recognized && ocr=="" || rich && data.ElementAtOrDefault(3)!="rich")return false;
        foreach(var term in terms)
            if(!Has(title,term) && !Has(source,term) && !Has(type,term) && !Has(data[1],term) && !Has(ocr,term))return false;
        return true;
    }
}
