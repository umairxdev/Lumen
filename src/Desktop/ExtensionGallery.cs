namespace Lumen;
public partial class Palette
{
    async Task ExtensionGallery()
    {
        if(app.Root==Brand.Home || !Path.GetFileName(app.Root).StartsWith("gallery",StringComparison.OrdinalIgnoreCase))return;
        var results=new List<string>();
        void Check(bool condition,string label)
        {
            if(!condition)throw new InvalidOperationException(label);
            results.Add("PASS "+label);
        }
        var before=app.Commands;
        var manager=new ExtensionsWindow{Owner=this};
        manager.Show();
        try
        {
            for(int i=0;i<200 && !manager.Ready;i++)await Task.Delay(25);
            Check(manager.Ready,"extension catalog ready");
            manager.FilterFor("Installed","");
            Check(manager.ShowingEmpty && manager.Current==null,"empty install view");
            await DrawSurface(manager,"Extensions-Empty",app.Root);
            var imported=new ImportMcp([new("Local notebook",@"C:\Tools\node.exe",@"C:\Tools\notebook.js")],1){Owner=manager};
            imported.Show();
            try{await DrawSurface(imported,"MCP-Import",app.Root);}finally{imported.Close();}
            manager.FilterFor("Examples","clean link");
            Check(manager.Current?.Example?.Info.Id=="linkkit" && manager.Current.Detail.Contains("Markdown"),"offline link extension discoverable with correct description");
            await DrawSurface(manager,"Link-Kit",app.Root);
            manager.FilterFor("Examples","letter case");
            if(manager.Current?.Example is not AddonPackage example)
                throw new InvalidOperationException("Prepare the starter packs with ./build.ps1 gallery first.");
            Check(example.Info.Id=="kitchen" && manager.Current.Runnable==null,"sample found by command and cannot execute");
            var review=new TrustExtension(example){Owner=manager};
            review.Show();
            try
            {
                Check(!review.Consent.IsChecked.GetValueOrDefault() && !review.InstallAction.IsEnabled,"review starts without consent");
                await DrawSurface(review,"Extensions-Review",app.Root);
                review.Consent.IsChecked=true;
                Check(review.InstallAction.IsEnabled,"installation requires a deliberate choice");
                review.Consent.IsChecked=false;
                var command=example.Info.Commands[0];
                var source=new SourceWindow(command.File,example.Preview(command.File)){Owner=review};
                source.Show();
                try{await DrawSurface(source,"Extensions-Source",app.Root);}
                finally{source.Close();}
            }
            finally{review.Close();}
            Check(app.Commands==before,"dismissing review makes no changes");
            var import=new ScriptImport{Owner=manager};
            import.Show();
            try
            {
                string path=Path.Combine(app.Root,"Greeting.ps1");
                await File.WriteAllTextAsync(path,"Write-Output 'Gallery fixture'");
                import.SelectScript(path);
                var count=new Argument("count","Rows","integer","3",true);
                import.Arguments.Set(-1,count);
                import.Arguments.Set(-1,new("who","Person","choice","Guest",false,["Guest","Team"]));
                bool duplicate=false;
                try{import.Arguments.Set(-1,count with{Name="COUNT"});}catch(FormatException){duplicate=true;}
                Check(duplicate && import.Arguments.Values.Length==2,"duplicate variables leave script form intact");
                var local=await import.Prepare(default);
                Check(local.Info.Commands[0] is {Runtime:"powershell",Inputs.Length:2} && local.Info.Name=="Greeting","script interpreter and typed inputs");
                await DrawSurface(import,"Extensions-Script",app.Root);
                var input=new CommandInputWindow(count,["who"]){Owner=import};
                input.Show();
                try
                {
                    Check(input.Build()==count,"input definition round trip");
                    await DrawSurface(input,"Extensions-Input",app.Root);
                }
                finally{input.Close();}
                import.Arguments.Set(1,null);
                Check(import.Arguments.Values.SequenceEqual([count]) && app.Commands==before,"script preparation does not install code");
            }
            finally{import.Close();}
            // In-memory inventory only. Do not install code or register hotkeys.
            var sample=new Addon(example.Info,Guid.NewGuid().ToString("N"),new(),true,new());
            app.Commands=before with{Installed=[sample with{Values=new(){{"greeting","Welcome"}},Enabled=false}],SafeMode=true};
            var upgrade=new TrustExtension(example){Owner=manager};
            upgrade.Show();
            try
            {
                Check(!upgrade.InstallAction.IsEnabled && Descendants<CheckBox>(upgrade).Count(c=>c.IsChecked==false)>=3,"upgrades require new trust and separate settings consent");
                await DrawSurface(upgrade,"Extension-Upgrade",app.Root);
            }
            finally{upgrade.Close();}
            app.Commands=before with{Installed=[sample],SafeMode=true};
            manager.RefreshInventory();
            manager.FilterFor("Commands","case");
            Check(manager.Current is {Blocked:"Safe mode",Runnable:null},"safe mode leaves details visible and execution unavailable");
            await DrawSurface(manager,"Extensions-SafeMode",app.Root);
            app.Commands=app.Commands with{SafeMode=false};
            manager.RefreshInventory();
            Check(manager.Current?.Runnable?.Id=="addon:kitchen/cases","active command resolves to the visible selection");
            var commandForm=new CommandWindow(manager.Current!.Runnable!,true){Owner=manager};
            commandForm.Show();
            try{await DrawSurface(commandForm,"Extension-Run",app.Root);}finally{commandForm.Close();}
            var flow=new Workflow("demo","Prepare greeting",[new("name","First name",Required:true)],
                [new("kitchen/greet",new(){{"name","{input:name}"}})]);
            var editor=new WorkflowEditor(flow){Owner=manager};
            editor.Show();
            try
            {
                editor.SetCommand(-1,"kitchen/cases");
                Check(editor.Draft.Steps.Length==2 && editor.Draft.Steps[1].Arguments["value"]=="{previous}","new step references previous output");
                editor.ChangeInput("value","{previous} · Welcome");
                Check(editor.Plan().Contains("· Welcome") && editor.Plan().Contains("[First name]"),"step edits retained and typed inputs previewed without running");
                await DrawSurface(editor,"Extensions-Workflow",app.Root);
                editor.Duplicate();editor.ChangeInput("value","second");
                Check(editor.Draft.Steps is [_,_,_] && editor.Draft.Steps[1].Arguments["value"].Contains("Welcome"),"step duplication is independent");
                editor.Move(-1);
                Check(editor.SelectedStep==1 && editor.Draft.Steps[1].Arguments["value"]=="second","step reordering preserves selection");
                editor.DeleteStep();
                Check(editor.Draft.Steps.Length==2 && flow.Steps.Length==1,"removing an edit does not change the original");
                editor.SelectedStep=-1;
                Check(editor.VariableView && editor.Draft.Inputs[0].Name=="name","workflow input editor preserves definitions");
                await DrawSurface(editor,"Workflow-Inputs",app.Root);
                var plan=new WorkflowReview(editor.Plan(),true){Owner=editor};plan.Show();
                try{await DrawSurface(plan,"Workflow-Review",app.Root);}finally{plan.Close();}
            }
            finally{editor.Discard();}
            var reviewed=app.Commands;
            app.CheckCommandSession(reviewed,app.Config.Offline);
            bool Blocked()
            {
                try{app.CheckCommandSession(reviewed,app.Config.Offline);return false;}
                catch(InvalidOperationException){return true;}
            }
            app.Commands=reviewed with{SafeMode=true};
            Check(Blocked(),"safe mode invalidates an open command");
            var safety=new Settings("extensions"){Owner=this};safety.Show();
            try{await DrawSurface(safety,"Settings-Extensions",app.Root);}finally{safety.Close();}
            app.Commands=reviewed with{SafeMode=false};
            Check(Blocked(),"a stale command must be reopened after resuming");
            manager.FilterFor("Commands","no such tool here");
            Check(manager.Current==null && manager.ShowingEmpty,"filtering away a command clears selection");
        }
        finally {manager.Close();app.Commands=before;}
        await File.WriteAllLinesAsync(Path.Combine(app.Root,"extension-checks.txt"),results);
    }
}
