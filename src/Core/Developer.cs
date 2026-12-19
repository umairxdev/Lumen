using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Lumen.Core;

public static partial class Developer
{
    public static string ConvertText(string action,string input)
    {
        if(input.Length>Limit)throw new FormatException("Use up to 2 million characters.");
        if(action is "Format JSON" or "Validate JSON" or "Minify JSON")
        {
            using var doc=JsonDocument.Parse(input);
            return action=="Validate JSON" ? "Valid JSON":JsonSerializer.Serialize(doc.RootElement,new JsonSerializerOptions { WriteIndented=action=="Format JSON" });
        }
        return action switch
        {
            "JSON string escape"=>JsonSerializer.Serialize(input),
            "JSON string unescape"=>JsonSerializer.Deserialize<string>(input)??throw new FormatException("Enter a quoted JSON string."),
            "CSV to JSON"=>CsvJson(input),
            "JSON to CSV"=>JsonCsv(input),
            "HTML encode"=>System.Net.WebUtility.HtmlEncode(input),
            "HTML decode"=>System.Net.WebUtility.HtmlDecode(input),
            "Sort lines"=>Lines(input,true),
            "Remove duplicate lines"=>Lines(input,false),
            "Base64 encode"=>Convert.ToBase64String(Encoding.UTF8.GetBytes(input)),
            "Base64 decode"=>new UTF8Encoding(false,true).GetString(Convert.FromBase64String(input)),
            "URL encode"=>Uri.EscapeDataString(input),
            "URL decode"=>Uri.UnescapeDataString(input),
            "New UUID"=>Guid.NewGuid().ToString(),
            "SHA-256"=>Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(input))),
            "SHA-512"=>Convert.ToHexStringLower(SHA512.HashData(Encoding.UTF8.GetBytes(input))),
            "Timestamp"=>Timestamp(input.Trim()),
            "Convert Color"=>Color(input.Trim()),
            _=>throw new FormatException("Unknown tool.")
        };
    }
    static string Timestamp(string text)
    {
        if(long.TryParse(text,out long n))return (text.TrimStart('-').Length>10?DateTimeOffset.FromUnixTimeMilliseconds(n):DateTimeOffset.FromUnixTimeSeconds(n)).ToString("O");
        return (text==""?DateTimeOffset.UtcNow:DateTimeOffset.Parse(text,CultureInfo.CurrentCulture)).ToUnixTimeSeconds().ToString();
    }
    static string Color(string text)
    {
        int r,g,b;
        var parts=text.ToLowerInvariant().Split(['(',',',')',' ','%'],StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length==4 && parts[0]=="rgb")
        {
            r=byte.Parse(parts[1]);g=byte.Parse(parts[2]);b=byte.Parse(parts[3]);
        }
        else if(parts.Length==4 && parts[0]=="hsl")
        {
            var h=double.Parse(parts[1],CultureInfo.InvariantCulture);
            var s=double.Parse(parts[2],CultureInfo.InvariantCulture)/100;
            var l=double.Parse(parts[3],CultureInfo.InvariantCulture)/100;
            if(!double.IsFinite(h+s+l)||s is <0 or >1 || l is <0 or >1)throw new FormatException("Invalid HSL.");
            h=(h%360+360)%360;
            int Channel(double n)
            {
                double k=(n+h/30)%12;
                return (int)Math.Round(255*(l-s*Math.Min(l,1-l)*Math.Max(-1,Math.Min(1,Math.Min(k-3,9-k)))));
            }
            r=Channel(0);g=Channel(8);b=Channel(4);
        }
        else
        {
            var hex=text.TrimStart('#');
            if(hex.Length==3)hex=string.Concat(hex.Select(c=>new string(c,2)));
            if(hex.Length!=6)throw new FormatException("Use #RRGGBB, rgb(r,g,b) or hsl(h,s%,l%).");
            int value=int.Parse(hex,NumberStyles.HexNumber);
            r=value>>16;g=(value>>8)&255;b=value&255;
        }
        double max=Math.Max(r,Math.Max(g,b)),min=Math.Min(r,Math.Min(g,b)),delta=max-min;
        double lum=(max+min)/510;
        double hue=delta==0?0:60*(max==r?(g-b)/delta:max==g?2+(b-r)/delta:4+(r-g)/delta);
        double sat=delta==0?0:delta/255/(1-Math.Abs(2*lum-1));
        return FormattableString.Invariant($"#{r:X2}{g:X2}{b:X2}\r\nrgb({r}, {g}, {b})\r\nhsl({(hue+360)%360:0.##}, {sat*100:0.##}%, {lum*100:0.##}%)");
    }
}
