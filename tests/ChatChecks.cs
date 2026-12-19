using Lumen.Core;
using Lumen.Windows;
using System.Diagnostics;
using System.Net;
using System.Text;

static class ChatChecks
{
    class TestService(bool remote=false):HttpMessageHandler
    {
        public List<Uri> Targets=[];
        public string LastBody="";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            var target=request.RequestUri!;Targets.Add(target);
            var payload=target.AbsolutePath switch
            {
                "/api/tags"=>"""{"models":[{"name":"tiny:latest"},{"name":"example-cloud"},{"name":"hosted","remote_host":"https://example.org"}]}""",
                "/api/show" when remote=>"""{"remote_host":"https://example.org","model_info":{"format":"gguf"}}""",
                "/api/show"=>"""{"model_info":{"general.architecture":"tiny"}}""",
                "/api/chat"=>"{\"message\":{\"content\":\"hello \"},\"done\":false}\n{\"message\":{\"content\":\"world\"},\"done\":true}\n",
                "/chat/stream"=>"{\"text\":\"Yes\",\"done\":true}\n",
                _=>"data: {\"choices\":[{\"delta\":{\"content\":\"Testing\"}}]}\n\ndata: [DONE]\n\n"
            };
            if(request.Content!=null)LastBody=await request.Content.ReadAsStringAsync(token);
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(payload)};
        }
    }
    public static async Task Run(Action<bool,string> check,bool integration)
    {
        string secret="secret-synthetic-test2026";
        var memory=new MemoryProfile(true,secret,"test");
        var turns=Messages.Prepare(Prompt.BuiltIn[0],"Say hello.","",[],memory,true);
        check(!Messages.Display(turns).Contains(secret),"temporary prompt excludes profile and memory");
        var target=ModelTarget.Ollama("tiny:latest");
        var online=new ModelTarget("hosted","Example","demo","https://example.org/v1/chat/completions");
        async Task<string> Collect(ModelTarget provider,bool offline,bool allowed,TestService handler)
        {
            var result=new StringBuilder();
            await foreach(string s in ChatClient.Stream(provider,turns,offline,allowed,null,default,handler))result.Append(s);
            return result.ToString();
        }
        check((await ChatClient.OllamaModels(default,new TestService())).Single()==target,"only local Ollama tags shown");
        var local=new ModelTarget("worker","fixture","local","http://127.0.0.1:4000/v1/chat/completions");
        var precise=new TestService();
        await foreach(var _ in ChatClient.Stream(local,turns,true,false,null,default,precise,precise:true)){}
        check(precise.LastBody.Contains("\"temperature\":0"),"precise mode requests zero temperature locally");
        var handler=new TestService();
        check(await Collect(target,true,false,handler)=="hello world" && handler.Targets.Count==2 && handler.Targets.All(x=>x.IsLoopback),"Ollama streaming is loopback only");
        var remote=new TestService(true);
        try{await Collect(target,true,false,remote);check(false,"remote tag");}
        catch(InvalidOperationException){check(remote.Targets.Count==1 && remote.Targets[0].AbsolutePath=="/api/show","refuse remote Ollama model before prompt");}
        foreach(var (offline,allowed) in new[]{(true,false),(false,false),(true,true)})
        {
            var blocked=new TestService();
            try{await Collect(online,offline,allowed,blocked);check(false,"remote");}
            catch(InvalidOperationException){check(blocked.Targets.Count==0,"no hosted request without online mode and explicit approval");}
        }
        check(await Collect(online,false,true,new TestService())=="Testing","hosted SSE with explicit approval stub");
        check(await Collect(online with{Kind="custom",Address="https://example.org/chat/stream"},false,true,new TestService())=="Yes","custom stream stub");
        var temp=Directory.CreateTempSubdirectory("Lumen-chat-");
        try
        {
            var chats=new Conversations(temp.FullName);
            var record=new Conversation(Guid.NewGuid().ToString("N"),"Work",secret,"sample",1,[new("user",secret)]);
            chats.Save(record,true);
            check(!temp.EnumerateFileSystemInfos().Any(),"temporary chat leaves no record");
            chats.Save(record,false);chats.Remember(memory);
            check(chats.List(default).Rows.Single().Id==record.Id && chats.Open(record.Id).Messages.Single().Content==secret && chats.Memory()==memory &&
                Directory.EnumerateFiles(temp.FullName,"*",SearchOption.AllDirectories).All(x=>!Encoding.UTF8.GetString(File.ReadAllBytes(x)).Contains(secret)),"protected chats and profile storage");
            chats.Remember(null);chats.Remove(record.Id);
            check(chats.List(default).Rows.Count==0 && !chats.Memory().Enabled,"clear chat and memory");
            if(!integration)return;
            string root=Path.GetFullPath(".tools/local");
            var source=ModelStore.Options.Single(x=>x.Name.StartsWith("SmolLM"));
            await using var input=File.OpenRead(Path.Combine(root,"smol.gguf"));
            var model=await ModelStore.Import(temp.FullName,source.Name,source.Kind,source.License,input,input.Length,source.Sha256,null,default);
            string engine=Path.Combine(root,"llama","llama-server.exe");
            if(File.Exists(Path.Combine(root,"llama.zip")))
            {
                await using var zip=File.OpenRead(Path.Combine(root,"llama.zip"));
                engine=await EnginePackages.Import(temp.FullName,EnginePackages.Llama,zip,null,default);
                check(EnginePackages.Managed(temp.FullName,engine,EnginePackages.Llama) && File.Exists(engine),"verified llama.cpp runtime import");
            }
            var settings=new ModelSettings {Installed=[model],Llama=engine};
            var gguf=new ModelTarget("gguf",model.Name,model.Id);
            int chunks=0;long peak=0;
            Process? child=null;
            void Observe(int pid)=>child=Process.GetProcessById(pid);
            var clock=Stopwatch.StartNew();
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(120));
            var question=new Talk[]{new("user","Reply with one greeting in English.")};
            await foreach(var text in LocalInference.Stream(temp.FullName,settings,gguf,question,true,false,deadline.Token,Observe))
            {
                if(chunks++==0)Console.WriteLine("llama.cpp startup to first text "+clock.ElapsedMilliseconds+" ms");
                if(child!=null){child.Refresh();peak=Math.Max(peak,child.WorkingSet64);}
            }
            Console.WriteLine($"llama.cpp completion {clock.ElapsedMilliseconds} ms, {chunks} text frames, sampled model working set {peak} bytes");
            check(chunks>0 && child?.HasExited==true,"local GGUF streaming and worker unload");child?.Dispose();
            using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(30));
            bool stopped=false;
            try
            {
                await foreach(var text in LocalInference.Stream(temp.FullName,settings,gguf,[new("user","List the names of twenty places.")],true,false,stop.Token,Observe))
                {
                    stop.Cancel();
                    stopped=true;
                }
            }
            catch(Exception e) when(stop.IsCancellationRequested && e is OperationCanceledException or IOException or InvalidOperationException){}
            check(stopped && child?.HasExited==true,"Stop releases the inference process");child?.Dispose();
        }
        finally {temp.Delete(true);}
    }
}
