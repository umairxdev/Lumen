using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text.Json;

if(args.Length==0 || !args[0].StartsWith("chrome-extension://",StringComparison.Ordinal)) return 2;
using var input=Console.OpenStandardInput();
using var output=Console.OpenStandardOutput();
using var done=new CancellationTokenSource();
using var writeLock=new SemaphoreSlim(1,1);
var token=done.Token;
var pending=new ConcurrentDictionary<string,TaskCompletionSource<byte[]>>(StringComparer.Ordinal);

async Task<byte[]> Read(Stream source,CancellationToken ct)
{
    byte[] header=new byte[4];
    await source.ReadExactlyAsync(header,ct);
    int length=BitConverter.ToInt32(header);
    if(length is <2 or >524288)throw new InvalidDataException();
    byte[] data=new byte[length];
    await source.ReadExactlyAsync(data,ct);
    return data;
}
async Task Write(Stream stream,byte[] data,CancellationToken ct)
{
    await stream.WriteAsync(BitConverter.GetBytes(data.Length),ct);
    await stream.WriteAsync(data,ct);
    await stream.FlushAsync(ct);
}
static bool TryReadId(byte[] data,out string id)
{
    id="";
    try
    {
        using var doc=JsonDocument.Parse(data);
        if(doc.RootElement.ValueKind==JsonValueKind.Object &&
            doc.RootElement.TryGetProperty("id",out var prop) &&
            prop.ValueKind==JsonValueKind.String &&
            prop.GetString() is string s)
        {
            id=s;
            return true;
        }
    }
    catch(JsonException){ }
    return false;
}

_ = Task.Run(async ()=>
{
    try
    {
        while(!token.IsCancellationRequested)
        {
            var bytes=await Read(input,token);
            if(TryReadId(bytes,out var id) && pending.TryRemove(id,out var waiter))
                waiter.TrySetResult(bytes);
        }
    }
    catch(Exception)
    {
        done.Cancel();
        foreach(var item in pending.Values) item.TrySetCanceled();
    }
});

async Task HandleClient(NamedPipeServerStream pipe)
{
    await using (pipe)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(2500);
        string? requestId=null;
        try
        {
            var data=await Read(pipe,timeout.Token);
            if(!TryReadId(data,out var id) || !Guid.TryParseExact(id,"N",out _)) return;
            requestId=id;
            var waiter=new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            if(!pending.TryAdd(id,waiter)) return;
            await writeLock.WaitAsync(timeout.Token);
            try { await Write(output,data,timeout.Token); }
            finally { writeLock.Release(); }
            var reply=await waiter.Task.WaitAsync(timeout.Token);
            await Write(pipe,reply,timeout.Token);
        }
        catch(Exception e) when(e is IOException or OperationCanceledException or JsonException or InvalidDataException){ }
        finally
        {
            if(requestId!=null) pending.TryRemove(requestId,out _);
        }
    }
}

try
{
    while(!token.IsCancellationRequested)
    {
        var pipe=new NamedPipeServerStream("Lumen.Browser.v1",PipeDirection.InOut,4,PipeTransmissionMode.Byte,PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            await pipe.WaitForConnectionAsync(token);
        }
        catch
        {
            await pipe.DisposeAsync();
            throw;
        }
        _ = HandleClient(pipe);
    }
}
catch(OperationCanceledException){ }
catch(IOException){return 3;}
return 0;
