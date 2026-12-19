using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Lumen.Core;

namespace Lumen.Windows;

public sealed record McpHost(string Id,string Name,string Executable,string Script,string ProgramDigest,string ScriptDigest,McpTool[] Tools)
{
    public void Validate()
    {
        static bool Digest(string s)=>s is {Length:64} && s.All(char.IsAsciiHexDigit);
        if(!Guid.TryParseExact(Id,"N",out _) || !Manifest.Title(Name) || !Apps.Local(Executable) ||
            !Executable.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) || !Digest(ProgramDigest) ||
            Script==null || Script!="" && (!Apps.Local(Script) || Path.GetExtension(Script).ToLowerInvariant() is not (".js" or ".py" or ".mjs") || !Digest(ScriptDigest)) ||
            Tools is not {Length:<=128} || Tools.Any(x=>x==null || !McpTool.ValidName(x.Name)) ||
            Tools.DistinctBy(x=>x.Name).Count()!=Tools.Length)throw new FormatException("Invalid local MCP server.");
        foreach(var t in Tools)Manifest.Fields(t.Fields);
    }

    [JsonIgnore] public string Target=>Executable+(Script==""?"":"\n"+Script);

    public IEnumerable<AssistantTool> Commands()
    {
        foreach(var t in Tools)
            yield return new("mcp:"+Id+"/"+t.Name,Name+" · "+t.Name,
                "Run local MCP code with your Windows permissions. It can read files, modify data or use your network.\n\n"+Target,
                ToolEffect.Server,t.Fields);
    }

    static async Task<string> Digest(string path,CancellationToken token)
    {
        if(!Apps.Local(path) || !File.Exists(path))throw new FileNotFoundException("Choose a local server file.");
        await using var input=File.OpenRead(path);
        if(input.Length is 0 or >536870912)throw new FormatException("Server file has an unsupported size.");
        return Convert.ToHexString(await SHA256.HashDataAsync(input,token).ConfigureAwait(false));
    }

    public static Task<McpHost> Identify(string name,string executable,string script,CancellationToken token)=>Task.Run(async ()=>{
        var id=Guid.NewGuid().ToString("N");
        var config=new McpHost(id,name.Trim(),executable,script,await Digest(executable,token),
            script==""?"":await Digest(script,token),[]);
        config.Validate();
        return config;
    },token);

    public async Task<McpHost> Discover(bool approved,bool offline,CancellationToken token)
    {
        var tools=await Run(approved,offline,(session,ct)=>session.Discover(ct),token);
        if(tools.Length==0)throw new NotSupportedException("No compatible text tools were found.");
        return this with{Tools=tools};
    }

    public Task<string> Invoke(string command,Dictionary<string,string> values,bool approved,bool offline,CancellationToken token)
    {
        var tool=Tools.Single(x=>x.Name==command);
        tool.Typed(values);
        return Run(approved,offline,(session,ct)=>session.Execute(tool,values,ct),token);
    }

    async Task<T> Run<T>(bool approved,bool offline,Func<McpSession,CancellationToken,Task<T>> action,CancellationToken token)
    {
        if(!approved || offline)throw new UnauthorizedAccessException("Local MCP programs require review and are unavailable in strict offline mode.");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(25));
        var cancel=deadline.Token;
        try
        {
            return await Task.Run(async ()=>{
                Validate();
                if(File.GetAttributes(Executable).HasFlag(FileAttributes.ReparsePoint) ||
                    Script.Length>0 && File.GetAttributes(Script).HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidDataException("MCP server path cannot be a link or reparse point.");
                // Keep the checked files open without write/delete sharing until the process has stopped.
                using var program=File.OpenRead(Executable);
                using var script=Script.Length==0?null:File.OpenRead(Script);
                if(await Digest(Executable,cancel)!=ProgramDigest || script!=null && await Digest(Script,cancel)!=ScriptDigest)
                    throw new InvalidDataException("Server files changed. Review and reconnect the program.");
                var info=LocalProcess.StartInfo(Executable,Path.GetDirectoryName(Script==""?Executable:Script)!);
                if(Script!="")info.ArgumentList.Add(Script);
                info.StandardOutputEncoding=new UTF8Encoding(false,true);
                info.Environment["PYTHONUTF8"]="1";
                cancel.ThrowIfCancellationRequested();
                using var process=new Process{StartInfo=info};
                if(!process.Start())throw new IOException("Could not start the server.");
                void Stop()
                {
                    try{if(!process.HasExited)process.Kill(true);}
                    catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException){}
                }
                using var interrupt=cancel.Register(Stop);
                var stderrBuf=new StringBuilder();
                var errors=Task.Run(async ()=>{
                    char[] buf=new char[1024];
                    while(true)
                    {
                        int n=await process.StandardError.ReadAsync(buf.AsMemory(),cancel).ConfigureAwait(false);
                        if(n==0)break;
                        if(stderrBuf.Length<2048)stderrBuf.Append(buf,0,Math.Min(n,2048-stderrBuf.Length));
                    }
                },cancel);
                try
                {
                    process.StandardInput.NewLine="\n";
                    var session=new McpSession(process.StandardOutput,process.StandardInput);
                    return await action(session,cancel).WaitAsync(cancel).ConfigureAwait(false);
                }
                catch(InvalidDataException e) when(stderrBuf.Length>0)
                {
                    string err=stderrBuf.ToString().Trim();
                    if(err.Length>300)err=err[..300]+"…";
                    throw new InvalidDataException(e.Message+" "+err,e);
                }
                finally
                {
                    try
                    {
                        process.StandardInput.Close();
                        await process.WaitForExitAsync(cancel).WaitAsync(TimeSpan.FromMilliseconds(350)).ConfigureAwait(false);
                    }
                    catch(Exception e)when(e is TimeoutException or OperationCanceledException or IOException){}
                    finally{Stop();}
                    try{await errors.WaitAsync(TimeSpan.FromMilliseconds(200)).ConfigureAwait(false);}
                    catch(Exception e)when(e is TimeoutException or OperationCanceledException or IOException){}
                }
            },cancel).ConfigureAwait(false);
        }
        catch(Exception)when(cancel.IsCancellationRequested)
        {
            token.ThrowIfCancellationRequested();
            throw new TimeoutException("MCP server timed out.");
        }
    }
}
