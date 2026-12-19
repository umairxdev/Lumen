using Lumen.Core;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

namespace Lumen.Windows;

public static class LocalInference
{
    // A job is a single user-initiated response, independent of the warm search path.
    public static async IAsyncEnumerable<string> Stream(string root,ModelSettings models,ModelTarget selection,Talk[] turns,
        bool offline,bool approved,[EnumeratorCancellation]CancellationToken token,Action<int>? started=null)
    {
        if(selection.Kind!="gguf")
        {
            if(selection.Kind is not ("hosted" or "custom" or "ollama"))throw new InvalidDataException("Unknown model provider.");
            var address=selection.Endpoint(offline,approved);
            string? key=selection.Online?Credentials.Get(address):null;
            await foreach(var text in ChatClient.Stream(selection,turns,offline,approved,key,token).ConfigureAwait(false))yield return text;
            yield break;
        }
        token.ThrowIfCancellationRequested();
        var model=models.Installed.SingleOrDefault(m=>m.Id==selection.Model && m.Kind=="GGUF")??throw new InvalidOperationException("Model missing. Import a GGUF file first.");
        string path=model.PathTo(root);
        if(!File.Exists(path) || new FileInfo(path).Length!=model.Size || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("The local model changed or is missing. Import it again.");
        var exe=models.Llama;
        if(string.IsNullOrEmpty(exe))throw new InvalidOperationException("Choose llama-server.exe in Manage Local Models.");
        int port;
        using(var local=new TcpListener(IPAddress.Loopback,0))
        {
            local.Start();
            port=((IPEndPoint)local.LocalEndpoint).Port;
        }
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        string addressBase="http://127.0.0.1:"+port;
        var info=LocalProcess.StartInfo(exe,Path.GetDirectoryName(exe)??"");
        info.Environment["LLAMA_API_KEY"]=secret;
        foreach(var arg in new[]{"--host","127.0.0.1","--port",port.ToString(),"-m",path,"--alias","lumen-local",
            "--offline","--no-webui","--no-slots","--log-disable","--no-warmup","--no-cache-prompt","--no-context-shift",
            "-ngl","0","-np","1","-c","4096","-t",Math.Min(Math.Max(1,Environment.ProcessorCount/2),8).ToString()})info.ArgumentList.Add(arg);
        using var worker=Process.Start(info)??throw new IOException("Could not start llama.cpp.");
        void End()
        {
            try{if(!worker.HasExited)worker.Kill(true);}
            catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException){}
        }
        using var registration=token.Register(End);
        Task? stdout=null,stderr=null;
        try
        {
            started?.Invoke(worker.Id);
            worker.StandardInput.Close();
            stdout=worker.StandardOutput.BaseStream.CopyToAsync(System.IO.Stream.Null,token);
            stderr=worker.StandardError.BaseStream.CopyToAsync(System.IO.Stream.Null,token);
            using var wait=CancellationTokenSource.CreateLinkedTokenSource(token);
            wait.CancelAfter(TimeSpan.FromMinutes(2));
            using var client=ChatClient.Client();
            client.DefaultRequestHeaders.Authorization=new("Bearer",secret);
            while(true)
            {
                if(worker.HasExited)throw new InvalidOperationException("llama.cpp closed during startup. Check your model, memory and server version.");
                try
                {
                    using var response=await client.GetAsync(addressBase+"/health",wait.Token).ConfigureAwait(false);
                    if(response.IsSuccessStatusCode)break;
                }
                catch(HttpRequestException){ }
                await Task.Delay(100,wait.Token).ConfigureAwait(false);
            }
            if(worker.HasExited)throw new IOException("Model process closed.");
            var target=new ModelTarget("worker",model.Name,"lumen-local",addressBase+"/v1/chat/completions");
            await foreach(var text in ChatClient.Stream(target,turns,true,false,secret,token,precise:models.PreciseReplies).ConfigureAwait(false))yield return text;
        }
        finally
        {
            End();
            try{await worker.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4)).ConfigureAwait(false);}catch(Exception){}
            if(stdout!=null)try{await stdout.WaitAsync(TimeSpan.FromMilliseconds(200)).ConfigureAwait(false);}catch(Exception){}
            if(stderr!=null)try{await stderr.WaitAsync(TimeSpan.FromMilliseconds(200)).ConfigureAwait(false);}catch(Exception){}
        }
    }
}
