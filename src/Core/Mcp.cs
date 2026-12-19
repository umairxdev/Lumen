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
                if(!hasId)continue;
                if(serverMethod.GetString()!="ping")throw new InvalidOperationException("MCP server requested an unsupported client operation.");
                await Send(new{jsonrpc="2.0",id=response,result=new{}},token).ConfigureAwait(false);
                continue;
            }
            if(!hasId || response.ValueKind!=JsonValueKind.Number || !response.TryGetInt32(out var seq) || seq!=id)break;
            if(message.TryGetProperty("error",out _))throw new InvalidOperationException("The MCP server rejected the request.");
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

    public async Task<string> Execute(McpTool expected,Dictionary<string,string> fields,CancellationToken token)
    {
        var tools=await Discover(token).ConfigureAwait(false);
        var current=tools.SingleOrDefault(x=>x.Name==expected.Name);
        if(current==null || JsonSerializer.Serialize(current)!=JsonSerializer.Serialize(expected))
            throw new InvalidOperationException("The tool definition changed. Reconnect the MCP server.");
        var reply=await Request("tools/call",new{name=expected.Name,arguments=current.Typed(fields)},token).ConfigureAwait(false);
        if(reply.TryGetProperty("isError",out var flag) && flag.ValueKind!=JsonValueKind.False)
            throw new InvalidOperationException("MCP tool reported a failure.");
        var result=new StringBuilder();
        foreach(var part in reply.GetProperty("content").EnumerateArray())
        {
            if(part.GetProperty("type").GetString()!="text" || part.GetProperty("text").ValueKind!=JsonValueKind.String)
                throw new NotSupportedException("Only MCP text output is supported.");
            result.AppendLine(part.GetProperty("text").GetString());
            if(result.Length>65536)throw new InvalidDataException("MCP text output too large.");
        }
        return result.ToString().TrimEnd();
    }
}
