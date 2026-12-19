using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Lumen.Core;

public record Rates(string Source, DateTimeOffset Date, Dictionary<string,double> Values)
{
    public static Rates Read(string text)
    {
        if (text.Length > 1024*1024) throw new FormatException("Rate list too large.");
        var values = new Dictionary<string,double>();
        if (text.TrimStart().StartsWith('<'))
        {
            using var xml = XmlReader.Create(new StringReader(text),new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var day = XDocument.Load(xml).Descendants().First(e => e.Attribute("time") != null);
            values.Add("EUR",1);
            foreach (var child in day.Elements()) Add(child.Attribute("currency")!.Value,child.Attribute("rate")!.Value);
            if (values.Count<2) throw new FormatException();
            return new("ECB",DateTimeOffset.Parse(day.Attribute("time")!.Value,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal),values);
        }
        string[] lines = text.Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length < 3) throw new FormatException("Expected a date followed by at least two currency rows.");
        foreach (string line in lines.Skip(1))
        {
            var split = line.Split(',',StringSplitOptions.TrimEntries);
            if (split.Length != 2) throw new FormatException();
            Add(split[0],split[1]);
        }
        return new("Manual",DateTimeOffset.ParseExact(lines[0],"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal),values);

        void Add(string code,string rate)
        {
            double amount = double.Parse(rate,NumberStyles.Float,CultureInfo.InvariantCulture);
            if (code.Length!=3 || !code.All(char.IsAsciiLetter) || !double.IsFinite(amount) || amount<=0) throw new FormatException();
            values.Add(code.ToUpperInvariant(),amount);
        }
    }

    public static async Task<Rates> Refresh(bool offline,CancellationToken token)
    {
        if (offline) throw new InvalidOperationException("Strict offline mode is on.");
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect=false })
            { Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=1024*1024 };
        return Read(await client.GetStringAsync("https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml",token));
    }
}

public record Link(string Id,string Name,string Alias,string Template)
{
    public bool Web => Template.StartsWith("https://",StringComparison.OrdinalIgnoreCase);
    public bool Valid()
    {
        if (string.IsNullOrWhiteSpace(Name) || Name.Length>100 || Alias.Length>40 || Alias.Any(char.IsWhiteSpace) || Template.Length>3000) return false;
        if (Web)
        {
            if (!Uri.TryCreate(Template,UriKind.Absolute,out var uri) || uri.Scheme!="https" || uri.UserInfo.Length>0 || uri.Host.Length==0) return false;
            int item = Template.IndexOf("{query}",StringComparison.Ordinal);
            return item < 0 || Template.IndexOf('/',8) is int slash && slash>0 && item>slash && Alias.Length>0;
        }
        return Template is "ms-settings:" or "ms-settings:network-wifi" or "ms-settings:display" or "ms-settings:sound"
            || (Path.IsPathFullyQualified(Template) && Template[1]==':' && !Template.Contains('{') && !Template.Contains('"'));
    }
    public Entry? Build(string q,bool offline)
    {
        if (Web && offline || !Valid()) return null;
        bool argument = Template.Contains("{query}");
        string value = "";
        if (argument)
        {
            if (!q.StartsWith(Alias+" ",StringComparison.OrdinalIgnoreCase)) return null;
            value = q[(Alias.Length+1)..].Trim();
            if(value.Length==0) return null;
        }
        string target = Template.Replace("{query}",Uri.EscapeDataString(value));
        return new("link:"+Id,Kind.Link,Name,target,(Web?"Web · ":"")+target,null,Web?"web":Template.StartsWith("ms-settings:")?"settings":"path");
    }
}

public static class Utilities
{
    public static readonly Entry[] Symbols = ("😀 grin happy|😂 tears joy laugh|🙂 smile|😍 love eyes|😅 sweat smile|😎 sunglasses cool|😭 cry sad|🥳 party|😴 sleep|🤔 thinking|🤝 handshake|🙏 thanks|👋 wave hello|👍 thumbs up yes|👎 thumbs down no|👏 clap|💪 strong|❤️ red heart love|💙 blue heart|🔥 fire|✨ sparkles|⭐ star|✅ check done|❌ cross cancel|⚠️ warning|🎉 celebrate|💡 idea bulb|🚀 rocket|🐈 cat|🐕 dog|🌍 earth|☀️ sun|🌙 moon|☕ coffee|📌 pin|📅 calendar|📝 memo|🔍 search|🔒 lock|💻 computer|→ right arrow|← left arrow|↑ up arrow|↓ down arrow|↔ both ways|⇒ implies|✓ tick|• bullet|… ellipsis|— em dash|– en dash|° degree|± plus minus|× multiply|÷ divide|≈ approximately|≠ not equal|≤ less equal|≥ greater equal|∞ infinity|π pi|µ micro|Ω omega|© copyright|® registered|™ trademark|€ euro|£ pound|¥ yen|₹ rupee")
        .Split('|').Select(pair =>
        {
            int space = pair.IndexOf(' ');
            return new Entry("symbol:"+pair[..space],Kind.Symbol,pair,pair[..space]);
        }).ToArray();
    public static Match[] Results(string query,IEnumerable<Entry> catalog,Preferences prefs,CancellationToken token)
    {
        if (query.StartsWith("emoji ",StringComparison.OrdinalIgnoreCase) || query.StartsWith("symbol ",StringComparison.OrdinalIgnoreCase))
            return Search.Rank(Symbols,query[(query.IndexOf(' ')+1)..],prefs,token);
        var answer = Calculator.Evaluate(query,prefs.Rates);
        if (answer != null) return [new(answer,3000,[])];
        var links = prefs.Links.Select(link => (link,entry:link.Build(query,prefs.Offline))).Where(x => x.entry != null).ToArray();
        var forced = links.Where(x=>x.link.Template.Contains("{query}") || query != "" && string.Equals(x.link.Alias,query,StringComparison.OrdinalIgnoreCase))
            .Select(x=>new Match(x.entry!,1700,[]));
        var rows = Search.Rank(catalog.Concat(Symbols).Concat(links.Select(x=>x.entry!)),query,prefs,token);
        return Search.Merge(forced.Concat(rows));
    }
}
