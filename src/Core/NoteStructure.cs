using System.Text;
using System.Text.RegularExpressions;

namespace Lumen.Core;

public sealed record NoteSection(int Number,int Line,int End,int Level,string Title,bool HasBody);

public static partial class NoteFormatting
{
    public static IReadOnlyList<NoteSection> Sections(IReadOnlyList<string> lines)
    {
        var result=new List<NoteSection>();
        var stack=new Stack<int>();
        bool code=false;
        int lastText=-1;
        void Finish(int end,int level)
        {
            while(stack.Count!=0 && result[stack.Peek()].Level>=level)
            {
                int index=stack.Pop();
                var section=result[index];
                result[index]=section with{End=end,HasBody=lastText>section.Line};
            }
        }
        for(int i=0;i<lines.Count;i++)
        {
            var raw=lines[i].TrimEnd('\r');
            if(raw.StartsWith("\u0060\u0060\u0060") || raw.StartsWith("~~~"))code=!code;
            int level=0;
            while(level<raw.Length && raw[level]=='#')level++;
            if(!code && level is >=1 and <=6 && raw.Length>level && raw[level]==' ')
            {
                Finish(i,level);
                int index=result.Count;
                stack.Push(index);
                result.Add(new(index,i,i+1,level,raw[(level+1)..].Trim(),false));
            }
            if(!string.IsNullOrWhiteSpace(raw))lastText=i;
        }
        Finish(lines.Count,0);
        return result;
    }
    [GeneratedRegex(@"^(?<indent>[ \t]*)(?:(?<number>[0-9]{1,9})[.)]|[-+*]|\[[xX ]?\])[ \t]+",RegexOptions.CultureInvariant)]
    private static partial Regex ListMarker();
    static int Indent(string line)
    {
        int length=0;
        foreach(var c in line)
        {
            if(c==' ')length++;
            else if(c=='\t')length+=4-length%4;
            else break;
        }
        return length;
    }
    public static NoteEdit ToggleBranch(string body,int start)
    {
        var lines=body[start..].Split('\n');
        var first=TaskLine().Match(lines[0].TrimEnd('\r'));
        if(!first.Success)return Change(body,start,0,"toggle");
        int indent=Indent(lines[0]);
        string value=first.Groups["mark"].Value.Trim()==""?"x":" ";
        int end=0;
        var changed=new StringBuilder();
        for(int i=0;i<lines.Length;i++)
        {
            string line=lines[i],trimmed=line.TrimStart();
            if(string.IsNullOrWhiteSpace(line) || i>0 && Indent(line)<=indent ||
               trimmed.StartsWith("\u0060\u0060\u0060") || trimmed.StartsWith("~~~"))break;
            var task=TaskLine().Match(line.TrimEnd('\r'));
            if(task.Success)
            {
                var mark=task.Groups["mark"];
                lines[i]=line.Remove(mark.Index,mark.Length).Insert(mark.Index,value);
            }
            end+=line.Length+(i+1<lines.Length?1:0);
            changed.Append(lines[i]);
            if(i+1<lines.Length)changed.Append('\n');
        }
        return new(start,end,changed.ToString(),0,0);
    }

    // Drop at a sibling's position. Children follow their parent, numbers stay in their slots.
    public static NoteEdit? Reorder(string body,int from,int to)
    {
        if(from==to || Math.Min(from,to)<0)return null;
        var lines=body.Split('\n');
        if(Math.Max(from,to)>=lines.Length || !ListMarker().IsMatch(lines[from]))return null;
        int start=Math.Min(from,to),last=Math.Max(from,to),depth=Indent(lines[from]);
        int offset=0;
        bool fenced=false;
        for(int i=0;i<start;i++)
        {
            if(lines[i].StartsWith("\u0060\u0060\u0060") || lines[i].StartsWith("~~~"))fenced=!fenced;
            offset+=lines[i].Length+1;
        }
        if(fenced)return null;
        var blocks=new List<(int Start,int End,Group Number)>();
        int end=start;
        while(end<=last)
        {
            int head=end;
            var marker=ListMarker().Match(lines[head]);
            if(!marker.Success || Indent(lines[head])!=depth)return null;
            end++;
            while(end<lines.Length && !string.IsNullOrWhiteSpace(lines[end]) && Indent(lines[end])>depth)end++;
            blocks.Add((head,end,marker.Groups["number"]));
        }
        if(blocks[^1].Start!=last)return null;
        var order=blocks.ToList();
        int source=from<to?0:order.Count-1;
        var moved=order[source];order.RemoveAt(source);order.Insert(from<to?order.Count:0,moved);
        int slot=start,removed=0,caret=0;
        var result=new StringBuilder();
        for(int b=0;b<order.Count;b++)
        {
            var part=order[b];
            if(part.Start==from)caret=result.Length;
            for(int i=part.Start;i<part.End;i++,slot++)
            {
                string line=lines[i].TrimEnd('\r');
                if(i==part.Start && part.Number.Success && blocks[b].Number.Success)
                    line=line.Remove(part.Number.Index,part.Number.Length).Insert(part.Number.Index,blocks[b].Number.Value);
                result.Append(line);
                removed+=lines[slot].TrimEnd('\r').Length;
                if(slot+1<end)
                {
                    string separator=lines[slot].EndsWith('\r')?"\r\n":"\n";
                    result.Append(separator);removed+=separator.Length;
                }
            }
        }
        return new(offset,removed,result.ToString(),caret,0);
    }

    public static NoteEdit? MoveItem(string body,int caret,int direction)
    {
        if(caret<0 || caret>body.Length || direction is not (-1 or 1))return null;
        int line=body.AsSpan(0,caret).Count('\n');
        var lines=body.Split('\n');
        var marker=ListMarker().Match(lines[line]);
        if(!marker.Success)return null;
        bool fence=false;
        int position=0;
        for(int i=0;i<line;i++)
        {
            if(lines[i].StartsWith("\u0060\u0060\u0060") || lines[i].StartsWith("~~~"))fence=!fence;
            position+=lines[i].Length+1;
        }
        if(fence)return null;
        int indent=Indent(lines[line]);
        int Sibling(int index,int step)
        {
            int i=index+step;
            while(i>=0 && i<lines.Length && !string.IsNullOrWhiteSpace(lines[i]) && Indent(lines[i])>indent)i+=step;
            return i;
        }
        int other=Sibling(line,direction);
        if(other<0 || other>=lines.Length || Indent(lines[other])!=indent || !ListMarker().IsMatch(lines[other]))return null;
        int start=Math.Min(other,line),middle=Math.Max(other,line),end=Sibling(middle,1);
        int first=position;
        for(int i=start;i<line;i++)first-=lines[i].Length+1;
        int length=0;
        for(int i=start;i<end;i++)length+=lines[i].TrimEnd('\r').Length+(i+1<end?(lines[i].EndsWith('\r')?2:1):0);
        var top=ListMarker().Match(lines[start]).Groups["number"];
        var bottom=ListMarker().Match(lines[middle]).Groups["number"];
        int column=caret-position;
        int destination=0;
        var output=new StringBuilder(length);
        int slot=start;
        void Append(int from,int to,Group original,Group replacement)
        {
            if(from==line)destination=output.Length;
            for(int i=from;i<to;i++,slot++)
            {
                string text=lines[i].TrimEnd('\r');
                if(i==from && original.Success && replacement.Success)
                {
                    text=text.Remove(original.Index,original.Length).Insert(original.Index,replacement.Value);
                    if(i==line && column>original.Index)
                        column=column<original.Index+original.Length?Math.Min(column,original.Index+replacement.Length):column-original.Length+replacement.Length;
                }
                output.Append(text);
                if(slot+1<end)output.Append(lines[slot].EndsWith('\r')?"\r\n":"\n");
            }
        }
        // Ordinals belong to slots. Nested lists and indented continuation lines stay with their parent.
        Append(middle,end,bottom,top);Append(start,middle,top,bottom);
        return new(first,length,output.ToString(),Math.Clamp(destination+column,0,output.Length),0);
    }
}
