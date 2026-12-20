namespace Lumen;

public partial class App
{
    Task<ImportResult>? applying;
    int applyGuard;
    internal async Task<ProfileData> ReadProfile(CancellationToken token)
    {
        if(SnippetsLocked)throw new InvalidOperationException("Unlock or recover your snippets before transferring a profile.");
        await FlushNotes();
        await writes;
        var notes=await Task.Run(()=>Book.Value.Snapshot(token),token);
        return new(Config,Snippets,Layouts,notes,Assistant,Commands,Models);
    }

    internal async Task<ImportResult> ApplyProfile(ProfileData before,ExchangePlan plan,FolderExchange? folder)
    {
        if(Exiting || Interlocked.CompareExchange(ref applyGuard,1,0)!=0)throw new InvalidOperationException("Another update is in progress.");
        try
        {
            await FlushNotes();
            await writes;
            if(!await commandWrite.WaitAsync(0))throw new InvalidOperationException("Another update is in progress.");
            try
            {
                if(!await assistantWrite.WaitAsync(0))throw new InvalidOperationException("Another update is in progress.");
                try { return await CommitProfile(before,plan,folder); }
                finally { assistantWrite.Release(); }
            }
            finally { commandWrite.Release(); }
        }
        finally { Interlocked.Exchange(ref applyGuard,0); }
    }
    async Task<ImportResult> CommitProfile(ProfileData before,ExchangePlan plan,FolderExchange? folder)
    {
        if(Config!=before.Config || Snippets!=before.Snippets || Layouts!=before.Layouts ||
            Assistant!=before.Assistant || Commands!=before.Commands || Models!=before.Models || Exiting)
            throw new InvalidOperationException("Settings changed. Review this preview again.");
        var open=floating.ToArray();
        foreach(var item in open)item.IsEnabled=false;
        try
        {
            applying=Task.Run(()=>ProfileFiles.Commit(Root,Book.Value,before,plan,folder));
            var result=await applying;
            var next=result.Data;
            Config=next.Config;Snippets=next.Snippets;Layouts=next.Layouts;
            Assistant=next.Assistant;Models=next.Models;
            UseCommands(next.Commands with{SafeMode=Commands.SafeMode});
            Theme.Apply(Config.Theme,Light);
            Register();Palette.RefreshAppearance();Palette.UpdateResults();
            foreach(var item in open.Where(x=>x.IsVisible))
                item.AfterRestore(next.Notes,plan.Changes);
            return result;
        }
        finally
        {
            applying=null;
            foreach(var item in open.Where(x=>x.IsVisible))item.IsEnabled=true;
        }
    }
}

public partial class NoteWindow
{
    internal void AfterRestore(Note[] active,ExchangeChange[] changes)
    {
        if(closing)return;
        if(changes.Any(x=>x.Item.Kind=="note" && x.Item.Id==current.Id))
        {
            if(active.FirstOrDefault(x=>x.Id==current.Id) is Note updated)SetDocument(updated,false);
            else
            {
                if(!IsLibrary){Close();return;}
                SetDocument(Draft(),false);
                Safe(()=>Reload(true));return;
            }
        }
        ExternalChange();
    }
}

public partial class Settings
{
    void DataPage()
    {
        void Present(TransferWindow dialog)
        {
            ShowTool(dialog);
            frame.Refresh();RefreshPage();
            if(dialog.Message!="")Notice(dialog.Message,dialog.Warning);
        }
        var device=Studio.Group(Page,"Personal data","Backups include active notes, snippets and preferences. Clipboard history, chats, passwords and AI memory stay on this PC.");
        Studio.Link(device,"Create encrypted backup","\uE896",()=>Present(new TransferWindow(TransferMode.Backup)),"Save a copy");
        Studio.Link(device,"Import a backup or pack","\uE8E5",()=>Present(new TransferWindow(TransferMode.Import)),"Preview first");
        Studio.Link(device,"Recovery copies","\uE81C",()=>Present(new TransferWindow(TransferMode.Recovery)),"This Windows account");
        var shared=Studio.Group(Page,"Across devices","Choose the same local folder on each computer. Use your existing sync service or an external drive. Lumen writes an encrypted file for each device when you run sync.");
        Studio.Link(shared,"Sync with a folder","\uE895",()=>Present(new TransferWindow(TransferMode.Folder)),"On demand");
        var packs=Studio.Group(Page,"Community","Select individual items to share as a readable pack. Command workflows and skills always import disabled.");
        Studio.Link(packs,"Create a community pack","\uE72D",()=>Present(new TransferWindow(TransferMode.Share)),"Choose items");
        Studio.Link(packs,"Extension packages","\uE74C",()=>Go("extensions"),"Review trusted code");
    }
}

internal sealed class UsageWindow:ToolWindow
{
    public UsageWindow():base("Local usage",492)
    {
        var display=Add(new StackPanel());
        void Render()
        {
            display.Children.Clear();
            var saved=AppState.Config;
            var seen=saved.Bindings.Where(x=>x.Value.Count>0).OrderByDescending(x=>x.Value.Count).ThenByDescending(x=>x.Value.Last).ToArray();
            var names=AppState.LocalCatalog().Concat(saved.SavedFiles()).Concat(Utilities.Symbols)
                .DistinctBy(x=>x.Id).ToDictionary(x=>x.Id,x=>x.Title);
            var overview=Studio.Group(display,"On this PC",saved.Personalize?
                "These counters help order launcher suggestions. Clearing them keeps your favorites, aliases and shortcuts.":"Personalization is off. New actions are not counted.");
            Studio.Row(overview,"Items used",Studio.Text(seen.Length.ToString("N0")));
            Studio.Row(overview,"Recorded uses",Studio.Text(seen.Sum(x=>(long)x.Value.Count).ToString("N0")));
            if(seen.Length==0)return;
            var most=Studio.Group(display,"Most used");
            foreach(var item in seen.Take(12))
            {
                var last=item.Value.Last is >=0 and <=253402300799?DateTimeOffset.FromUnixTimeSeconds(item.Value.Last).LocalDateTime.ToString("g"):"";
                Studio.Row(most,names.GetValueOrDefault(item.Key)??"Unavailable item",Studio.Text(item.Value.Count.ToString("N0"),13,"Accent",true),last);
            }
        }
        Render();
        Bar(Button("Clear usage…",()=>{
            if(MessageBox.Show(this,"Clear local usage? Favorites and shortcuts will stay.",Title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            AppState.Config=AppState.Config.ClearUsage();AppState.Save();Render();
        }));
        Finish();
    }
}
