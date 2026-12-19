using System.Text;
using System.Text.Json;

namespace Lumen.Core;

/// <summary>Deliberately small MCP schema subset mapped to the same typed controls as local extensions.</summary>
public sealed record McpTool(string Name,Argument[] Fields)
{
    public static bool ValidName(string? id)=>id is {Length:>=1 and <=96} &&
        id.All(c=>char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.');

    public static McpTool? From(JsonElement item)
    {
        if(item.ValueKind!=JsonValueKind.Object || !item.TryGetProperty("name",out var name) ||
            name.ValueKind!=JsonValueKind.String || !ValidName(name.GetString()) ||
            !item.TryGetProperty("inputSchema",out var schema) || schema.ValueKind!=JsonValueKind.Object ||
            schema.EnumerateObject().Any(p=>p.Name is not ("type" or "properties" or "required" or "title" or "description" or "$schema" or "additionalProperties")) ||
            !schema.TryGetProperty("type",out var type) || type.ValueKind!=JsonValueKind.String || type.GetString()!="object" ||
            schema.TryGetProperty("additionalProperties",out var extra) && extra.ValueKind is not (JsonValueKind.True or JsonValueKind.False))return null;
        var required=new HashSet<string>();
        if(schema.TryGetProperty("required",out var names))
        {
            if(names.ValueKind!=JsonValueKind.Array)return null;
            foreach(var key in names.EnumerateArray())
                if(key.ValueKind!=JsonValueKind.String || !required.Add(key.GetString()!))return null;
        }
        List<Argument> fields=[];
        if(schema.TryGetProperty("properties",out var properties))
        {
            if(properties.ValueKind!=JsonValueKind.Object)return null;
            foreach(var prop in properties.EnumerateObject())
            {
                if(!Manifest.Key(prop.Name) || prop.Value.ValueKind!=JsonValueKind.Object ||
                    prop.Value.EnumerateObject().Any(v=>v.Name is not ("type" or "title" or "description" or "enum")) ||
                    !prop.Value.TryGetProperty("type",out var t) || t.ValueKind!=JsonValueKind.String)return null;
                string mapped=t.GetString() switch{"string"=>"text","integer"=>"integer","boolean"=>"flag",_=>""};
                if(mapped=="")return null;
                string[]? choices=null;
                if(prop.Value.TryGetProperty("enum",out var allowed))
                {
                    if(mapped!="text" || allowed.ValueKind!=JsonValueKind.Array || allowed.EnumerateArray().Any(x=>x.ValueKind!=JsonValueKind.String))return null;
                    mapped="choice";
                    choices=allowed.EnumerateArray().Select(x=>x.GetString()!).ToArray();
                }
                fields.Add(new(prop.Name,prop.Name,mapped,Required:required.Remove(prop.Name),Options:choices));
            }
        }
        if(required.Count!=0)return null;
        try{Manifest.Fields([..fields]);}
        catch(FormatException){return null;}
        return new(name.GetString()!,[..fields]);
    }

    public Dictionary<string,object> Typed(Dictionary<string,string> supplied)
    {
        var valid=Manifest.Read(Fields,supplied);
        var data=new Dictionary<string,object>();
        foreach(var field in Fields)
        {
            string value=valid[field.Name];
            if(value=="" && !field.Required)continue;
            data.Add(field.Name,field.Type switch {
                "integer"=>long.Parse(value,System.Globalization.CultureInfo.InvariantCulture),
                "flag"=>bool.Parse(value),
                _=>value
            });
        }
        return data;
    }
}

public sealed class McpSession(TextReader reader,TextWriter writer)
{
    const int MaxFrame=262144;
    const string Version="2025-11-25";
    readonly char[] buffer=new char[4096];
    int offset,length,id;
    async Task<JsonElement> Frame(CancellationToken token)
    {
        var text=new StringBuilder();
        while(true)
        {
            if(offset==length)
            {
                offset=0;
                length=await reader.ReadAsync(buffer.AsMemory(),token).ConfigureAwait(false);
                if(length==0)throw new InvalidDataException("MCP server closed the connection.");
            }
            int lf=Array.IndexOf(buffer,'\n',offset,length-offset);
            int count=(lf<0?length:lf)-offset;
            if(text.Length+count>MaxFrame)throw new InvalidDataException("MCP response too large.");
            text.Append(buffer,offset,count);
            offset+=count;
            if(lf<0)continue;
            offset++;
            using var doc=JsonDocument.Parse(text.ToString(),new JsonDocumentOptions{MaxDepth=16,AllowDuplicateProperties=false});
            return doc.RootElement.Clone();
        }
    }
    async Task Send(object message,CancellationToken token)
    {
        var data=JsonSerializer.Serialize(message);
        if(data.Length>MaxFrame)throw new FormatException("MCP request too large.");
        await writer.WriteLineAsync(data.AsMemory(),token).ConfigureAwait(false);
        await writer.FlushAsync(token).ConfigureAwait(false);
    }
    async Task<JsonElement> Request(string method,object input,CancellationToken token)
    {
        await Send(new{jsonrpc="2.0",id=++id,method,@params=input},token).ConfigureAwait(false);
        for(int n=0;n<32;n++)
        {
            var message=await Frame(token).ConfigureAwait(false);
            if(message.ValueKind!=JsonValueKind.Object || !message.TryGetProperty("jsonrpc",out var proto) || proto.GetString()!="2.0")break;
            bool hasId=message.TryGetProperty("id",out var response);
            if(message.TryGetProperty("method",out var serverMethod))
            {
                if(!hasId || response.ValueKind==JsonValueKind.Null)continue;
                if(serverMethod.GetString()!="ping")throw new InvalidOperationException("MCP server requested an unsupported client operation.");
                await Send(new{jsonrpc="2.0",id=response,result=new{}},token).ConfigureAwait(false);
                continue;
            }
            if(!hasId || response.ValueKind!=JsonValueKind.Number || !response.TryGetInt32(out var seq) || seq!=id)break;
            if(message.TryGetProperty("error",out var err))
            {
                string detail=err.ValueKind==JsonValueKind.Object && err.TryGetProperty("message",out var msg) && msg.ValueKind==JsonValueKind.String
                    ? msg.GetString()! : "";
                if(detail.Length>240)detail=detail[..240]+"…";
                throw new InvalidOperationException(detail==""?"The MCP server rejected the request.":"MCP server error: "+detail);
            }
            if(message.TryGetProperty("result",out var data) && data.ValueKind==JsonValueKind.Object)return data;
            break;
        }
        throw new InvalidDataException("Invalid MCP response.");
    }

    public async Task<McpTool[]> Discover(CancellationToken token)
    {
        var hello=await Request("initialize",new{protocolVersion=Version,capabilities=new{},
            clientInfo=new{name=Brand.Name,version=typeof(McpSession).Assembly.GetName().Version!.ToString()}},token).ConfigureAwait(false);
        if(hello.GetProperty("protocolVersion").GetString() is not (Version or "2025-06-18" or "2025-03-26" or "2024-11-05") ||
            !hello.GetProperty("capabilities").TryGetProperty("tools",out var capability) || capability.ValueKind!=JsonValueKind.Object)
            throw new NotSupportedException("Unsupported MCP version or missing tools capability.");
        await Send(new{jsonrpc="2.0",method="notifications/initialized"},token).ConfigureAwait(false);
        List<McpTool> tools=[];
        string? cursor=null;
        for(int page=0;page<8;page++)
        {
            var response=await Request("tools/list",cursor==null?new{}:new{cursor},token).ConfigureAwait(false);
            foreach(var entry in response.GetProperty("tools").EnumerateArray())
            {
                var tool=McpTool.From(entry);
                if(tool==null)continue;
                if(tools.Count>=128 || tools.Any(x=>x.Name==tool.Name))throw new InvalidDataException("Invalid MCP tool list.");
                tools.Add(tool);
            }
            if(!response.TryGetProperty("nextCursor",out var next) || next.ValueKind==JsonValueKind.Null)return [..tools];
            cursor=next.GetString();
            if(cursor is not {Length:>=1 and <=4096})break;
        }
        throw new InvalidDataException("MCP discovery exceeded its page limit.");
    }

    static bool SameTool(McpTool a,McpTool b)
    {
        if(a.Name!=b.Name || a.Fields.Length!=b.Fields.Length)return false;
        for(int i=0;i<a.Fields.Length;i++)
        {
            var x=a.Fields[i];var y=b.Fields[i];
            if(x.Name!=y.Name || x.Label!=y.Label || x.Type!=y.Type || x.Required!=y.Required ||
                (x.Options==null)!=(y.Options==null) || x.Options!=null && !x.Options.SequenceEqual(y.Options!))
                return false;
        }
        return true;
    }

    public async Task<string> Execute(McpTool expected,Dictionary<string,string> fields,CancellationToken token)
    {
        var tools=await Discover(token).ConfigureAwait(false);
        var current=tools.SingleOrDefault(x=>x.Name==expected.Name);
        if(current==null || !SameTool(current,expected))
            throw new InvalidOperationException("The tool definition changed. Reconnect the MCP server.");
        var reply=await Request("tools/call",new{name=expected.Name,arguments=current.Typed(fields)},token).ConfigureAwait(false);
        var result=new StringBuilder();
        if(reply.TryGetProperty("content",out var content) && content.ValueKind==JsonValueKind.Array)
        {
            foreach(var part in content.EnumerateArray())
            {
                if(part.ValueKind!=JsonValueKind.Object || !part.TryGetProperty("type",out var partType))continue;
                if(partType.GetString()=="text" && part.TryGetProperty("text",out var textVal) && textVal.ValueKind==JsonValueKind.String)
                {
                    result.AppendLine(textVal.GetString());
                    if(result.Length>65536)throw new InvalidDataException("MCP text output too large.");
                }
                else if(reply.TryGetProperty("isError",out var errFlag) && errFlag.ValueKind!=JsonValueKind.False) continue;
                else throw new NotSupportedException("Only MCP text output is supported.");
            }
        }
        if(reply.TryGetProperty("isError",out var flag) && flag.ValueKind!=JsonValueKind.False)
        {
            string msg=result.ToString().Trim();
            if(msg.Length>320)msg=msg[..320]+"…";
            throw new InvalidOperationException(msg==""?"MCP tool reported a failure.":"MCP tool failed: "+msg);
        }
        return result.ToString().TrimEnd();
    }
}
