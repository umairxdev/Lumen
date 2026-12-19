using System.IO.Pipes;
using System.Text.Json;

if(args.Length==0 || !args[0].StartsWith("chrome-extension://",StringComparison.Ordinal)) return 2;
using var input=Console.OpenStandardInput();
using var output=Console.OpenStandardOutput();
using var done=new CancellationTokenSource();
var token=done.Token;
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
var answers=System.Threading.Channels.Channel.CreateBounded<byte[]>(4);
_ = Task.Run(async ()=>
{
    try { while(!token.IsCancellationRequested) await answers.Writer.WriteAsync(await Read(input,token),token); }
    catch(Exception) { done.Cancel(); }
});
try
{
    while(!token.IsCancellationRequested)
    {
        await using var pipe=new NamedPipeServerStream("Lumen.Browser.v1",PipeDirection.InOut,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.WaitForConnectionAsync(token);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(2500);
        try
        {
            var data=await Read(pipe,timeout.Token);
            using var request=JsonDocument.Parse(data);
            string? id=request.RootElement.GetProperty("id").GetString();
            if(!Guid.TryParseExact(id,"N",out _)) continue;
            await Write(output,data,timeout.Token);
            while(true)
            {
                var bytes=await answers.Reader.ReadAsync(timeout.Token);
                using var answer=JsonDocument.Parse(bytes);
                if(answer.RootElement.GetProperty("id").GetString()!=id)continue;
                await Write(pipe,bytes,timeout.Token);
                break;
            }
        }
        catch(Exception e) when(e is IOException or OperationCanceledException or JsonException or InvalidDataException){ }
    }
}
catch(OperationCanceledException){ }
catch(IOException){return 3;}
return 0;
