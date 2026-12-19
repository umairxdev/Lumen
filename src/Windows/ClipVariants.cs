using System.Globalization;
using System.IO;
using System.Text;
using Lumen.Core;

namespace Lumen.Windows;

public sealed record ClipVariant(string Id,string Title,string Group);

/// <summary>Build an outgoing copy. Never write changes back to the captured entry.</summary>
public static class ClipVariants
{
    static readonly string[] Tracking=["fbclid","gclid","dclid","msclkid","mc_eid","mc_cid","igshid","gbraid","wbraid"];
    public static IEnumerable<ClipVariant> Choices(Clip clip)
    {
        if(clip.Png!=null)yield break;
        if(clip.Files is {Length:>0} files)
        {
            yield return new("original",files.Length==1?"Original file":"Original files","Files");
            yield return new("plain","Full paths","Files");
            yield return new("names","File names","Files");
            yield return new("stems","Names without extensions","Files");
            yield return new("folders","Containing folders","Files");
            yield return new("quoted","Quoted paths","Files");
            yield break;
        }
        if(clip.Formatted)
        {
            yield return new("original","Original formats","Format");
            yield return new("plain","Plain text","Format");
            if(clip.Html!=null)yield return new("html","HTML","Format");
            if(clip.Rtf!=null)yield return new("rtf","Rich Text Format","Format");
        }
        if(clip.Text.Length>Developer.Limit)
        {
            if(!clip.Formatted)yield return new("plain","Plain text","Format");
            yield break;
        }
        if(clip.Type=="Link" && TryLink(clip.Text,out var link))
        {
            if(Clean(link)!=link)yield return new("clean","Remove tracking parameters","Link");
            yield return new("host","Domain name","Link");
            yield return new("markdown","Markdown link","Link");
        }
        if(clip.Type=="Email")yield return new("mailhost","Email domain","Email");
        if(clip.Type=="Color" && Clip.Swatch(clip.Text) is {Length:7})
        {
            yield return new("hex","HEX","Color");
            yield return new("rgb","RGB","Color");
            yield return new("hsl","HSL","Color");
        }
        var sample=clip.Text.AsSpan().TrimStart();
        bool table=sample.Length>0 && sample[0] is '{' or '[';
        if(table)
        {
            yield return new("pretty","Format JSON","JSON");
            yield return new("minify","Minify JSON","JSON");
        }
        bool multiline=clip.Text.AsSpan().ContainsAny('\r','\n');
        if(multiline)
        {
            yield return new("single","Join as one line","Lines");
            yield return new("blank","Remove blank lines","Lines");
            yield return new("unique","Remove duplicate lines","Lines");
            yield return new("sort","Sort lines","Lines");
            yield return new("bullets","Bullet list","Lines");
            yield return new("tasks","Checklist","Lines");
            yield return new("comma","Comma-separated list","Lines");
        }
        yield return new("trim","Trim whitespace","Text");
        yield return new("upper","UPPERCASE","Text");
        yield return new("lower","lowercase","Text");
        yield return new("title","Title Case","Text");
        yield return new("slug","kebab-case","Text");
        yield return new("snake","snake_case","Text");
        yield return new("escape","Escape JSON string","Text");
        yield return new("encode","URL encode","Text");
        yield return new("decode","URL decode","Text");
    }

    static bool TryLink(string text,out string value)
    {
        value=text.Trim();
        return value.Length<=8192 && Uri.TryCreate(value,UriKind.Absolute,out var url) &&
            url.Scheme is "http" or "https" && url.UserInfo.Length==0 && !value.Any(char.IsControl);
    }

    // Work on the original spelling. Re-encoding unrelated query values breaks signed URLs.
    static string Clean(string address)
    {
        int hash=address.IndexOf('#');
        int start=address.IndexOf('?');
        if(start<0 || hash>=0 && hash<start)return address;
        var parts=address[(start+1)..(hash<0?address.Length:hash)].Split('&');
        var kept=parts.Where(field=>{
            int equals=field.IndexOf('=');
            string key=Uri.UnescapeDataString(equals<0?field:field[..equals]);
            return !key.StartsWith("utm_",StringComparison.OrdinalIgnoreCase) &&
                !Tracking.Contains(key,StringComparer.OrdinalIgnoreCase);
        }).ToArray();
        return address[..start]+(kept.Length>0?"?"+string.Join('&',kept):"")+(hash<0?"":address[hash..]);
    }
    static string Slug(string text,char separator,CancellationToken stop)
    {
        var result=new StringBuilder();
        bool split=false;
        foreach(var rune in text.EnumerateRunes())
        {
            stop.ThrowIfCancellationRequested();
            if(Rune.IsLetterOrDigit(rune))
            {
                if(split && result.Length!=0)result.Append(separator);
                split=false;
                result.Append(Rune.ToLowerInvariant(rune).ToString());
            }
            else if(!split && result.Length>0 && Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark)
                result.Append(rune.ToString());
            else split=true;
        }
        return result.ToString();
    }

    public static Clip Convert(Clip clip,string variant,CancellationToken stop=default)
    {
        stop.ThrowIfCancellationRequested();
        if(!Choices(clip).Any(c=>c.Id==variant))throw new FormatException("Choose an available format.");
        if(variant is "original" or "plain" or "html" or "rtf")return clip.As(variant);
        var text=clip.Text;
        var files=clip.Files??[];
        IEnumerable<string> Lines()
        {
            var rows=text.ReplaceLineEndings("\n").Split('\n',100_001);
            if(rows.Length>100_000)throw new FormatException("Use up to 100,000 lines.");
            foreach(string line in rows)
            {
                stop.ThrowIfCancellationRequested();
                if(!string.IsNullOrWhiteSpace(line))yield return line;
            }
        }
        string Join(IEnumerable<string?> values)=>string.Join("\r\n",values);
        string result=variant switch
        {
            "names"=>Join(files.Select(Path.GetFileName)),
            "stems"=>Join(files.Select(Path.GetFileNameWithoutExtension)),
            "folders"=>Join(files.Select(Path.GetDirectoryName).Where(x=>!string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase)),
            "quoted"=>string.Join(" ",files.Select(f=>"\""+f+"\"")),
            "clean"=>Clean(text.Trim()),
            "host"=>new Uri(text.Trim()).Host,
            "mailhost"=>text.Trim()[(text.Trim().LastIndexOf('@')+1)..],
            "markdown"=>"["+new Uri(text.Trim()).Host+"](<"+text.Trim().Replace("<","%3C").Replace(">","%3E")+">)",
            "hex" or "rgb" or "hsl"=>Developer.ConvertText("Convert Color",Clip.Swatch(text)!).Split("\r\n")[variant=="hex"?0:variant=="rgb"?1:2],
            "pretty"=>Developer.ConvertText("Format JSON",text),
            "minify"=>Developer.ConvertText("Minify JSON",text),
            "single"=>string.Join(" ",Lines().Select(l=>l.Trim())),
            "blank"=>Join(Lines()),
            "unique"=>Developer.ConvertText("Remove duplicate lines",text),
            "sort"=>Developer.ConvertText("Sort lines",text),
            "bullets"=>Join(Lines().Select(l=>"- "+l.Trim())),
            "tasks"=>Join(Lines().Select(l=>"- [ ] "+l.Trim())),
            "comma"=>string.Join(", ",Lines().Select(l=>l.Trim())),
            "trim"=>text.Trim(),
            "upper"=>text.ToUpperInvariant(),
            "lower"=>text.ToLowerInvariant(),
            "title"=>CultureInfo.InvariantCulture.TextInfo.ToTitleCase(text.ToLowerInvariant()),
            "slug"=>Slug(text,'-',stop),
            "snake"=>Slug(text,'_',stop),
            "escape"=>Developer.ConvertText("JSON string escape",text),
            "encode"=>Developer.ConvertText("URL encode",text),
            "decode"=>Developer.ConvertText("URL decode",text),
            _=>throw new FormatException("Unsupported format.")
        };
        stop.ThrowIfCancellationRequested();
        if(result.Length==0)throw new FormatException("This would produce empty text.");
        if(result.Length>8_000_000)throw new FormatException("Use a shorter selection.");
        if(result.Contains('\0'))throw new FormatException("A null character cannot be pasted as text.");
        return Clip.FromText(result);
    }
}
