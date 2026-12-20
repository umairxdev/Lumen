using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using Lumen.Core;

namespace Lumen.Windows;

public static class LocalProcess
{
    // Consumers pass individually validated file names and arguments. ShellExecute is always off.
    public static ProcessStartInfo StartInfo(string executable,string directory,bool inherit=false)
    {
        if(!Apps.Local(executable) || !File.Exists(executable) || !executable.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) ||
            File.GetAttributes(executable).HasFlag(FileAttributes.ReparsePoint))
            throw new FileNotFoundException("Choose an installed local executable.");
        var info=new ProcessStartInfo(executable) {WorkingDirectory=directory,UseShellExecute=false,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true,
            StandardOutputEncoding=new UTF8Encoding(false),StandardErrorEncoding=new UTF8Encoding(false),StandardInputEncoding=new UTF8Encoding(false)};
        if(!inherit)
        {
            info.Environment.Clear();
            foreach(var name in new[]{"SystemRoot","windir","TEMP","TMP","USERPROFILE","LOCALAPPDATA","APPDATA","PROGRAMDATA","ProgramFiles","ProgramFiles(x86)","ComSpec","SystemDrive","PROCESSOR_ARCHITECTURE"})
                if(Environment.GetEnvironmentVariable(name) is string value)info.Environment[name]=value;
            info.Environment["PATH"]=Environment.SystemDirectory+";"+Path.GetDirectoryName(executable);
        }
        else
        {
            foreach(var key in info.Environment.Keys.Where(k=>k.StartsWith("LUMEN_",StringComparison.OrdinalIgnoreCase)).ToArray())info.Environment.Remove(key);
        }
        return info;
    }
    public static async Task<string> Run(ProcessStartInfo info,string input,TimeSpan timeout,CancellationToken token,
        int maxChars=262144,IProgress<string>? stream=null,byte[]? binary=null)
    {
        token.ThrowIfCancellationRequested();
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(timeout);
        var cancel=deadline.Token;
        using var process=new Process {StartInfo=info};
        if(!process.Start())throw new IOException("Could not start the command.");
        void End()
        {
            try {if(!process.HasExited)process.Kill(true);}catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException){}
        }
        using var stop=cancel.Register(End);
        async Task<string> Drain(StreamReader reader,int limit,bool killOnOverflow,IProgress<string>? feed=null)
        {
            var result=new StringBuilder();
            char[] buffer=new char[4096];
            while(true)
            {
                int n=await reader.ReadAsync(buffer.AsMemory(),cancel).ConfigureAwait(false);
                if(n==0)break;
                if(result.Length+n>limit)
                {
                    if(killOnOverflow){End();throw new InvalidDataException("Worker output exceeded its size limit.");}
                    int take=Math.Max(0,limit-result.Length);
                    if(take>0)result.Append(buffer,0,take);
                    continue;
                }
                result.Append(buffer,0,n);
                feed?.Report(new string(buffer,0,n));
            }
            return result.ToString();
        }
        try
        {
            var stdout=Drain(process.StandardOutput,maxChars,true,stream);
            var stderr=Drain(process.StandardError,32768,false);
            try
            {
                if(binary!=null)await process.StandardInput.BaseStream.WriteAsync(binary,cancel).ConfigureAwait(false);
                else if(input.Length>0)await process.StandardInput.WriteLineAsync(input.AsMemory(),cancel).ConfigureAwait(false);
                process.StandardInput.Close();
            }
            catch(IOException){ }
            await Task.WhenAll(stdout,stderr,process.WaitForExitAsync(cancel)).WaitAsync(cancel).ConfigureAwait(false);
            if(process.ExitCode!=0)
            {
                string problem=(await stderr).Trim();
                if(problem.Length>2048)problem=problem[..2048]+"…";
                throw new InvalidOperationException("Command exited with status "+process.ExitCode+". "+problem);
            }
            return await stdout;
        }
        catch(Exception)when(cancel.IsCancellationRequested)
        {
            End();
            token.ThrowIfCancellationRequested();
            throw new TimeoutException("Command timed out.");
        }
        finally {End();}
    }
}

public static class CommandHost
{
    public static Task<CommandResult> Invoke(string root,Addon addon,AddonCommand command,Dictionary<string,string> inputs,bool offline,CancellationToken token)
        =>Task.Run(async ()=>
        {
            if(!addon.Enabled || !addon.Package.Commands.Contains(command))throw new InvalidOperationException("Disabled or unknown command.");
            if(offline && addon.Package.Permissions.Contains("network"))throw new InvalidOperationException("Strict offline mode is on.");
            token.ThrowIfCancellationRequested();
            addon.Verify(root);
            var args=Manifest.Read(command.Inputs,inputs);
            var settings=Manifest.Read(addon.Package.Settings??[],addon.Values);
            string dir=addon.DirectoryPath(root);
            string path=Path.Combine(dir,command.File);
            var exe=command.Runtime switch
            {
                "powershell"=>Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
                "python"=>addon.Python,
                "cmd"=>Path.Combine(Environment.SystemDirectory,"cmd.exe"),
                "native"=>path,
                _=>throw new InvalidOperationException("Unknown interpreter.")
            };
            if(command.Runtime=="python" && string.IsNullOrWhiteSpace(exe))throw new InvalidOperationException("Choose python.exe in extension settings.");
            var locks=new List<FileStream>(addon.Hashes.Count);
            try
            {
                foreach(string file in addon.Hashes.Keys)
                    locks.Add(new FileStream(Path.Combine(dir,file),FileMode.Open,FileAccess.Read,FileShare.Read));
                // Re-verify once handles are locked to prevent TOCTOU swap before launch.
                addon.Verify(root);
                var info=LocalProcess.StartInfo(exe,dir,addon.InheritEnvironment);
                void Add(params string[] values){foreach(var arg in values)info.ArgumentList.Add(arg);}
                // Only vetted literal script names go to CMD. Dynamic input never enters a command line or CMD env vars.
                if(command.Runtime=="cmd")Add("/d","/v:off","/q","/c",command.File);
                if(command.Runtime=="powershell")Add("-NoLogo","-NonInteractive","-NoProfile","-File",path);
                if(command.Runtime=="python")Add("-I","-B","-X","utf8",path);
                if(command.Runtime!="cmd")
                {
                    int envChars=0;
                    foreach(var (name,value) in args)
                    {
                        if(envChars+value.Length<=20000){info.Environment["LUMEN_ARG_"+name]=value;envChars+=value.Length+name.Length+10;}
                    }
                    foreach(var (name,value) in settings)
                    {
                        if(envChars+value.Length<=24000){info.Environment["LUMEN_SETTING_"+name]=value;envChars+=value.Length+name.Length+14;}
                    }
                }
                info.Environment["LUMEN_COMMAND"]=command.Id;
                info.Environment["LUMEN_OFFLINE"]=offline?"1":"0";
                var request=JsonSerializer.Serialize(new {api=1,command=command.Id,arguments=args,settings,offline});
                var output=await LocalProcess.Run(info,request,TimeSpan.FromSeconds(command.Timeout),token);
                return CommandResult.Read(command.Output,output);
            }
            finally { foreach(var stream in locks)stream.Dispose(); }
        },token);
}
