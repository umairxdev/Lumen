using System.Globalization;
using System.Text;

namespace Lumen.Windows;

/// <summary>Transform only the outgoing clipboard data. No keystroke is sent for a line break.</summary>
public static class ClipSequence
{
    public static Clip AddLine(Clip clip)
    {
        if(clip.Png!=null || clip.Files!=null || clip.Text=="" || clip.Text.EndsWith('\n') || clip.Text.EndsWith('\r'))return clip;
        return clip with{Text=clip.Text+"\r\n",Html=HtmlLine(clip.Html),Rtf=RichLine(clip.Rtf)};
    }
    static string? RichLine(string? text)
    {
        if(text==null || !text.StartsWith(@"{\rtf",StringComparison.OrdinalIgnoreCase))return null;
        int end=text.LastIndexOf('}');
        return end>4?text.Insert(end,@"\line "):null;
    }
    static string? HtmlLine(string? html)
    {
        if(string.IsNullOrEmpty(html))return null;
        const string br="<br>";
        // Some providers offer a fragment without a Windows CF_HTML header.
        if(html.AsSpan().TrimStart().StartsWith("<"))
        {
            int at=html.LastIndexOf("<!--EndFragment",StringComparison.OrdinalIgnoreCase);
            if(at<0)at=html.LastIndexOf("</body",StringComparison.OrdinalIgnoreCase);
            return at>=0?html.Insert(at,br):html+br;
        }
        // CF_HTML counts UTF-8 bytes. Rewriting code-unit offsets would corrupt non-ASCII selections.
        var bytes=Encoding.UTF8.GetBytes(html);
        var header=Encoding.ASCII.GetString(bytes,0,Math.Min(8192,bytes.Length));
        int max=header.IndexOf('<');
        if(max>=0)header=header[..max];
        (int Start,int Width,int Number)? Value(string key)
        {
            int index=header.IndexOf(key+":",StringComparison.OrdinalIgnoreCase);
            if(index<0 || index>0 && header[index-1] is not ('\n' or '\r'))return null;
            int pos=index+key.Length+1;
            while(pos<header.Length && header[pos] is ' ' or '\t')pos++;
            int end=pos;
            while(end<header.Length && char.IsAsciiDigit(header[end]))end++;
            if(!int.TryParse(header.AsSpan(pos,end-pos),NumberStyles.None,CultureInfo.InvariantCulture,out int number))return null;
            return (pos,end-pos,number);
        }
        var fragment=Value("EndFragment");
        if(fragment is not {} tail || Value("StartFragment") is not {} start || start.Number<start.Start+start.Width ||
           tail.Number<start.Number || tail.Number>bytes.Length || tail.Number<bytes.Length && (bytes[tail.Number]&0xc0)==0x80)return null;
        foreach(string key in new[]{"EndFragment","EndHTML","EndSelection"})
        {
            if(Value(key) is not {} field)continue;
            if(field.Number<tail.Number)continue;
            if(field.Number>bytes.Length || field.Start+field.Width>start.Number || field.Number>int.MaxValue-br.Length)return null;
            string value=(field.Number+br.Length).ToString(CultureInfo.InvariantCulture).PadLeft(field.Width,'0');
            if(value.Length!=field.Width)return null;
            Encoding.ASCII.GetBytes(value,bytes.AsSpan(field.Start,field.Width));
        }
        return string.Concat(Encoding.UTF8.GetString(bytes,0,tail.Number),br,Encoding.UTF8.GetString(bytes,tail.Number,bytes.Length-tail.Number));
    }
}
