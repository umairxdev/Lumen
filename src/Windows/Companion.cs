using System.IO;
using System.IO.Pipes;
using System.Text.Json;
using Lumen.Core;

namespace Lumen.Windows;

public static class Companion
{
    public static bool Parse(string text,out string scope,out string query)
    {
        int i=text.IndexOf(' ');
        scope=i<=0?"":text[..i].ToLowerInvariant();
        query=i<=0?"":text[(i+1)..];
        return scope is "tab" or "bookmark" or "history";
    }
    public static async Task<Match[]> Query(string scope,string query,string? open,CancellationToken token)
    {
        if(scope is not ("tab" or "bookmark" or "history") || query.Length>512)throw new InvalidDataException("Invalid browser request.");
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(2800);
        var cancel=timeout.Token;
        using var pipe=new NamedPipeClientStream(".","Lumen.Browser.v1",PipeDirection.InOut,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(600,cancel).ConfigureAwait(false);
        var id=Guid.NewGuid().ToString("N");
        var payload=JsonSerializer.SerializeToUtf8Bytes(new { id,scope,query,open });
        await pipe.WriteAsync(BitConverter.GetBytes(payload.Length),cancel).ConfigureAwait(false);
        await pipe.WriteAsync(payload,cancel).ConfigureAwait(false);
        await pipe.FlushAsync(cancel).ConfigureAwait(false);
        byte[] header=new byte[4];
        await pipe.ReadExactlyAsync(header,cancel).ConfigureAwait(false);
        int length=BitConverter.ToInt32(header);
        if(length is <2 or >524288)throw new InvalidDataException();
        var bytes=new byte[length];
        await pipe.ReadExactlyAsync(bytes,cancel).ConfigureAwait(false);
        using var response=JsonDocument.Parse(bytes);
        var root=response.RootElement;
        if(root.GetProperty("id").GetString()!=id)throw new InvalidDataException("Browser response expired.");
        if(root.TryGetProperty("error",out var error))throw new InvalidOperationException(error.GetString());
        return root.GetProperty("items").EnumerateArray().Take(48).Select((x,i)=>
        {
            string title=x.GetProperty("title").GetString()!,url=x.GetProperty("url").GetString()!,key=x.GetProperty("key").GetString()!;
            return new Match(new("browser:"+key,Kind.Link,title,key,url,null,"browser:"+scope),1800-i,[]);
        }).ToArray();
    }
}
