using System.Text;
using System.Text.Json;
using Lumen.Core;
using Lumen.Windows;

internal static class ExchangeChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const string password="fixture phrase for two isolated profiles";
        string GuidId()=>Guid.NewGuid().ToString("N");
        string root=Path.GetFullPath(Path.Combine("artifacts","sync-test-"+GuidId()));
        string machineA=Path.Combine(root,"a"),machineB=Path.Combine(root,"b");
        string shared=Directory.CreateDirectory(Path.Combine(root,"folder")).FullName;
        var leftBook=new Notebook(machineA);
        var rightBook=new Notebook(machineB);
        static bool Refused(Action task)
        {
            try{task();return false;}
            catch(Exception ex)when(ex is FormatException or InvalidDataException or InvalidOperationException or JsonException or IOException or ArgumentException){return true;}
        }
        static ProfileData Empty()=>new(new(),[],[],[],new(),new(),new());
        var skill=new Skill(GuidId(),"Calculate","Describe",[new("calculate",new(){["expression"]="1+1"})],true);
        var chain=new Workflow("flow","Greeting",[],[new Step("kitchen/greet",[])],true);
        var config=new Preferences{Theme="Pine",Offline=false,Browser=true,Expand=true,Roots=[@"C:\private-only"],
            Links=[new(GuidId(),"Reference","ref","https://example.org/docs?term={query}")],
            Bindings=new(){["notes"]=new("journal","Ctrl+Alt+J",true,12345,12345),["private-only"]=new(Count:4),
                ["file:private-only"]=new("private-only",File:"private-only")}};
        var left=Empty() with{
            Config=config,
            Notes=[leftBook.Save("project","Release plan",true)],
            Snippets=[new(GuidId(),"Signature","!sig","Writing","test","Thank you")],
            Layouts=[new(GuidId(),"Code",[new Tile("editor",0,0,0,.5,1,0,false)])],
            Commands=new(){Workflows=[chain]},
            Assistant=new(){Allowed=["calculate","private-only"],Tools=true,Hosted=[new("custom","private-only","test","https://example.org/api")],
                Presets=[new("outline","Outline","Extract the key points.")],Skills=[skill]},
            Models=new(){Whisper="private-only"}
        };
        var document=left.Export();
        string json=Encoding.UTF8.GetString(document.Serialize());
        check(document.Items.Select(x=>x.Kind).Distinct().Count()==11,"all transfer categories");
        check(!json.Contains("private-only") && !json.Contains("Ctrl+Alt+J") && !json.Contains("12345") && !json.Contains("Hosted"),"profile export excludes device access, history and model paths");
        var sealedBytes=document.Encode(password);
        var again=document.Encode(password);
        check(!sealedBytes.SequenceEqual(again) && !Encoding.UTF8.GetString(sealedBytes).Contains("Release plan"),"randomized encrypted backup");
        var restored=ExchangeDocument.Decode(sealedBytes,password);
        ProfileData.Validate(restored);
        var target=Empty();
        var plan=Sync.Import(target.Export(),restored,ProfileData.Copy);
        var after=target.Apply(plan);
        check(after.Config.Offline && !after.Config.Browser && !after.Config.Expand && after.Config.Bindings["notes"]==new Binding("journal","",true),
            "import leaves security and global bindings local");
        check(!after.Commands.Workflows.Single().Enabled && !after.Assistant.Skills.Single().Enabled && !after.Assistant.Tools &&
            after.Assistant.Schedule.Length==0,"imported workflows, skills and grants stay off");
        check(after.Notes.Single().Body=="Release plan" && after.Config.Theme=="Pine" && after.Snippets.Single().Alias=="!sig","restored content and theme");
        check(Refused(()=>ExchangeDocument.Decode(again,password+"?")),"wrong backup password refused");
        again[^1]^=128;
        check(Refused(()=>ExchangeDocument.Decode(again,password)),"damaged archive refused");
        check(Refused(()=>ExchangeDocument.Decode(document.Serialize(),null)),"unencrypted personal data refused");
        var pack=new ExchangeDocument(1,"pack","",document.Items.Where(i=>ProfileData.Shareable.Contains(i.Kind)).ToArray());
        ProfileData.Validate(ExchangeDocument.Decode(pack.Encode(null),null));
        check(Refused(()=>ProfileData.Validate(document with{Purpose="pack"})),"community pack cannot contain notes or personal bindings");
        var enabled=ExchangeItem.From("workflow",chain.Id,chain);
        check(Refused(()=>ProfileData.Validate(pack with{Items=[enabled]})),"malicious enable flag rejected");
        check(Refused(()=>ProfileData.Validate(pack with{Items=[enabled,enabled]})) &&
            Refused(()=>ExchangeDocument.Parse(Encoding.UTF8.GetBytes(json.Replace("\"Version\":1","\"Version\":1,\"Version\":1")))) &&
            Refused(()=>ExchangeDocument.Parse(Encoding.UTF8.GetBytes(json.Replace("\"Purpose\"","\"Unrecognized\"")))),
            "duplicates and unknown fields rejected");
        var initial=FolderExchange.Prepare(machineA,document,shared,password,default);
        left=ProfileFiles.Commit(machineA,leftBook,left,initial.Plan,initial).Data;
        var right=Empty();
        var imported=FolderExchange.Prepare(machineB,right.Export(),shared,password,default);
        right=ProfileFiles.Commit(machineB,rightBook,right,imported.Plan,imported).Data;
        check(rightBook.Get("project")?.Body=="Release plan" && Snippet.Load(machineB).Single().Body=="Thank you" &&
            !right.Assistant.Skills.Single().Enabled && Directory.GetFiles(shared).All(x=>x.EndsWith(".lumensync")),
            "two profiles exchange encrypted snapshots without a live database");
        check(right.Config.Theme=="Pine" && imported.Plan.Conflicts.Length==0,"a customized theme wins over fresh installation defaults");
        check(ProfileFiles.LastFolder(machineA)==shared && initial.Destination!=imported.Destination,"separate writers and protected folder state");
        left=left with{Notes=[leftBook.Save("project","Alpha revision",false)]};
        right=right with{Notes=[rightBook.Save("project","Beta revision",true)]};
        var a=FolderExchange.Prepare(machineA,left.Export(),shared,password,default);
        var b=FolderExchange.Prepare(machineB,right.Export(),shared,password,default);
        left=ProfileFiles.Commit(machineA,leftBook,left,a.Plan,a).Data;
        check(Refused(()=>b.Check()),"shared folder changes invalidate preview");
        b=FolderExchange.Prepare(machineB,right.Export(),shared,password,default);
        right=ProfileFiles.Commit(machineB,rightBook,right,b.Plan,b).Data;
        string combined=string.Join("\n",rightBook.Snapshot().Select(x=>x.Body));
        check(right.Notes.Length==2 && combined.Contains("Alpha revision") && combined.Contains("Beta revision") &&
            b.Plan.Conflicts.Any(x=>x.Kind=="note"),"concurrent edits keep both revisions");
        a=FolderExchange.Prepare(machineA,left.Export(),shared,password,default);
        left=ProfileFiles.Commit(machineA,leftBook,left,a.Plan,a).Data;
        check(leftBook.Snapshot().SequenceEqual(rightBook.Snapshot()),"conflicts converge on stable IDs across two profiles");
        b=FolderExchange.Prepare(machineB,right.Export(),shared,password,default);
        check(b.Plan.Changes.Length==0,"repeat sync is idempotent");
        leftBook.Trash("project");left=left with{Notes=leftBook.Snapshot()};
        a=FolderExchange.Prepare(machineA,left.Export(),shared,password,default);
        left=ProfileFiles.Commit(machineA,leftBook,left,a.Plan,a).Data;
        b=FolderExchange.Prepare(machineB,right.Export(),shared,password,default);
        right=ProfileFiles.Commit(machineB,rightBook,right,b.Plan,b).Data;
        check(rightBook.IsTrashed("project") && right.Notes.Length==1 && b.Plan.Result.Items.Any(x=>x.Kind=="note" && x.Id=="project" && x.Value==null),
            "observed deletion leaves a tombstone and recoverable local Trash");
        var before=right.Export();
        var incoming=Sync.Import(before,document,ProfileData.Copy);
        var data=Path.Combine(machineB,"settings.json");
        Disk.Save(data,right.Config,false);
        var original=File.ReadAllBytes(data);
        var changedTheme=ExchangeItem.From("theme","current",new ThemePack(1,"Plum",new()));
        var edit=Sync.Import(before,document with{Items=[changedTheme,..document.Items.Where(x=>x.Kind!="theme")]},ProfileData.Copy);
        bool invoked=false;
        check(Refused(()=>ProfileFiles.Commit(machineB,rightBook,right,edit,onStored:_=>{invoked=true;throw new IOException("Fixture interruption");})) &&
            invoked && File.ReadAllBytes(data).SequenceEqual(original) && rightBook.IsTrashed("project") && !ProfileFiles.RecoverIfNeeded(machineB),
            "interrupted import rolls back files and SQL");
        var available=Directory.GetFiles(ProfileFiles.BackupFolder(machineB),"*-before.lumenlocal");
        check(available.Any(file=>ProfileFiles.Restore(file).Items.Any(x=>x.Key=="snippet/"+right.Snippets[0].Id)),"recovery archive remains readable after failed import");
        rightBook.Save("during","Changed while reviewing",false);
        check(Refused(()=>ProfileFiles.Commit(machineB,rightBook,right,incoming)) && rightBook.Get("during")!=null,"local changes invalidate restore preview");
        var pending=Path.Combine(machineB,"pending-import.dat");
        var fake=new TransferJournal(GuidId(),new(){{"settings.json",original}});
        Archive.AtomicWrite(pending,ProfileFiles.Protect(JsonSerializer.SerializeToUtf8Bytes(fake,Archive.Format)));
        Archive.AtomicWrite(data,"partial"u8);
        check(ProfileFiles.RecoverIfNeeded(machineB) && File.ReadAllBytes(data).SequenceEqual(original),"startup completes an interrupted rollback");
        var A=GuidId();var B=GuidId();
        var tomb=new ExchangeItem("note","item",null,new(){{A,2}});
        var concurrent=ExchangeItem.From("note","item",new Note("item","revised",false,1)) with{Clock=new(){{A,1},{B,1}}};
        var resolved=Sync.Merge(new(1,"sync",A,[tomb]),[new(1,"sync",B,[concurrent])],ProfileData.Copy);
        check(resolved.Result.Items.Single().Get<Note>().Body=="revised" && resolved.Conflicts.Length==1,"edit wins over a concurrent deletion");
    }
}
