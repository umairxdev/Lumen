using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumen.Core;

public sealed record Appearance(string Accent="",int FontSize=14,int RowHeight=40,int Opacity=88,int Position=23,bool Icons=true,bool Motion=false,bool Blur=false,bool Glass=false)
{
    public static readonly string[] Presets = ["Dark","Graphite","Pine","Dusk","Midnight","Plum","Glacier","Sage","Light","Porcelain","System","High contrast"];
    public bool Valid() => Accent!=null && (Accent=="" || Accent.Length==7 && Accent[0]=='#' && Accent[1..].All(char.IsAsciiHexDigit)) &&
        FontSize is >=12 and <=18 && RowHeight is >=34 and <=52 && Opacity is >=56 and <=100 && Position is >=5 and <=55;
}
public sealed record ThemePack(int Version,string Name,Appearance Style)
{
    public static ThemePack Read(byte[] data)
    {
        if (data.Length>16384)throw new FormatException("Theme file too large.");
        var pack=JsonSerializer.Deserialize<ThemePack>(data,new JsonSerializerOptions { UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,AllowDuplicateProperties=false,MaxDepth=6 });
        if(pack?.Version!=1 || !Appearance.Presets.Contains(pack.Name) || pack.Style==null || !pack.Style.Valid())throw new FormatException("Unsupported or invalid theme.");
        return pack;
    }
}
