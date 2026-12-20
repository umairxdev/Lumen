namespace Lumen;

public partial class App
{
    internal McpHost[] Servers=[];
    internal ToolEvent[] ToolHistory=[];
    internal CancellationTokenSource ToolStop=new();
    readonly Dictionary<string,string> dailyResults=[];
    readonly SemaphoreSlim assistantWrite=new(1,1);
    System.Threading.Timer? toolAlarm;
    long scheduleVersion;
    string HostsFile=>Path.Combine(Root,"local-tools.json");
    string HistoryFile=>Path.Combine(Root,"tool-activity.json");

    internal void LoadServers()
    {
        try
        {
            var servers=Disk.Load<McpHost[]>(HostsFile)??[];
            foreach(var server in servers)server.Validate();
            if(servers.DistinctBy(x=>x.Id).Count()==servers.Length)Servers=servers;
        }
        catch{Servers=[];}
        ToolHistory=(Disk.Load<ToolEvent[]>(HistoryFile)??[]).Where(x=>x!=null && x.Utc is >=0 and <=253402300799 &&
            x.Category is "Calculator" or "Tool" or "Extension" or "Local MCP" or "New note" or "Calendar" or "Notes" or "Files" &&
            Enum.IsDefined(x.Outcome)).TakeLast(200).ToArray();
    }
    internal async Task SaveServers(McpHost[] hosts)
    {
        if(Exiting)return;
        await assistantWrite.WaitAsync();
        try
        {
            await Task.Run(()=>{foreach(var host in hosts)host.Validate();Disk.Save(HostsFile,hosts);});
            Servers=hosts;
            var next=Assistant with{Allowed=Assistant.Allowed.Where(key=>!key.StartsWith("mcp:") ||
                hosts.Any(x=>key.StartsWith("mcp:"+x.Id+"/",StringComparison.Ordinal))).ToArray()};
            await Task.Run(()=>{next.CheckTools();Disk.Save(Path.Combine(Root,"assistant.json"),next);});
            Assistant=next;
            PlanDaily();
            Palette.UpdateResults();
        }
        finally{assistantWrite.Release();}
    }
    internal ToolPolicy Permissions()
    {
        bool safe=Commands.SafeMode;
        var external=Config.Offline || safe?[]:Servers.SelectMany(s=>s.Commands()).ToArray();
        return new(Assistant.Tools && !Exiting && !safe,Assistant.Allowed,
            [..AssistantTool.Local,..AssistantTool.Extensions(Commands,Config.Offline),..external]);
    }
    internal void RecordTool(ToolEvent evt)
    {
        if(!Assistant.RecordTools)return;
        ToolHistory=ToolHistory.Append(evt).TakeLast(200).ToArray();
        StoreHistory();
    }
    void StoreHistory()
    {
        var records=ToolHistory;
        writes=writes.ContinueWith(_=>{
            try{Disk.Save(HistoryFile,records,false);}
            catch{Dispatcher.InvokeAsync(()=>Notify("Could not save tool activity."));}
        },TaskScheduler.Default);
    }
    internal void ClearTools(){ToolHistory=[];StoreHistory();}
    internal void ResetToolSession()
    {
        var old=ToolStop;
        ToolStop=new();
        try{old.Cancel();}catch{}
        dailyResults.Clear();
        PlanDaily();
    }
    internal async void ShutOffTools()
    {
        ToolStop.Cancel();
        Assistant=Assistant with{Tools=false};
        PlanDaily();
        try{await SaveAssistant(Assistant);Notify("AI tools are off.");}
        catch{Notify("Tools are off for this session. Could not save the change.");}
    }
    internal IEnumerable<Entry> Skills()
    {
        if(!Assistant.Tools || Commands.SafeMode)yield break;
        foreach(var item in Assistant.Skills.Where(s=>s.Enabled))
            yield return new("skill:"+item.Id,Kind.Command,item.Name,item.Id,"AI skill");
        if(dailyResults.Count>0)yield return new("skill-results",Kind.Command,"Daily Skill Results","skill-results","This session");
    }
    internal string DailyResults()=>string.Join("\n\n",Assistant.Skills.Where(s=>dailyResults.ContainsKey(s.Id))
        .Select(s=>s.Name+"\n"+dailyResults[s.Id]));

    internal void PlanDaily()
    {
        long version=++scheduleVersion;
        toolAlarm?.Dispose();
        toolAlarm=null;
        if(Exiting || !Assistant.Tools || Commands.SafeMode || Assistant.Schedule.Length==0)return;
        var now=DateTimeOffset.Now;
        var eligible=Assistant.Schedule.Where(t=>Assistant.Skills.Any(s=>s.Id==t.SkillId && s.Enabled && s.CanSchedule &&
            s.Steps.All(x=>Assistant.Allowed.Contains(x.Tool)))).Select(t=>(t.SkillId,due:t.Next(now,TimeZoneInfo.Local))).OrderBy(x=>x.due).ToArray();
        if(eligible.Length==0)return;
        var due=eligible[0].due;
        var ids=eligible.Where(x=>x.due==due).Select(x=>x.SkillId).ToArray();
        toolAlarm=new System.Threading.Timer(_=>Dispatcher.InvokeAsync(async ()=>{
            if(version!=scheduleVersion || Exiting)return;
            PlanDaily();
            if(DateTimeOffset.Now<due || DateTimeOffset.Now-due>TimeSpan.FromMinutes(5))return;
            var token=ToolStop.Token;
            foreach(string id in ids)
            {
                if(token.IsCancellationRequested)return;
                var skill=Assistant.Skills.SingleOrDefault(s=>s.Id==id && s.Enabled && s.CanSchedule);
                if(skill==null)continue;
                try
                {
                    var output=await ToolPlan.Run(skill.Steps,ToolOrigin.Scheduled,"",Permissions,(_,_)=>Task.FromResult(false),
                        ReadBrief,RecordTool,token);
                    if(token.IsCancellationRequested)return;
                    dailyResults[id]=DateTime.Now.ToString("g")+"\n"+output;
                    Notify("A local brief is ready. Search for Daily Skill Results.");
                }
                catch(OperationCanceledException){return;}
                catch{Notify("A local brief could not run. Check AI tool permissions.");}
            }
        }),null,due-now+TimeSpan.FromMilliseconds(50),Timeout.InfiniteTimeSpan);
    }

    internal Task<string> ReadBrief(ToolCall request,CancellationToken token)
    {
        var events=Events;
        var rates=Config.Rates;
        return Task.Run(()=>{
            token.ThrowIfCancellationRequested();
            if(request.Definition.Id=="calculate")
                return Calculator.Evaluate(request.Arguments["expression"],rates)?.Target??throw new FormatException("Could not calculate that expression.");
            if(request.Definition.Id!="agenda")throw new UnauthorizedAccessException();
            var now=DateTimeOffset.Now;
            var entries=events.Where(x=>x.Scheduled).SelectMany(x=>x.Instances(now,now.AddHours(24)))
                .Where(x=>x.Start>=now).OrderBy(x=>x.Start).Take(50).Select(x=>x.Display).ToArray();
            return entries.Length==0?"No upcoming events.":string.Join("\n",entries);
        },token);
    }

    internal async Task<string> RunTool(Window owner,ToolCall call,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string id=call.Definition.Id;
        if(AssistantTool.Automatic(id))return await ReadBrief(call,token);
        if(id=="new-note")
        {
            await Task.Run(()=>Book.Value.Save(Guid.NewGuid().ToString("N"),call.Arguments["text"],false),token);
            NotesChanged();
            return "Saved a new note.";
        }
        if(id=="find-note")
        {
            await FlushNotes();
            token.ThrowIfCancellationRequested();
            var picker=new ToolNotePicker(call.Arguments["query"]){Owner=owner};
            using var close=token.Register(()=>Dispatcher.InvokeAsync(()=>{if(picker.IsVisible)picker.Close();}));
            if(picker.ShowDialog()!=true || picker.Chosen==null)throw new OperationCanceledException();
            return picker.Chosen.Body;
        }
        if(id=="find-file")
        {
            var index=Files.Index??throw new InvalidOperationException("The file index is unavailable.");
            var prefs=Config;
            var matches=await Task.Run(()=>index.Query(FileQuery.Parse("file "+call.Arguments["query"]),prefs,token),token);
            return matches.Length==0?"No matching files.":string.Join("\n",matches.Take(12).Select(x=>x.Item.Target));
        }
        if(Config.Offline || Commands.SafeMode)throw new UnauthorizedAccessException();
        if(id.StartsWith("addon:") && id[6..].Split('/') is [var key,var name])
        {
            var addon=Commands.Installed.Single(a=>(a.Package.Id==key || a.Folder==key) && a.Enabled && a.Package.Permissions.Contains("tools"));
            var command=addon.Package.Commands.Single(c=>c.Id==name && c.Output=="text");
            var result=await CommandHost.Invoke(Root,addon,command,call.Arguments,Config.Offline,token);
            return result.Text;
        }
        if(id.StartsWith("mcp:") && id[4..].Split('/') is [var host,var tool])
            return await Servers.Single(x=>x.Id==host).Invoke(tool,call.Arguments,true,Config.Offline,token);
        throw new UnauthorizedAccessException("Unknown tool.");
    }
}
