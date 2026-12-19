using System.Text.RegularExpressions;

namespace Lumen.Core;

public record NoteEdit(int Start,int Removed,string Replacement,int Select,int Length);

/// <summary>Returns a single text replacement so every formatting action can be undone in one step.</summary>
public static partial class NoteFormatting
{
    [GeneratedRegex(@"^(\s*)(?:#{1,6}\s+|>\s+|(?:[-+*]\s+)?\[[xX ]?\]\s+|[-+*]\s+|\d+[.)]\s+)")]
    private static partial Regex Prefix();
    [GeneratedRegex(@"^(?<indent>\s*)(?<bullet>[-*+]\s+)?\[(?<mark>[xX ]?)\](?<tail>\s.*|$)")]
    public static partial Regex TaskLine();
    public static NoteEdit Change(string body,int start,int length,string format)
    {
        if(start<0 || length<0 || start+length>body.Length)throw new ArgumentOutOfRangeException(nameof(start));
        string wrap=format switch {"bold"=>"**","italic"=>"*","strike"=>"~~","code"=>"\u0060","highlight"=>"==","fence"=>"\u0060\u0060\u0060",_=>""};
        string selected=body.Substring(start,length);
        if(format=="link")
        {
            string label=length>0?selected:"link";
            return new(start,length,"["+label+"](https://)",length>0?label.Length+3:1,length>0?8:label.Length);
        }
        if(wrap!="")
        {
            var before=wrap;var after=wrap;
            if(format=="fence"){before+=Environment.NewLine;after=Environment.NewLine+after;}
            if(start>=before.Length && body.AsSpan(0,start).EndsWith(before) && body.AsSpan(start+length).StartsWith(after))
                return new(start-before.Length,length+before.Length+after.Length,selected,0,length);
            if(length>=before.Length+after.Length && selected.StartsWith(before) && selected.EndsWith(after))
                return new(start,length,selected[before.Length..^after.Length],0,length-before.Length-after.Length);
            return new(start,length,before+selected+after,before.Length,length);
        }
        int first=start==0?0:body.LastIndexOf('\n',start-1)+1;
        int last=body.IndexOf('\n',Math.Max(start,start+length-1));
        if(last<0)last=body.Length;
        if(last>first && body[last-1]=='\r')last--;
        string source=body[first..Math.Max(first,last)];
        string newline=body.Contains("\r\n")?"\r\n":"\n";
        string[] lines=source.ReplaceLineEndings("\n").Split('\n');
        int oldPrefix=0,newPrefix=0;
        for(int i=0;i<lines.Length;i++)
        {
            string line=lines[i];
            var task=TaskLine().Match(line);
            if(format=="toggle" && task.Success)
            {
                string mark=task.Groups["mark"].Value.Equals("x",StringComparison.OrdinalIgnoreCase)?" ":"x";
                int offset=task.Groups["mark"].Index;
                lines[i]=line[..offset]+mark+line[(offset+task.Groups["mark"].Length)..];continue;
            }
            var existing=Prefix().Match(line);
            string indent=existing.Success?existing.Groups[1].Value:line[..(line.Length-line.TrimStart().Length)];
            string prefix=format switch
            {
                "heading1"=>"# ","heading2"=>"## ","heading3"=>"### ","quote"=>"> ","task" or "toggle"=>"- [ ] ",
                "bullet"=>"- ","number"=>(i+1)+". ","plain"=>"",_=>throw new ArgumentException("Unsupported formatting.")
            };
            int skip=existing.Success?existing.Length:indent.Length;
            if(existing.Success && existing.Value==indent+prefix && format!="toggle")prefix="";
            lines[i]=indent+prefix+line[skip..];
            if(i==0){oldPrefix=skip;newPrefix=indent.Length+prefix.Length;}
        }
        var result=string.Join(newline,lines);
        return new(first,source.Length,result,length==0?Math.Clamp(start-first-oldPrefix+newPrefix,0,result.Length):0,length==0?0:result.Length);
    }
    public static NoteEdit? ContinueList(string body,int position)
    {
        if(position<0 || position>body.Length)return null;
        int first=position==0?0:body.LastIndexOf('\n',position-1)+1;
        var line=body[first..position];
        var match=Prefix().Match(line);
        if(!match.Success || match.Value.TrimStart().StartsWith('#'))return null;
        if(line.Length==match.Length)return new(first,match.Length,"",0,0);
        var marker=match.Value.Trim();
        var prefix=match.Groups[1].Value+(TaskLine().IsMatch(line)?"- [ ] ":int.TryParse(marker.TrimEnd('.' ,')'),out int number) && number<int.MaxValue?(number+1)+". ":marker+" ");
        var added=Environment.NewLine+prefix;
        return new(position,0,added,added.Length,0);
    }
}
