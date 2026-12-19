using System.Text;
using System.Text.Json;

namespace Lumen.Core;

public static partial class Developer
{
    public const int Limit=2_000_000;
    private sealed record Tool(string Name,string Hint,string Example,string? Inverse=null);
    const string Data="""{"name":"Lumen","colors":["mint","blue"],"open":true}""";
    static readonly Tool[] tools=[
        new("Format JSON","Paste JSON to format it as you type.",Data,"Minify JSON"),
        new("Validate JSON","Enter a JSON object, value or array.",Data),
        new("Minify JSON","Paste JSON to remove extra space.","[\n  1,\n  2,\n  3\n]","Format JSON"),
        new("JSON string escape","Turn plain text into a quoted JSON value.","Hello, \"Lumen\".\nSecond line","JSON string unescape"),
        new("JSON string unescape","Enter a quoted JSON string.","\"First line\\nSecond line\"","JSON string escape"),
        new("CSV to JSON","Start with a row of unique column names.","City,Country,Languages\r\nKarachi,Pakistan,\"Urdu, Sindhi\"\r\nKyoto,Japan,Japanese","JSON to CSV"),
        new("JSON to CSV","Enter a list of flat objects with the same fields.","[{\"City\":\"Karachi\",\"Country\":\"Pakistan\"},{\"City\":\"Kyoto\",\"Country\":\"Japan\"}]","CSV to JSON"),
        new("Base64 encode","Enter plain text to encode as UTF-8.","Hello, 世界","Base64 decode"),
        new("Base64 decode","Enter Base64 containing UTF-8 text.","SGVsbG8sIOS4lueVjA==","Base64 encode"),
        new("URL encode","Encode one URL component.","Lumen & friends","URL decode"),
        new("URL decode","Enter a percent-encoded URL component.","Lumen%20%26%20friends","URL encode"),
        new("HTML encode","Enter plain text to escape HTML characters.","<em>Fish & chips</em>","HTML decode"),
        new("HTML decode","Decode HTML entities as plain text.","A &amp; B &lt;3","HTML encode"),
        new("Sort lines","Enter one item per line to sort alphabetically.","Otter\nRobin\nBadger"),
        new("Remove duplicate lines","Keep the first occurrence of each distinct line.","Tea\nCoffee\nTea\nWater"),
        new("New UUID","Generate a version 4 identifier.",""),
        new("SHA-256","Calculate a SHA-256 digest of UTF-8 text.","Hello, world!"),
        new("SHA-512","Calculate a SHA-512 digest of UTF-8 text.","Hello, world!"),
        new("Timestamp","Enter Unix seconds, milliseconds or a date. Leave blank for the current time.","2026-01-01T00:00:00Z","Timestamp"),
        new("Convert Color","Enter a HEX, RGB or HSL color.","#8AB4FF")
    ];
    public static readonly string[] Names=tools.Select(t=>t.Name).ToArray();
    static Tool Find(string name)=>Array.Find(tools,x=>x.Name==name)??throw new FormatException("Unknown tool.");
    public static string Example(string name)=>Find(name).Example;
    public static string Hint(string name)=>Find(name).Hint;
    public static string? Inverse(string name)=>Find(name).Inverse;

    // Utf8JsonReader reports a byte position. WPF selects UTF-16 code units.
    public static int JsonPosition(string input,long line,long byteOffset)
    {
        int pos=0;
        while(line-->0)
        {
            int end=input.IndexOf('\n',pos);
            if(end<0)return input.Length;
            pos=end+1;
        }
        foreach(var rune in input.AsSpan(pos).EnumerateRunes())
        {
            if(byteOffset<rune.Utf8SequenceLength || rune.Value=='\n')break;
            pos+=rune.Utf16SequenceLength;
            byteOffset-=rune.Utf8SequenceLength;
        }
        return pos;
    }

    static string Lines(string text,bool sort)
    {
        const int maxLines=100_000;
        var lines=text.ReplaceLineEndings("\n").Split('\n',maxLines+1);
        if(lines.Length>maxLines)throw new FormatException("Use up to 100,000 lines.");
        var tail=lines[^1]=="";
        IEnumerable<string> rows=tail?lines.SkipLast(1):lines;
        rows=sort?rows.Order(StringComparer.OrdinalIgnoreCase):rows.Distinct(StringComparer.Ordinal);
        return string.Join("\r\n",rows)+(tail?"\r\n":"");
    }

    const int MaxFields=512,MaxCells=100_000,MaxOutput=8_000_000;
    static FormatException TooLarge()=>new("Use a smaller table with up to 512 columns and 100,000 cells.");
    static IEnumerable<string[]> Rows(string source)
    {
        var row=new List<string>();
        var field=new StringBuilder();
        int i=source.StartsWith('\uFEFF')?1:0,cells=0,line=1;
        if(i==source.Length)throw new FormatException("Enter a header and at least one data row.");
        while(true)
        {
            if(row.Count>=MaxFields || ++cells>MaxCells)throw TooLarge();
            field.Clear();
            if(i<source.Length && source[i]=='"')
            {
                i++;
                while(true)
                {
                    if(i==source.Length)throw new FormatException($"Row {line} has an unclosed quote.");
                    char c=source[i++];
                    if(c!='"'){field.Append(c);continue;}
                    if(i==source.Length || source[i]!='"')break;
                    field.Append('"');i++;
                }
                if(i<source.Length && source[i] is not (',' or '\n' or '\r'))
                    throw new FormatException($"Unexpected text after a closing quote on row {line}.");
            }
            else
            {
                while(i<source.Length && source[i] is not (',' or '\n' or '\r'))
                {
                    if(source[i]=='"')throw new FormatException($"Quote the whole field on row {line}.");
                    field.Append(source[i++]);
                }
            }
            row.Add(field.ToString());
            if(i<source.Length && source[i]==','){i++;continue;}
            yield return row.ToArray();
            if(i==source.Length)break;
            if(source[i++]=='\r' && i<source.Length && source[i]=='\n')i++;
            if(i==source.Length)break;
            row.Clear();line++;
        }
    }
    static string CsvJson(string source)
    {
        using var rows=Rows(source).GetEnumerator();
        if(!rows.MoveNext())throw new FormatException("Add column names on the first row.");
        var keys=rows.Current;
        if(keys.Any(string.IsNullOrWhiteSpace) || keys.Distinct(StringComparer.Ordinal).Count()!=keys.Length)
            throw new FormatException("Give each column a unique, nonempty name.");
        using var data=new MemoryStream();
        using var writer=new Utf8JsonWriter(data,new(){Indented=true});
        writer.WriteStartArray();
        int line=1;
        while(rows.MoveNext())
        {
            line++;
            var row=rows.Current;
            if(row.Length!=keys.Length)throw new FormatException($"Row {line} has {row.Length} fields. Expected {keys.Length}.");
            writer.WriteStartObject();
            for(int j=0;j<keys.Length;j++)
            {
                writer.WriteString(keys[j],row[j]);
                if(writer.BytesCommitted+writer.BytesPending>MaxOutput)throw TooLarge();
            }
            writer.WriteEndObject();
        }
        if(line==1)throw new FormatException("Add a data row under the column names.");
        writer.WriteEndArray();
        writer.Flush();
        return Encoding.UTF8.GetString(data.GetBuffer(),0,(int)data.Length);
    }
    static string JsonCsv(string text)
    {
        using var data=JsonDocument.Parse(text);
        if(data.RootElement.ValueKind!=JsonValueKind.Array || data.RootElement.GetArrayLength()==0)
            throw new FormatException("Enter an array of one or more objects.");
        var output=new StringBuilder();
        string[]? names=null;
        int row=0,count=0;
        void Write(string value)
        {
            if(value.IndexOfAny([',','\n','\r','"'])>=0 || value=="")
                output.Append('"').Append(value.Replace("\"","\"\"")).Append('"');
            else output.Append(value);
            if(output.Length>MaxOutput)throw TooLarge();
        }
        foreach(var record in data.RootElement.EnumerateArray())
        {
            row++;
            if(record.ValueKind!=JsonValueKind.Object)throw new FormatException($"Item {row} must be an object.");
            var fields=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var entry in record.EnumerateObject())
            {
                if(fields.Count>=MaxFields || ++count>MaxCells)throw TooLarge();
                var value=entry.Value.ValueKind switch
                {
                    JsonValueKind.String=>entry.Value.GetString()!,
                    JsonValueKind.Null=>"",
                    JsonValueKind.Array or JsonValueKind.Object=>throw new FormatException($"Nested values on row {row} cannot fit in a cell."),
                    _=>entry.Value.GetRawText()
                };
                if(string.IsNullOrWhiteSpace(entry.Name) || !fields.TryAdd(entry.Name,value))
                    throw new FormatException($"Use unique, nonempty names on row {row}.");
            }
            if(names==null)
            {
                names=fields.Keys.ToArray();
                if(names.Length==0)throw new FormatException("The first object needs at least one field.");
                for(int j=0;j<names.Length;j++){if(j>0)output.Append(',');Write(names[j]);}
            }
            output.Append("\r\n");
            if(fields.Count!=names.Length)throw new FormatException($"Row {row} has different fields.");
            for(int j=0;j<names.Length;j++)
            {
                if(!fields.TryGetValue(names[j],out var value))throw new FormatException($"Row {row} has different fields.");
                if(j>0)output.Append(',');
                Write(value);
            }
        }
        return output.ToString();
    }
}
