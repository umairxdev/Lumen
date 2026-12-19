using System.Text.Json;

namespace Lumen;

public sealed class TrustExtension:ToolWindow
{
    internal Button InstallAction {get;}
    internal CheckBox Consent {get;}
    public TrustExtension(AddonPackage package):base("Review installation",528)
    {
        var info=package.Info;
        var old=AppState.Commands.Installed.FirstOrDefault(x=>x.Package.Id==info.Id);
        Add(Studio.Text(info.Name+"  ·  "+info.Version,15,"Ink",true));
        Text("Installed code runs with your Windows permissions. It can read files, use the network and change your system. Only install code you trust.");
        var compatible=old?.CompatibleSettings(info)??new();
        var keep=Studio.Switch(false);
        if(old!=null)
        {
            Text("Replaces "+old.Package.Name+" "+old.Package.Version+(old.Enabled?".":". The extension will stay disabled."));
            var added=info.Permissions.Except(old.Package.Permissions).ToArray();
            if(added.Length>0)Text("New permissions  ·  "+string.Join(", ",added.Select(ExtensionsWindow.Permission))).SetResourceReference(ForegroundProperty,"Alert");
            var removed=old.Package.Commands.Where(c=>!info.Commands.Any(n=>n.Id==c.Id)).Select(c=>c.Name).ToArray();
            if(removed.Length>0)Text("Commands removed  ·  "+string.Join(", ",removed));
        }
        var commands=Studio.Group(Form,"Inspect the package");
        foreach(var command in info.Commands)
        {
            Studio.Link(commands,command.Name,"\uE943",()=>{
                try{new SourceWindow(command.File,package.Preview(command.File)){Owner=this}.ShowDialog();}
                catch(InvalidOperationException e){Feedback.Text=e.Message;}
            },command.File);
        }
        var digest=Add(Studio.Describe(new TextBox{IsReadOnly=true,Text=package.Digest,
            Padding=new(8,6,8,6),FontFamily=new("Cascadia Mono, Consolas"),FontSize=11.5,
            TextWrapping=TextWrapping.Wrap},"Package SHA-256"),"SHA-256  ·  Compare with a trusted source");
        digest.GotKeyboardFocus+=(_,_)=>digest.SelectAll();
        var access=Studio.Group(Form,"Permissions",string.Join("  ·  ",info.Permissions.Select(ExtensionsWindow.Permission)));
        TextBox? python=null;
        if(info.Commands.Any(x=>x.Runtime=="python"))
        {
            python=new TextBox{Width=232,Text=old?.Python??""};
            var path=new DockPanel();
            Studio.Dock(path,Studio.Icon("\uE8B7","Locate python.exe",()=>{
                var p=PickFile(this,"Python interpreter|python.exe");if(p!="")python.Text=p;
            }),Dock.Right);
            path.Children.Add(Studio.Describe(python,"Python interpreter"));
            Studio.Row(access,"Python interpreter",path);
        }
        if(compatible.Count>0)
            Studio.Row(access,"Keep compatible settings",keep,"Shares these saved fields with the new code  ·  "+string.Join(", ",compatible.Keys));
        var inherit=Studio.Switch(false);
        Studio.Row(access,"Share my environment",inherit,"May contain API keys and other secrets.");
        Consent=Studio.Switch(false);
        Studio.Row(access,"I trust this code",Consent);
        bool installing=false;
        Closing+=(_,e)=>{if(installing && DialogResult!=true && !AppState.Exiting)e.Cancel=true;};
        async Task Commit()
        {
            string py=python?.Text.Trim()??"";
            bool allow=Consent.IsChecked==true,inheritVars=inherit.IsChecked==true;
            if(python!=null && !await Task.Run(()=>Apps.Local(py) && File.Exists(py) && Path.GetFileName(py).Equals("python.exe",StringComparison.OrdinalIgnoreCase)))
                throw new FormatException("Select a local python.exe.");
            if(Stop.IsCancellationRequested)return;
            var addon=await Task.Run(()=>package.Install(AppState.Root,allow,py,inheritVars));
            var lib=AppState.Commands;
            try
            {
                Stop.Token.ThrowIfCancellationRequested();
                if(old!=lib.Installed.FirstOrDefault(x=>x.Package.Id==info.Id))
                    throw new InvalidOperationException("Installed version changed. Reopen installation review.");
                if(old!=null)addon=addon with{Enabled=old.Enabled,Values=keep.IsChecked==true?compatible:addon.Values};
                await AppState.SaveCommands(lib with{Installed=[..lib.Installed.Where(x=>x.Package.Id!=info.Id),addon]});
            }
            catch {await Task.Run(()=>addon.RemoveFiles(AppState.Root));throw;}
            if(old!=null)await Task.Run(()=>old.RemoveFiles(AppState.Root));
            if(!Stop.IsCancellationRequested)DialogResult=true;
        }
        InstallAction=Make(old==null?"Install":"Replace",async()=>{
            if(installing || Consent.IsChecked!=true)return;
            installing=true;Form.IsEnabled=false;
            try{await Commit();}
            finally{installing=false;Form.IsEnabled=true;}
        });
        InstallAction.IsEnabled=false;
        Consent.Checked+=(_,_)=>InstallAction.IsEnabled=true;
        Consent.Unchecked+=(_,_)=>InstallAction.IsEnabled=false;
        Bar(Button("Cancel",Close),InstallAction);Finish();
    }
}
public sealed class AddonSettings:FormWindow
{
    public AddonSettings(Addon addon):base(addon.Package.Name)
    {
        Text("Settings are visible to the installed extension. Use non-secret values.");
        var read=Inputs(addon.Package.Settings??[],addon.Values);
        var py=addon.Package.Commands.Any(x=>x.Runtime=="python") ? Field("Python interpreter",addon.Python):null;
        if(py!=null)Bar(Button("Browse…",()=>{string p=PickFile(this,"Python interpreter|python.exe");if(p!="")py.Text=p;}));
        var inherit=Toggle("Pass my environment, which can include secrets",addon.InheritEnvironment);
        Field("Command identifiers",string.Join("\n",addon.Package.Commands.Select(x=>addon.Package.Id+"/"+x.Id)),Math.Min(6,addon.Package.Commands.Length)).IsReadOnly=true;
        Bar(Make("Save",async()=>
        {
            var next=addon with{Values=read(),Python=py?.Text.Trim()??"",InheritEnvironment=inherit.IsChecked==true};
            if(py!=null && !await Task.Run(()=>Apps.Local(next.Python) && File.Exists(next.Python) &&
                Path.GetFileName(next.Python).Equals("python.exe",StringComparison.OrdinalIgnoreCase)))throw new FormatException("Select python.exe");
            var lib=AppState.Commands;
            await AppState.SaveCommands(lib with { Installed=lib.Installed.Select(x=>x==addon?next:x).ToArray()});
            if(IsVisible)DialogResult=true;
        }),Button("Cancel",Close));Finish();
    }
}
