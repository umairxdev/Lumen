namespace Lumen;

internal sealed class ToolOptions:ToolWindow
{
    readonly StackPanel panel;
    bool changing;
    internal ToolOptions():base("Tools and skills",524)
    {
        panel=Add(new StackPanel());
        Draw();
        Finish();
        Closing+=(_,e)=>{if(changing && !AppState.Exiting)e.Cancel=true;};
    }
    async void Change(AssistantSettings next,bool redraw=false)
    {
        if(changing)return;
        changing=true;
        panel.IsEnabled=false;Feedback.Text="";
        try
        {
            await AppState.SaveAssistant(next);
            if(redraw)Draw();
        }
        catch{Feedback.Text="Couldn’t save tool permissions. Check the profile folder.";Draw();}
        finally{panel.IsEnabled=true;changing=false;}
    }
    void Draw()
    {
        panel.Children.Clear();
        var options=AppState.Assistant;
        var main=Studio.Group(panel,"","Tools are optional. You review each interactive step. AI suggestions can only request read access.");
        Studio.Row(main,"Allow AI tools",Studio.Switch(options.Tools,on=>Change(AppState.Assistant with{Tools=on},true)),
            AppState.Commands.SafeMode?"Unavailable in extension safe mode.":"","\uE945");
        if(options.Tools && !AppState.Commands.SafeMode)
        {
            var available=AppState.Permissions().Available;
            void Permission(StackPanel group,AssistantTool t)
            {
                var sw=Studio.Switch(options.Allowed.Contains(t.Id),on=>{
                    var saved=AppState.Assistant;
                    Change(saved with{Allowed=on?saved.Allowed.Append(t.Id).Distinct().ToArray():saved.Allowed.Where(x=>x!=t.Id).ToArray()});
                });
                Studio.Row(group,t.Name,sw,t.Effect==ToolEffect.Read?"":t.Effect==ToolEffect.CreateNote?"Requires approval before saving.":"Runs unrestricted local code.");
            }
            var tools=Studio.Group(panel,"Access","Open AI Chat and press Ctrl + T to choose a tool or a saved skill.");
            foreach(var t in AssistantTool.Local)Permission(tools,t);
            var skills=Studio.Group(panel,"Skills");
            Studio.Link(skills,"Manage skills","\uE71B",()=>{new SkillLibrary{Owner=this}.ShowDialog();Draw();},
                options.Skills.Length==0?"Create a workflow":options.Skills.Length+" saved");
            var external=Studio.Group(panel,"Trusted programs",AppState.Config.Offline?
                "Strict offline mode blocks external tool calls. Built-in tools still work locally.":
                "Only installed extensions with tool access and reviewed local MCP servers appear here.");
            Studio.Link(external,"Local MCP servers","\uE968",()=>{new McpManager{Owner=this}.ShowDialog();Draw();},AppState.Servers.Length+" connected");
            foreach(var item in available.Where(x=>x.Effect is ToolEffect.Extension or ToolEffect.Server))Permission(external,item);
        }
        var activity=Studio.Group(panel,"Activity","Only time, category and outcome are kept on this PC. Prompts, arguments and tool results are excluded.");
        Studio.Row(activity,"Keep recent activity",Studio.Switch(options.RecordTools,on=>Change(AppState.Assistant with{RecordTools=on})));
        if(AppState.ToolHistory.Length!=0)
            Studio.Link(activity,"Recent activity","\uE81C",()=>{new ToolHistoryWindow{Owner=this}.ShowDialog();Draw();},AppState.ToolHistory.Length+" entries");
    }
}

internal sealed class ToolHistoryWindow:ToolWindow
{
    internal ToolHistoryWindow():base("Recent tool activity",488)
    {
        var list=Add(Studio.Describe(new ListBox{Height=323,Style=(Style)FindResource("QuietList")},"Recent tool activity"));
        foreach(var evt in AppState.ToolHistory.Reverse())
        {
            var row=new DockPanel();
            Studio.Dock(row,Studio.Text(evt.Outcome.ToString(),12,evt.Outcome==ToolResult.Complete?"Accent":"Muted"),Dock.Right);
            var when=Studio.Text(DateTimeOffset.FromUnixTimeSeconds(evt.Utc).LocalDateTime.ToString("g"),12,"Muted");
            when.Margin=new(0,0,20,0);Studio.Dock(row,when,Dock.Left);
            row.Children.Add(Studio.Text(evt.Category));
            list.Items.Add(row);
        }
        Bar(Button("Clear activity…",()=>{
            if(MessageBox.Show(this,"Delete all tool activity from this PC?",Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            AppState.ClearTools();Close();
        }));
        Finish();
    }
}

internal sealed class McpManager:ToolWindow
{
    readonly StackPanel servers;
    public McpManager():base("Local MCP servers",528)
    {
        Text("Connect a local program you trust. Discovery starts the program with your Windows permissions. Each tool stays off until you grant access.");
        servers=Add(new StackPanel());
        if(AppState.Config.Offline)Text("Turn off strict offline mode to connect a program.");
        else Bar(Button("Connect a server…",()=>{new ConnectMcp{Owner=this}.ShowDialog();Draw();}),
            Make("Import JSON…",async ()=>{
                var file=PickFile(this,"MCP configuration|*.json");
                if(file=="")return;
                var bytes=await MediaClient.Read(file,McpDraft.Limit,Stop.Token);
                var (drafts,skipped)=await Task.Run(()=>McpDraft.Parse(bytes),Stop.Token);
                Stop.Token.ThrowIfCancellationRequested();
                if(drafts.Length==0){Feedback.Text="No compatible local servers. Choose an absolute .exe path with at most one Python or Node script and no environment settings.";return;}
                new ImportMcp(drafts,skipped){Owner=this}.ShowDialog();Draw();
            }));
        Draw();Finish();
    }
    void Draw()
    {
        servers.Children.Clear();
        if(AppState.Servers.Length==0)return;
        var group=Studio.Group(servers,"Connected programs");
        foreach(var server in AppState.Servers)
        {
            Button? button=null;
            button=Studio.Small("Disconnect",async ()=>{
                if(MessageBox.Show(this,"Remove access to "+server.Name+" and its tools? The program stays on disk.",Title,
                    MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                button!.IsEnabled=false;
                try{await AppState.SaveServers(AppState.Servers.Where(x=>x.Id!=server.Id).ToArray());Draw();}
                catch{button.IsEnabled=true;Feedback.Text="Could not save the change.";}
            });
            Studio.Row(group,server.Name,button,server.Target+"\n"+string.Join(" · ",server.Tools.Select(t=>t.Name)));
        }
    }
}

internal sealed class ImportMcp:ToolWindow
{
    internal ImportMcp(McpDraft[] drafts,int skipped):base("Review imported servers",552)
    {
        Text("Select a program to inspect. Each connection requires approval before discovery.");
        if(skipped>0)Text($"Skipped {skipped} unsupported entries. Only local programs with an optional script are supported.");
        var group=Studio.Group(Form);
        foreach(var draft in drafts)
        {
            var open=Button("Review…",()=>{
                if(new ConnectMcp(draft){Owner=this}.ShowDialog()==true)Feedback.Text="Connected "+draft.Name;
            });
            Studio.Row(group,draft.Name,open,draft.Program+(draft.Script==""?"":"\n"+draft.Script));
        }
        Finish();
    }
}

internal sealed class ConnectMcp:ToolWindow
{
    internal ConnectMcp(McpDraft? draft=null):base("Connect a server",518)
    {
        var name=Field("Name",draft?.Name??"");
        string exe=draft?.Program??"",script=draft?.Script??"";
        var programs=Studio.Group(Form,"Program","Choose a standalone server, or select a Python or Node interpreter and its script. Only local stdio and simple typed inputs are supported.");
        var selected=Studio.Text("",12,"Muted");selected.TextWrapping=TextWrapping.Wrap;selected.Margin=new(3,7,4,0);
        Studio.Link(programs,"Choose executable…","\uE756",()=>{
            var path=PickFile(this,"Program|*.exe");
            if(path=="")return;
            exe=path;selected.Text=exe+"\n"+script;
            if(name.Text=="")name.Text=Path.GetFileNameWithoutExtension(exe);
        });
        Studio.Link(programs,"Choose script…","\uE8A5",()=>{
            var path=PickFile(this,"Script|*.py;*.js;*.mjs");
            if(path=="")return;
            script=path;selected.Text=exe+"\n"+script;
        },"Optional");
        selected.Text=exe+(script==""?"":"\n"+script);
        Add(selected);
        Bar(Make("Review and connect…",async ()=>{
            if(!Manifest.Title(name.Text.Trim()) || exe=="")throw new FormatException("Give the server a name and select a local executable.");
            if(AppState.Servers.Any(s=>s.Name.Equals(name.Text.Trim(),StringComparison.OrdinalIgnoreCase)))
                throw new FormatException("That name is already connected.");
            var host=await McpHost.Identify(name.Text,exe,script,Stop.Token);
            Stop.Token.ThrowIfCancellationRequested();
            var review=new ReviewWindow("Run local server",host.Target+"\n\nSHA-256\n"+host.ProgramDigest+"\n"+host.ScriptDigest,false,"Run and discover",
                "This program can access files, run code or use the network as you. Review the program and its dependencies first."){Owner=this};
            if(review.ShowDialog()!=true || !AppState.Permissions().Enabled)return;
            Feedback.Text="Discovering compatible tools…";
            using var work=CancellationTokenSource.CreateLinkedTokenSource(Stop.Token,AppState.ToolStop.Token);
            var discovered=await host.Discover(true,AppState.Config.Offline,work.Token);
            work.Token.ThrowIfCancellationRequested();
            await AppState.SaveServers([..AppState.Servers,discovered]);
            if(!Stop.IsCancellationRequested)DialogResult=true;
        }));
        Finish();
    }
}
