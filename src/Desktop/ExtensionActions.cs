using Microsoft.Win32;

namespace Lumen;

public sealed partial class ExtensionsWindow
{
    private protected override IEnumerable<ShelfAction> Actions()
    {
        if(Current is {} row)
        {
            if(row.Example!=null)
                yield return new("Review installation","\uE896","",()=>Review(row.Example),"Example");
            if(row.Runnable!=null)
                yield return new("Open "+row.Name,"\uE768","",()=>Open(row),"Run");
            if(row.Command!=null)
            {
                yield return new("View source","\uE943","",()=>Source(row,row.Command),"Command");
                yield return new("Show extension","\uE74C","",()=>Jump("Installed","group:"+row.Installed!.Package.Id),"Command");
                if(row.Runnable!=null)
                    yield return new("Edit alias and shortcut","\uE765","",()=>ShowChild(new BindingEditor(row.Runnable)),"Command");
            }
            if(row.Installed is {} addon)
            {
                yield return new("Extension settings","\uE713","",()=>Configure(addon),"Extension");
                yield return new("Verify installed files","\uE73E","",()=>Check(addon),"Extension");
                yield return new(addon.Enabled?"Disable extension":"Enable extension","\uE7E8","",()=>Toggle(addon),"Extension");
                yield return new("Remove extension…","\uE74D","",()=>Remove(addon),"Extension",true);
            }
            if(row.Flow is {} flow)
            {
                yield return new("Edit workflow","\uE70F","",()=>Edit(flow),"Workflow");
                yield return new("Remove workflow…","\uE74D","",()=>Remove(flow),"Workflow",true);
            }
        }
        foreach(var action in Sources())yield return action;
        yield return new("Filter items","\uE71C","Ctrl P",()=>{scope.Focus();scope.IsDropDownOpen=true;},"View");
        yield return new(AppState.Commands.SafeMode?"Turn off safe mode…":"Turn on safe mode","\uE72E","",Safe,"Execution");
    }
    IEnumerable<ShelfAction> Sources()
    {
        yield return new("Install extension…","\uE896","Ctrl I",Install,"Add");
        yield return new("Add a local script…","\uE756","",Script,"Add");
        if(rows.Any(x=>x.Command!=null && x.Runnable!=null))
            yield return new("Create workflow…","\uE71B","",()=>Edit(null),"Add");
        if(rows.Any(x=>x.Example!=null))
            yield return new("Review examples","\uE8F1","",()=>Jump("Examples",""),"Add");
        if(!AppState.Config.Offline)
            yield return new("GitHub catalog · Online…","\uE774","",()=>{ShowChild(new CatalogWindow());Reload();},"Add");
    }
    void Create(){if(!Busy)Shelf.Show(Sources());}
    void Open(ExtensionRow row)
    {
        var entry=AppState.Commands.Catalog(AppState.Config.Offline).FirstOrDefault(x=>x.Id==row.Key);
        if(entry==null){Reload();Notice("This command is no longer available.",true);return;}
        Chosen=entry;
        DialogResult=true;
    }
    void Edit(Workflow? flow)
    {
        if(Busy)return;
        ShowChild(new WorkflowEditor(flow));Reload();
    }
    void Script()
    {
        if(Busy)return;
        var before=AppState.Commands;
        ShowChild(new ScriptImport());
        var added=AppState.Commands.Installed.FirstOrDefault(item=>!before.Installed.Contains(item));
        if(added!=null)Jump("Installed","group:"+added.Package.Id);else Reload();
    }
    void Review(AddonPackage package)
    {
        if(ShowChild(new TrustExtension(package)))Jump("Installed","group:"+package.Info.Id);
        else Reload();
    }
    void Install()
    {
        if(Busy)return;
        var picker=new OpenFileDialog{Title="Choose an extension to review",Filter="Lumen extension|*.lumenx;*.zip"};
        if(picker.ShowDialog(this)!=true)return;
        Perform(async token=>{
            var package=await Task.Run(async()=>AddonPackage.Read(await MediaClient.Read(picker.FileName,AddonPackage.MaxBytes,token)),token);
            token.ThrowIfCancellationRequested();
            Review(package);
        },label:"Reading package…");
    }
    void Configure(Addon addon)
    {
        if(Busy)return;
        ShowChild(new AddonSettings(addon));Reload();
    }
    bool Confirm(string message)=>MessageBox.Show(this,message,Title,MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)==MessageBoxResult.OK;
    void Safe()
    {
        var lib=AppState.Commands;
        if(lib.SafeMode && !Confirm("Turn off safe mode? Previously enabled commands and workflows will become available again."))return;
        Perform(async token=>{
            await AppState.SetCommandSafety(!lib.SafeMode);
            Reload();
        },true);
    }
    void Toggle(Addon addon)
    {
        if(!addon.Enabled && !Confirm("Allow "+addon.Package.Name+" to run again with your Windows permissions?"))return;
        Perform(async token=>{
            if(!addon.Enabled)await Task.Run(()=>addon.Verify(AppState.Root),token);
            var lib=AppState.Commands;
            await AppState.SaveCommands(lib with {Installed=lib.Installed.Select(x=>x==addon?x with {Enabled=!x.Enabled}:x).ToArray()});
            Reload();
        },true);
    }
    void Check(Addon addon)
    {
        Perform(async token=>{
            await Task.Run(()=>addon.Verify(AppState.Root),token);
            token.ThrowIfCancellationRequested();
            Notice($"Verified {addon.Hashes.Count} installed file"+(addon.Hashes.Count==1?"":"s")+".");
        },label:"Verifying installed files…");
    }
    void Remove(Addon addon)
    {
        var lib=AppState.Commands;
        int needed=lib.Workflows.Count(flow=>flow.Steps.Any(step=>step.Command.StartsWith(addon.Package.Id+"/",StringComparison.Ordinal)));
        var effect=needed==0?"":$"\n\n{needed} dependent workflow"+(needed==1?" will":"s will")+" remain saved but unavailable.";
        if(!Confirm("Remove "+addon.Package.Name+" and its installed files?"+effect))return;
        Perform(async token=>{
            await AppState.SaveCommands(lib with{Installed=lib.Installed.Where(x=>x!=addon).ToArray()});
            var prefixPkg="addon:"+addon.Package.Id+"/";
            var prefixFolder="addon:"+addon.Folder+"/";
            if(AppState.Assistant.Allowed.Any(k=>k.StartsWith(prefixPkg,StringComparison.Ordinal) || k.StartsWith(prefixFolder,StringComparison.Ordinal)))
            {
                var pruned=AppState.Assistant.Allowed.Where(k=>!k.StartsWith(prefixPkg,StringComparison.Ordinal) && !k.StartsWith(prefixFolder,StringComparison.Ordinal)).ToArray();
                try { await AppState.SaveAssistant(AppState.Assistant with{Allowed=pruned}); } catch { }
            }
            Reload();
            await Task.Run(()=>addon.RemoveFiles(AppState.Root),token);
        },true);
    }
    void Remove(Workflow flow)
    {
        if(!Confirm("Remove the workflow “"+flow.Name+"”?"))return;
        var lib=AppState.Commands;
        Perform(async token=>{
            await AppState.SaveCommands(lib with {Workflows=lib.Workflows.Where(x=>x.Id!=flow.Id).ToArray()});
            Reload();
        },true);
    }
    void Source(ExtensionRow row,AddonCommand command)
    {
        Perform(async token=>{
            string body=await Task.Run(async()=>{
                if(row.Example!=null)return row.Example.Preview(command.File);
                var addon=row.Installed!;
                addon.Verify(AppState.Root);
                var bytes=await MediaClient.Read(Path.Combine(addon.DirectoryPath(AppState.Root),command.File),AddonPackage.MaxBytes,token);
                if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))!=addon.Hashes[command.File])
                    throw new IOException("This file changed during review.");
                return AddonPackage.ReadSource(command.File,bytes);
            },token);
            token.ThrowIfCancellationRequested();
            Notice();
            ShowChild(new SourceWindow(command.File,body));
        },label:"Reading source…");
    }
}

internal sealed class SourceWindow:ToolWindow
{
    internal SourceWindow(string name,string body):base("Source · "+name,656)
    {
        var view=Add(Studio.Describe(new TextBox{IsReadOnly=true,Text=body,Height=342,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new(12),FontSize=13,FontFamily=new("Cascadia Mono, Consolas")},"Source code"));
        Text("Read-only preview. No code was executed.");
        Loaded+=(_,_)=>view.Focus();
    }
}
