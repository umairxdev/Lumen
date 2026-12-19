using System.Text.Json;
using System.IO;
using Lumen.Core;
namespace Lumen.Windows;

public sealed record McpDraft(string Name,string Program,string Script)
{
    public const int Limit=512*1024;
    // Parse only. Never resolve commands on PATH, read referenced files, or start discovery here.
    public static (McpDraft[] Drafts,int Skipped) Parse(byte[] bytes)
    {
        if(bytes.Length>Limit)throw new FormatException("Choose a configuration up to 512 KiB.");
        using var doc=JsonDocument.Parse(bytes.AsMemory(bytes.AsSpan().StartsWith(new byte[]{239,187,191})?3:0),
            new JsonDocumentOptions{MaxDepth=16,AllowDuplicateProperties=false});
        var root=doc.RootElement;
        if(root.ValueKind!=JsonValueKind.Object || !root.TryGetProperty("mcpServers",out var servers) ||
           servers.ValueKind!=JsonValueKind.Object)throw new FormatException("Choose a JSON file with an mcpServers object.");
        List<McpDraft> drafts=[];
        int skipped=0;
        foreach(var server in servers.EnumerateObject())
        {
            if(drafts.Count+skipped>=128)throw new FormatException("Import up to 128 servers at once.");
            var entry=server.Value;
            if(!Manifest.Title(server.Name) || entry.ValueKind!=JsonValueKind.Object ||
                entry.EnumerateObject().Any(p=>p.Name is not ("command" or "args" or "type")) ||
                entry.TryGetProperty("type",out var type) && (type.ValueKind!=JsonValueKind.String || type.GetString()!="stdio") ||
                !entry.TryGetProperty("command",out var command) || !LocalPath(command,[".exe"]))
                {skipped++;continue;}
            string script="";
            if(entry.TryGetProperty("args",out var args))
            {
                if(args.ValueKind!=JsonValueKind.Array || args.GetArrayLength()>1 ||
                    args.GetArrayLength()==1 && !LocalPath(args[0],[".py",".js",".mjs"])) {skipped++;continue;}
                if(args.GetArrayLength()==1)script=args[0].GetString()!;
            }
            drafts.Add(new(server.Name,command.GetString()!,script));
        }
        return (drafts.ToArray(),skipped);
    }
    static bool LocalPath(JsonElement value,string[] extensions)
    {
        if(value.ValueKind!=JsonValueKind.String || value.GetString() is not {Length:>=4 and <=1024} path ||
           !char.IsAsciiLetter(path[0]) || path[1]!=':' || path[2] is not ('\\' or '/') ||
           path[2..].Contains(':') || path.Any(char.IsControl) || path.IndexOfAny(Path.GetInvalidPathChars())>=0)return false;
        return extensions.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase);
    }
}
