using Regex = System.Text.RegularExpressions.Regex;

namespace Lumen;

public partial class App
{
    internal ClipboardAccess ClipboardService=null!;
    internal ClipOptions Clips=new();
    internal Snippet[] Snippets=[];
    internal bool SnippetsLocked;
    internal async Task SetClips(ClipOptions next)
    {
        var previous=Clips;
        var handle=new WindowInteropHelper(Palette).Handle;
        if(!next.Enabled || next.Paused)ClipboardService.Configure(handle,next);
        try
        {
            await Task.Run(()=>Disk.Save(Path.Combine(Root,"privacy.json"),next));
            ClipboardService.Configure(handle,next);
            Clips=next;
        }
        catch
        {
            ClipboardService.Configure(handle,previous);
            await Task.Run(()=>Disk.Save(Path.Combine(Root,"privacy.json"),previous));
            throw;
        }
    }
    internal void LoadPersonalTools()
    {
        Clips=ClipOptions.Load(Root);
        try { Snippets=Snippet.Load(Root); }
        catch(Exception) { SnippetsLocked=true; }
    }
    // Resolve dynamic commands on the dispatcher once per immutable profile revision.
    // A ranking task can then enumerate this snapshot safely while settings change.
    (Entry[] Apps, Preferences Config, Snippet[] Snippets, Library Commands, AssistantSettings Assistant,
        Layout[] Layouts, bool Winget, bool Brief)? revision;
    Entry[]? searchable;
    internal Entry[] SearchSnapshot()
    {
        var state=(Catalog,Config,Snippets,Commands,Assistant,Layouts,HasWinget,dailyResults.Count>0);
        if(searchable==null || revision!=state)
        {
            searchable=LocalCatalog().Concat(Config.SavedFiles()).ToArray();
            revision=state;
        }
        return searchable;
    }
    internal IEnumerable<Entry> LocalCatalog() => Catalog.Concat(Builtins.Catalog(Config.Offline,HasWinget)).Concat(WritingCommands()).Concat(Skills()).Concat(DesktopCommands()).Concat(Commands.Catalog(Config.Offline)).Concat(Snippets.Select(x=>x.ToEntry()));
}

public partial class Palette
{
    Vault.Sequence? sequence;
    Match[] LocalResults(IEnumerable<Entry> items,string query,Preferences prefs,Snippet[] snippets,CancellationToken token)
    {
        if(query.StartsWith("ai ",StringComparison.OrdinalIgnoreCase))
        {
            // A real command name still wins over the free-form prompt prefix.
            var explicitCommands=Search.Rank(items.Where(x=>x.Type==Kind.Command &&
                x.Title.StartsWith(query,StringComparison.OrdinalIgnoreCase)),query,prefs,token);
            return [..explicitCommands,new(new("ai-prompt",Kind.Command,"Ask in Quick AI",query[3..],query[3..]),1000,[])];
        }
        if(query.StartsWith("kill ",StringComparison.OrdinalIgnoreCase))
            return [new(new("kill",Kind.Command,"Review matching processes",query[5..],query[5..]),3000,[])];
        if(Agenda.Parse(query,DateTimeOffset.Now) is Appointment timer)
            return [new(new("start-timer",Kind.Command,timer.Type=="remind"?"Set reminder":"Start "+timer.Title,query,timer.Display),2900,[])];
        if(query.StartsWith("note ",StringComparison.OrdinalIgnoreCase))
            return [new(new("capture",Kind.Note,"Save note",query[5..],query[5..]),3000,[])];
        if(query.StartsWith("notes ",StringComparison.OrdinalIgnoreCase))
        {
            try { return app.Book.Value.Search(query[6..],token,48).Select(x=>new Match(x.Entry(),2000,[])).ToArray(); }
            catch (Microsoft.Data.Sqlite.SqliteException) { return []; }
        }
        var local=Utilities.Results(query,items,prefs,token);
        if (snippets.Length==0) return local;
        var extra=snippets.Where(s => s.Alias.Equals(query,StringComparison.OrdinalIgnoreCase) ||
            s.Tags.Contains(query,StringComparison.OrdinalIgnoreCase) || s.Folder.Contains(query,StringComparison.OrdinalIgnoreCase))
            .Select(s=>new Match(s.ToEntry(),s.Alias.Equals(query,StringComparison.OrdinalIgnoreCase)?1800:600,[]));
        return Search.Merge(local.Concat(extra));
    }
    bool Own(Window window)
    {
        modal=true;
        if(IsVisible) window.Owner=this;
        else window.WindowStartupLocation=WindowStartupLocation.CenterScreen;
        window.Topmost=true;
        try { return window.ShowDialog()==true; }
        finally { modal=false; if(IsVisible) { Activate();Input.Focus(); } }
    }
    async Task<bool> PersonalAction(Entry entry,Operation op)
    {
        try
        {
            bool handled=await RunPersonal(entry,op);
            if(handled && op==Operation.Execute && entry.Type==Kind.Command &&
                (entry.Id is "chat" or "ai-settings" or "models" or "calendar" or "watch" or "clock" or "notes" or "daily" or "new-note"
                    or "clips" or "snippets" or "links" or "folders" or "extensions" or "run-command" or "dictation" or "translate"
                    or "autoquit" or "installed" or "switch" or "manage-layouts" or "process" or "dev" or "version"
                || entry.Id.StartsWith("system:") || entry.Id.StartsWith("window:") || entry.Id.StartsWith("dev:")))
                RecordUse(entry);
            return handled;
        }
        catch(Exception e){app.Notify(e.Message);return true;}
    }
    async Task<bool> RunPersonal(Entry entry,Operation op)
    {
        if (entry.Type==Kind.Note || entry.Id is "notes" or "daily" or "new-note")
        {
            string id=entry.Target;
            if(entry.Id=="notes")
            {
                Dismiss(false);app.ShowNote(library:true);return true;
            }
            if(entry.Id=="daily") id="daily-"+DateTime.Today.ToString("yyyy-MM-dd");
            if(entry.Id is "new-note" or "capture") id=Guid.NewGuid().ToString("N");
            Dismiss(false);
            if(entry.Id=="daily" && await Task.Run(()=>app.Book.Value.IsTrashed(id)))
            {
                if(MessageBox.Show("Today’s note is in Trash. Restore it?",Brand.Name,MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return true;
                await Task.Run(()=>app.Book.Value.Trash(id,true));
            }
            var note=entry.Id=="new-note"?new Note(id,"",false,DateTimeOffset.UtcNow.ToUnixTimeSeconds()):
                await Task.Run(()=>app.Book.Value.Get(id) ?? app.Book.Value.Save(id,
                entry.Id=="capture"?entry.Target:entry.Id=="daily"?"# "+DateTime.Today.ToString("D")+Environment.NewLine:"",false));
            if(entry.Id=="capture"){app.Notify("Note saved.");app.NotesChanged();}
            else app.ShowNote(note);
            return true;
        }
        if (entry.Type==Kind.Snippet)
        {
            if (app.Snippets.FirstOrDefault(x=>x.Id==entry.Target) is Snippet snippet) await Insert(snippet,op==Operation.Copy);
            return true;
        }
        if(entry.Type!=Kind.Command) return false;
        if(entry.Id=="calc-history"){CalculatorHistory();return true;}
        if(entry.Id is "chat" or "ai-settings" or "ai-tools" or "ai-prompt" or "skill-results" || entry.Id.StartsWith("skill:") || entry.Id.StartsWith("write:",StringComparison.Ordinal)){await OpenWriting(entry);return true;}
        if(entry.Id is "dictation" or "translate" or "models"){await OpenLanguage(entry.Id);return true;}
        if(entry.Id is "run-command" or "extensions" || entry.Id.StartsWith("addon:") || entry.Id.StartsWith("chain:"))
        {
            await RunExtension(entry);
            return true;
        }
        switch(entry.Id)
        {
            case "updates": Own(new UpdatesWindow());return true;
            case "usage": Own(new UsageWindow());return true;
            case "data": Settings("data");return true;
            case "calendar": Own(new ScheduleWindow()); return true;
            case "watch": case "clock": Dismiss(false);app.ShowClock(entry.Id=="watch"?"watch":null);return true;
            case "start-timer": case "pomodoro":
                var timer=Agenda.Parse(entry.Id=="pomodoro"?"pomodoro 25m":entry.Target,DateTimeOffset.Now)!;
                if(timer.Type is "focus" or "pomodoro" && app.ActiveFocus!=null)
                {
                    modal=true;
                    try
                    {
                        if(MessageBox.Show("Replace the current focus session?",Brand.Name,MessageBoxButton.OKCancel,
                            MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return true;
                    }
                    finally{modal=false;}
                }
                Dismiss(false);
                app.AddTimer(timer);
                if(timer.Type=="remind")app.Notify(timer.Display);else app.ShowClock(timer.Type,timer.Id);
                return true;
            case "sequence-reset":
                sequence=null;Dismiss(true);app.Notify("Paste sequence reset.");return true;
            case "sequence":
                if(!app.Clips.Enabled){Settings("clips");return true;}
                if(executing)return true;
                executing=true;
                try
                {
                    var destination=previous;
                    Dismiss(false);
                    var step=await app.ClipboardService.With(v=>v.Sequential(sequence,Environment.TickCount64,app.Clips.SequenceSeconds));
                    var clip=app.Clips.SequenceNewLine?await Task.Run(()=>ClipSequence.AddLine(step.Item)):step.Item;
                    await app.ClipboardService.Paste(clip,destination,plain:clip.Png==null && clip.Files==null && app.Clips.PreferPlain);
                    sequence=step.Next;
                }
                finally{executing=false;}
                return true;
            case "clips":
                await ShowClipboard();
                return true;
            case "snippets":
                if (app.SnippetsLocked) throw new InvalidOperationException("Cannot decrypt snippets. Check the Windows account and backup.");
                Own(new SnippetsWindow());
                app.Register();
                break;
            case "links": Own(new LinksWindow()); break;
            case "folders":Settings("files");return true;
            default: return await WindowsAction(entry);
        }
        warmCatalog=null;
        if(actionTarget!=null) Back(); else UpdateResults();
        return true;
    }
    async Task Insert(Snippet item,bool copy)
    {
        if (executing) return;
        executing=true;
        try
        {
            Dictionary<string,string> values=[];
            var fields=Regex.Matches(item.Body,@"\{ask:([^{}]{1,128})\}").Select(x=>x.Groups[1].Value).Distinct().ToArray();
            if(fields.Length>0)
            {
                var prompt=new PromptWindow(item.Name,fields);
                if(!Own(prompt)) return;
                values=prompt.Values;
            }
            var target=previous;
            var clip=item.Body.Contains("{clipboard}") ? await app.ClipboardService.ReadText() : "";
            var expanded=item.Expand(DateTime.Now,clip,values);
            Dismiss(false);
            if(copy) await app.ClipboardService.Copy(Lumen.Windows.Clip.FromText(expanded.Text));
            else await app.ClipboardService.Paste(Lumen.Windows.Clip.FromText(expanded.Text),target,expanded.Left);
        }
        catch(Exception e){app.Notify(e.Message);}
        finally {executing=false;}
    }
}
