using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Lumen.Core;

public sealed record Appointment(string Id,string Title,DateTimeOffset Start,string Zone,string Repeat="None",int Early=0,string Type="Event",bool Done=false)
{
    public int Duration {get;init;}=30;
    public string Location {get;init;}="";
    public string Link {get;init;}="";
    public string Details {get;init;}="";
    public DateTimeOffset? Origin {get;init;}
    public double? PausedSeconds {get;init;}
    public double LengthSeconds {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public DateTimeOffset Due => PausedSeconds.HasValue?DateTimeOffset.MaxValue:Start.AddMinutes(-Early);
    [System.Text.Json.Serialization.JsonIgnore]
    public string Display => $"{Start.LocalDateTime:ddd d MMM · HH:mm}    {Title}   {(Repeat=="None"?"":Repeat)}";
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Scheduled=>Type is "Event" or "remind";
    public Appointment Pause(DateTimeOffset now)=>Scheduled || Done || PausedSeconds!=null?this:
        this with{PausedSeconds=Math.Max(.01,(Start-now).TotalSeconds)};
    public Appointment Resume(DateTimeOffset now)=>PausedSeconds is double seconds?this with{Start=now.AddSeconds(seconds),PausedSeconds=null}:this;
    public Appointment Advance(DateTimeOffset now)
    {
        if (Due>now || Done) return this;
        if (Repeat=="None") return this with { Done=true };
        var next=Instances(now.AddMinutes(Early),DateTimeOffset.MaxValue).FirstOrDefault(x=>x.Due>now);
        return next??this with{Done=true};
    }
    // Expand from the original local time. A DST gap or a short month cannot shift later occurrences.
    public IEnumerable<Appointment> Instances(DateTimeOffset from,DateTimeOffset until)
    {
        if(Repeat=="None")
        {
            if(Start>=from && Start<until)yield return this;
            yield break;
        }
        var zone=TimeZoneInfo.FindSystemTimeZoneById(Zone);
        DateTimeOffset origin=Origin??Start;
        var first=TimeZoneInfo.ConvertTime(origin,zone).DateTime;
        var today=TimeZoneInfo.ConvertTime(from,zone).Date;
        int months=(today.Year-first.Year)*12+today.Month-first.Month;
        int interval=Repeat switch{"Daily"=>1,"Weekly"=>7,"Monthly"=>0,_=>throw new FormatException("Unsupported recurrence.")};
        int step=Math.Max(0,(interval==0?months:(today-first.Date).Days/interval)-1);
        while(true)
        {
            DateTime local;
            try{local=interval==0?first.AddMonths(step):first.AddDays((double)step*interval);}
            catch(ArgumentOutOfRangeException){yield break;}
            step++;
            if(interval==0 && local.Day!=first.Day || zone.IsInvalidTime(local))continue;
            var time=step==1?origin:new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local,zone));
            if(time>=until)yield break;
            if(time>=from)yield return this with{Origin=origin,Start=time};
        }
    }
}

public static partial class Agenda
{
    [GeneratedRegex(@"^(timer|focus|remind|pomodoro)\s+(\d{1,6})\s*(s|seconds?|m|min|minutes?|h|hours?|d|days?)(?:\s+(.+))?$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking)]
    private static partial Regex CommandPattern();
    public static Appointment? Parse(string text,DateTimeOffset now)
    {
        var m=CommandPattern().Match(text);
        if(!m.Success) return null;
        string type=m.Groups[1].Value.ToLowerInvariant();
        int n=int.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture);
        if(n==0) return null;
        var time=m.Groups[3].Value.ToLowerInvariant()[0] switch
        {
            's'=>TimeSpan.FromSeconds(n),'h'=>TimeSpan.FromHours(n),'d'=>TimeSpan.FromDays(n),_=>TimeSpan.FromMinutes(n)
        };
        if(time.TotalDays>3650) return null;
        var title=m.Groups[4].Value;
        if(title=="") title=type switch {"remind"=>"Reminder","focus"=>"Focus","pomodoro"=>"Pomodoro",_=>"Timer"};
        return new(Guid.NewGuid().ToString("N"),title,now+time,TimeZoneInfo.Local.Id,Type:type){LengthSeconds=time.TotalSeconds};
    }
    static string Stamp(DateTimeOffset t)=>t.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'",CultureInfo.InvariantCulture);
    static string Escape(string text)=>text.Replace("\\","\\\\").ReplaceLineEndings("\\n").Replace(",","\\,").Replace(";","\\;");
    static string Unescape(string value)
    {
        var text=new StringBuilder();
        for(int i=0;i<value.Length;i++)
        {
            if(value[i]!='\\' || i+1==value.Length){text.Append(value[i]);continue;}
            text.Append(value[++i] switch{'n' or 'N'=>"\r\n",_=>value[i].ToString()});
        }
        return text.ToString();
    }
    static string Fold(string line)
    {
        if(line.Length<=18)return line;
        int size=0;
        var output=new StringBuilder();
        foreach(var scalar in line.EnumerateRunes())
        {
            if(size+scalar.Utf8SequenceLength>75){output.Append("\r\n ");size=1;}
            output.Append(scalar.ToString());size+=scalar.Utf8SequenceLength;
        }
        return output.ToString();
    }
    public static bool WebAddress(string target)=>!string.IsNullOrWhiteSpace(target) && target.Length<=2048 &&
        !target.Any(char.IsControl) && Uri.TryCreate(target,UriKind.Absolute,out var uri) && uri.Scheme is "http" or "https" &&
        uri.Host!="" && uri.UserInfo=="";
    public static string Export(IEnumerable<Appointment> items)
    {
        List<string> lines=["BEGIN:VCALENDAR","VERSION:2.0","PRODID:-//"+Brand.Name+"//Local calendar//EN"];
        foreach(var a in items.Where(x=>x.Scheduled))
        {
            DateTimeOffset start=a.Origin??a.Start;
            lines.AddRange(["BEGIN:VEVENT","UID:"+Escape(a.Id),"DTSTAMP:"+Stamp(DateTimeOffset.UtcNow),"DTSTART:"+Stamp(start),
                "DTEND:"+Stamp(start.AddMinutes(Math.Clamp(a.Duration,1,10080))),"SUMMARY:"+Escape(a.Title),
                "X-LUMEN-TZID:"+Escape(a.Zone)]);
            if(a.Location!="")lines.Add("LOCATION:"+Escape(a.Location));
            if(a.Details!="")lines.Add("DESCRIPTION:"+Escape(a.Details));
            if(WebAddress(a.Link))lines.Add("URL:"+a.Link);
            if(a.Repeat is "Daily" or "Weekly" or "Monthly")lines.Add("RRULE:FREQ="+a.Repeat.ToUpperInvariant());
            if(a.Early>0)lines.AddRange(["BEGIN:VALARM","ACTION:DISPLAY","DESCRIPTION:Reminder","TRIGGER:-PT"+a.Early+"M","END:VALARM"]);
            lines.Add("END:VEVENT");
        }
        lines.Add("END:VCALENDAR");
        return string.Join("\r\n",lines.Select(Fold))+"\r\n";
    }
    static (DateTimeOffset Start,string Zone) ParseDate(string date)
    {
        int separator=date.IndexOf(':');
        if(separator<0)throw new FormatException("Missing event date.");
        string value=date[(separator+1)..];
        string? tzid=date[..separator].Split(';').FirstOrDefault(x=>x.StartsWith("TZID=",StringComparison.OrdinalIgnoreCase))?[5..].Trim('"');
        var zone=value.EndsWith('Z')?TimeZoneInfo.Utc:tzid!=null?TimeZoneInfo.FindSystemTimeZoneById(tzid):TimeZoneInfo.Local;
        var local=DateTime.ParseExact(value.TrimEnd('Z'),["yyyyMMdd'T'HHmmss","yyyyMMdd"],CultureInfo.InvariantCulture);
        if(local.Year is <2 or >9998 || zone.IsInvalidTime(local))throw new FormatException("Unsupported calendar date.");
        return (new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local,zone)),zone.Id);
    }
    public static Appointment[] Import(string data)
    {
        if(data.Length>4_000_000 || !data.Contains("BEGIN:VCALENDAR") || !data.Contains("END:VCALENDAR"))throw new FormatException("Expected an iCalendar file.");
        var result=new List<Appointment>();
        foreach(var block in data.ReplaceLineEndings("\n").Replace("\n ","").Replace("\n\t","").Split("BEGIN:VEVENT").Skip(1))
        {
            if(!block.Contains("END:VEVENT"))throw new FormatException("Incomplete event.");
            var all=block.Split("END:VEVENT")[0].Split('\n');
            var lines=all.TakeWhile(l=>!l.Equals("BEGIN:VALARM",StringComparison.OrdinalIgnoreCase)).ToArray();
            string? Field(string prefix)=>lines.FirstOrDefault(l=>l.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))?[prefix.Length..];
            string Clean(string? value)=>Unescape(value??"").ReplaceLineEndings(" ").Trim();
            string summary=Clean(Field("SUMMARY:")??"Event");
            string id=Clean(Field("UID:")??Guid.NewGuid().ToString("N"));
            if(summary.Length is <1 or >512 || id.Length is <1 or >2048 || id.Any(char.IsControl))throw new FormatException("Unsupported event name or identifier.");
            var date=lines.FirstOrDefault(l=>l.StartsWith("DTSTART",StringComparison.OrdinalIgnoreCase))??throw new FormatException("Expected a start time.");
            var (start,zone)=ParseDate(date);
            string? end=lines.FirstOrDefault(l=>l.StartsWith("DTEND",StringComparison.OrdinalIgnoreCase));
            double duration=end==null?30:(ParseDate(end).Start-start).TotalMinutes;
            if(duration is <=0 or >10080)throw new FormatException("An event must end within seven days of its start.");
            if(Field("X-LUMEN-TZID:") is string tz)zone=TimeZoneInfo.FindSystemTimeZoneById(Clean(tz)).Id;
            var rule=Field("RRULE:")?.ToUpperInvariant() switch
            {
                null=>"None","FREQ=DAILY"=>"Daily","FREQ=WEEKLY"=>"Weekly","FREQ=MONTHLY"=>"Monthly",
                _=>throw new FormatException("Only simple daily, weekly and monthly recurrence is supported.")
            };
            if(lines.Any(l=>l.StartsWith("EXDATE") || l.StartsWith("RDATE") || l.StartsWith("RECURRENCE-ID")))
                throw new FormatException("Recurring events with exceptions are not supported.");
            int early=0;
            var trigger=all.FirstOrDefault(l=>l.StartsWith("TRIGGER:-PT",StringComparison.OrdinalIgnoreCase))?[11..];
            if(trigger?.EndsWith('M')==true)int.TryParse(trigger[..^1],out early);
            string link=Field("URL:")??"";
            var item=new Appointment(id,summary,start,zone,rule,Math.Clamp(early,0,10080))
            {
                Location=Clean(Field("LOCATION:")),Details=Unescape(Field("DESCRIPTION:")??""),Link=WebAddress(link)?link:"",
                Duration=(int)Math.Ceiling(duration)
            };
            result.Add(item);
        }
        return result.ToArray();
    }
}
