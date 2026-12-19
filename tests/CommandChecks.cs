using System.IO.Compression;
using System.Text;
using Lumen.Core;
using Lumen.Windows;

static class CommandChecks
{
    public static async Task Run(Action<bool,string> check)
    {
        var dir=Directory.CreateTempSubdirectory("Lumen-commands-");
        static AddonPackage Example(string name)
        {
            using var data=new MemoryStream();
            ZipFile.CreateFromDirectory(Path.GetFullPath("extensions/"+name),data);
            return AddonPackage.Read(data.ToArray());
        }
        try
        {
            var hello=Example("hello");
            check(hello.Preview("greet.ps1")==File.ReadAllText("extensions/hello/greet.ps1"),"read-only source matches the script");
            try{hello.Preview("not-present.ps1");check(false,"unknown source");}
            catch(InvalidOperationException){check(true,"reject unknown source file");}
            foreach(var (file,body) in new (string,byte[])[]{("tool.exe",[42]),("bad.py",[255,254]),("large.py",new byte[256*1024+1]),
                    ("hidden.cmd",Encoding.UTF8.GetBytes("hello\u202Eworld"))})
            {
                try{AddonPackage.ReadSource(file,body);check(false,"source preview validation");}
                catch(InvalidOperationException){check(true,"decline unreadable preview "+file);}
            }
            bool blocked=false;
            try { hello.Install(dir.FullName,false); }catch(InvalidOperationException){blocked=true;}
            check(blocked && !dir.EnumerateFileSystemInfos().Any(),"extension requires trust before installation");
            var addon=hello.Install(dir.FullName,true);
            var configured=addon with{Values=new(){{"greeting","Welcome"}}};
            check(configured.CompatibleSettings(addon.Package).GetValueOrDefault("greeting")=="Welcome" &&
                configured.CompatibleSettings(addon.Package with{Id="another"}).Count==0 &&
                configured.CompatibleSettings(addon.Package with{Settings=[new("greeting","Count","integer")]}).Count==0,
                "extension upgrades only reuse compatible settings for the same ID");
            var book=new Library{Installed=[addon]};
            check(book.Catalog(true).Count()==2 && (book with {SafeMode=true}).Catalog(false).Count()==0,"installed catalog and extension safe mode");
            Task<CommandResult> Invoke(Addon a,AddonCommand c,Dictionary<string,string> args,CancellationToken t)=>
                CommandHost.Invoke(dir.FullName,a,c,args,true,t);
            string input="A&B | "+'\u03bb'+" {previous} \"sample\"";
            var answer=await Invoke(addon,addon.Package.Commands[0],new(){{"name",input}},default);
            check(answer.Text=="Hello, "+input+"!","PowerShell input remains literal Unicode data");
            var list=await Invoke(addon,addon.Package.Commands[1],new(){{"value","MiXeD"}},default);
            check(list.Items?.Length==3 && list.Items[0].Value=="mixed","structured extension list");
            var links=Example("linkkit").Install(dir.FullName,true);
            var clean=await Invoke(links,links.Package.Commands[0],new(){{"url","https://example.org/docs?UTM_source=test&x=a%26b&fbclid=1#keep"},{"title","A [link]"}},default);
            check(clean.Items is {Length:4} && clean.Items[0].Value=="https://example.org/docs?x=a%26b#keep" &&
                clean.Items[1].Value==@"[A \[link\]](<https://example.org/docs?x=a%26b#keep>)" && clean.Items[2].Value=="example.org","Link Kit strips trackers, preserves query encoding and escapes Markdown");
            var stripped=await Invoke(links,links.Package.Commands[1],new(){{"url","https://example.org/?utm_medium=email#info"}},default);
            check(stripped.Text=="https://example.org/#info","single-result Link Kit command for workflows and approved tools");
            var game=Example("game").Install(dir.FullName,true);
            check((await Invoke(game,game.Package.Commands[0],new(),default)).Text.Contains("beds"),"local Bit Garden game");
            var cmd=AddonPackage.Script("Output","cmd",[],3,Encoding.ASCII.GetBytes("@echo off\r\necho hello\r\n")).Install(dir.FullName,true);
            check((await Invoke(cmd,cmd.Package.Commands[0],new(),default)).Text=="hello","explicit CMD interpreter");
            var python=Environment.GetEnvironmentVariable("LUMEN_TEST_PYTHON");
            if(python!=null)
            {
                var script=Example("template").Install(dir.FullName,true,python);
                check((await Invoke(script,script.Package.Commands[0],new(){{"text",input}},default)).Text==input,"Python protocol on isolated interpreter");
            }
            var workflow=new Workflow("helloTwice","Repeat",[new("text","Name")],
                [new("kitchen/greet",new(){{"name","{input:text}"}}),new("kitchen/greet",new(){{"name","{previous}"}})]);
            int called=0;
            var values=new Dictionary<string,string>{{"text",input}};
            check(workflow.Preview(book,values,true).Contains("previous output") && called==0,"workflow preview is side-effect free");
            check(workflow.Describe(book,true).Contains("[Name]") && called==0,"editor review reports typed inputs symbolically");
            var invalidStep=workflow with {Steps=[workflow.Steps[0],new("kitchen/cases",new())]};
            try{await invalidStep.Execute(book,values,true,Fail,default);check(false,"preflight invalid mappings");}
            catch(FormatException){check(called==0,"missing required value blocks the first step too");}
            var result=await workflow.Execute(book,values,true,Invoke,default);
            check(result.Text=="Hello, Hello, "+input+"!!","ordered workflow without nested placeholder evaluation");
            Task<CommandResult> Fail(Addon a,AddonCommand c,Dictionary<string,string> x,CancellationToken t)
            {
                called++;if(called==1)throw new InvalidDataException("test");
                return Task.FromResult(new CommandResult("recovered"));
            }
            try{await workflow.Execute(book,values,true,Fail,default);check(false,"chain stop");}
            catch(InvalidDataException){check(called==1,"failed command stops the chain");}
            called=0;
            var recover=workflow with {Steps=[workflow.Steps[0] with {ContinueOnError=true},new("kitchen/greet",new(),"failure")]};
            check((await recover.Execute(book,values,true,Fail,default)).Text=="recovered" && called==2,"explicit failure recovery");
            var hung=AddonPackage.Script("Timeout","powershell",[],1,Encoding.ASCII.GetBytes("Start-Sleep -Seconds 30")).Install(dir.FullName,true);
            var before=DateTime.UtcNow;
            try{await Invoke(hung,hung.Package.Commands[0],new(),default);check(false,"timeout");}
            catch(TimeoutException){check((DateTime.UtcNow-before).TotalSeconds<8,"hung extension timeout");}
            using var stop=new CancellationTokenSource(150);
            try{await Invoke(hung,hung.Package.Commands[0],new(),stop.Token);check(false,"cancel");}
            catch(OperationCanceledException){check(true,"explicit extension cancellation");}
            var network=addon with {Package=addon.Package with {Permissions=["unrestricted","network"]}};
            try{await Invoke(network,network.Package.Commands[0],new(),default);check(false,"network gate");}
            catch(InvalidOperationException){check(true,"strict offline blocks declared network extensions");}
            try{new Argument("count","Count","integer").Read("2.2");check(false,"typed input");}
            catch(FormatException){check(true,"reject non-integral command input");}
            check(!Manifest.SafeName("../run.ps1") && !Manifest.SafeName("con.py") && !Manifest.SafeName("a&b.cmd") && !Manifest.SafeName("dir\\bin.exe"),"flat safe package names");
            File.AppendAllText(Path.Combine(addon.DirectoryPath(dir.FullName),"greet.ps1"),"# changed");
            try{await Invoke(addon,addon.Package.Commands[0],new(),default);check(false,"integrity");}
            catch(IOException){check(true,"changed extension refused");}
            addon.RemoveFiles(dir.FullName);
            check(!Directory.Exists(addon.DirectoryPath(dir.FullName)),"remove extension files");
        }
        finally {dir.Delete(true);}
    }
}
