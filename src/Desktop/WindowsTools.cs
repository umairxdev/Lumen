using Lumen.Windows;

namespace Lumen;

public partial class App
{
    internal AutoClose? Auto;
    internal CloseRule[] Rules=[];
    internal WindowsManager WM=new();
    internal Layout[] Layouts=[];
    internal IEnumerable<Entry> DesktopCommands()=>Layouts.Select(x=>new Entry("layout:"+x.Id,Kind.Command,x.Name,x.Id,"Apply layout"));
    internal bool HasWinget;
    internal async Task SaveLayouts(Layout[] layouts)
    {
        await Task.Run(()=>Disk.Save(Path.Combine(Root,"layouts.json"),layouts));
        Layouts=layouts;
        Register();
    }
}
public partial class Palette
{
    async Task<bool> WindowsAction(Entry item)
    {
        string id=item.Id;
        if(id=="dev" || id.StartsWith("dev:"))
        {
            var target=previous;
            var window=new DeveloperWindow(item.Target,target);
            if(Own(window) && window.PasteResult is string result)
            {
                Dismiss(false);
                await app.ClipboardService.Paste(Lumen.Windows.Clip.FromText(result),target);
            }
            return true;
        }
        if(id.StartsWith("capture:"))
        {
            var target=previous;
            Dismiss(false);
            var png=await CaptureWindow.Grab(item.Target,target);
            if(png!=null) new CaptureWindow(png,item.Target).Show();
            return true;
        }
        if (id.StartsWith("window:"))
        {
            var target=previous;
            Dismiss(false);
            await actions.Run(()=>{app.WM.Apply(target,item.Target);return true;});
            return true;
        }
        if(id.StartsWith("layout:"))
        {
            var layout=app.Layouts.Single(x=>x.Id==item.Target);
            Dismiss(false);
            int moved=await actions.Run(()=>app.WM.Restore(layout));
            app.Notify($"Moved {moved} of {layout.Tiles.Length} windows. Use Undo Layout to restore.");
            return true;
        }
        if(id.StartsWith("power:"))
        {
            if(!Confirm($"{item.Target} this PC now? Save your work first.")) return true;
            Dismiss(false);
            await Task.Run(()=>SystemTools.PowerAction(item.Target,true));
            return true;
        }
        if(id.StartsWith("system:"))
        {
            Dismiss(true);
            await actions.Run(()=>{SystemTools.Execute(item.Target);return true;});
            return true;
        }
        switch(id)
        {
            case "github":Own(new GitHubWindow());return true;
            case "spotify":Own(new SpotifyWindow());return true;
            case "autoquit":Own(new AppRules());return true;
            case "installed":Own(new InstalledWindow());return true;
            case "arrange":
                var handle=previous;
                bool wasOpen=IsVisible;
                var original=await actions.Run(()=>WindowsManager.Inspect(handle))??throw new InvalidOperationException("Select a movable window first.");
                if(previous!=handle || app.Exiting || wasOpen!=IsVisible)return true;
                var picker=new SnapWindow(original.Title);
                if(Own(picker) && picker.Choice is string zone)
                {
                    Dismiss(false);
                    await actions.Run(()=>{
                        if(WindowsManager.Inspect(handle)?.Pid!=original.Pid)throw new InvalidOperationException("The original window closed.");
                        app.WM.Apply(handle,zone);
                        return true;
                    });
                }
                return true;
            case "switch":
                var windows=new SwitchWindow();
                if(Own(windows) && windows.Selected!=null)
                {
                    Dismiss(false); WindowsManager.Switch(windows.Selected);
                }
                return true;
            case "layouts":
                var name=new PromptWindow("Save current window layout",["Name"]);
                if(Own(name) && name.Values["Name"].Trim() is {Length:>0} title)
                {
                    var layout=await Task.Run(()=>app.WM.Capture(title));
                    await app.SaveLayouts([..app.Layouts,layout]);
                    Dismiss(true);
                    app.Notify($"Saved {layout.Tiles.Length} positions. Search for {title} to apply.");
                }
                return true;
            case "manage-layouts": Own(new LayoutsWindow());warmCatalog=null;UpdateResults();return true;
            case "kill":case "process":
                Own(new TaskWindow(id=="kill"?item.Target:""));return true;
            case "version":
                await actions.Run(()=> { Clipboard.SetText("Windows "+(Environment.OSVersion.Version.Build>=22000?11:10)+" · "+Environment.OSVersion.Version);return true; });
                Dismiss(true);return true;
            case "packages":Own(new PackageWindow());return true;
            default:return false;
        }
    }
    bool Confirm(string text)
    {
        modal=true;
        try
        {
            return (IsVisible ? MessageBox.Show(this,text,Brand.Name,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No):
                MessageBox.Show(text,Brand.Name,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)) == MessageBoxResult.Yes;
        }
        finally { modal=false; }
    }
}
public sealed class SwitchWindow : ToolWindow
{
    public WindowItem? Selected;
    public SwitchWindow():base("Switch windows",620)
    {
        var text=Field("Filter windows");
        var rows=Add(new ListBox { DisplayMemberPath=nameof(WindowItem.Display),Height=260,Margin=new(0,8,0,0) });
        List<WindowItem> snapshot=[];
        void Filter()
        {
            rows.ItemsSource=snapshot.Where(x=>x.Display.Contains(text.Text,StringComparison.OrdinalIgnoreCase)).ToList();
            rows.SelectedIndex=rows.Items.Count==0?-1:0;
        }
        void Select()
        {
            if(rows.SelectedItem is WindowItem item){Selected=item;DialogResult=true;}
        }
        text.TextChanged+=(_,_)=>Filter();
        text.PreviewKeyDown+=(_,e)=>
        {
            if(e.Key is Key.Down or Key.Up && rows.Items.Count>0)
            {rows.SelectedIndex=Math.Clamp(rows.SelectedIndex+(e.Key==Key.Down?1:-1),0,rows.Items.Count-1);rows.ScrollIntoView(rows.SelectedItem);e.Handled=true;}
        };
        var pick=Button("Switch",Select);
        pick.IsDefault=true;
        Bar(pick);
        rows.MouseDoubleClick+=(_,_)=>Select();
        Loaded+=async (_,_)=>{text.Focus();snapshot=await Task.Run(WindowsManager.List);Filter();};
    }
}
public sealed class TaskWindow : ToolWindow
{
    readonly TextBox filter;
    readonly ListBox rows;
    List<TaskInfo> snapshot=[];
    public TaskWindow(string query):base("Process manager",645)
    {
        filter=Field("Filter by process name or PID",query);
        rows=Add(new ListBox { Height=290,DisplayMemberPath=nameof(TaskInfo.Display),Margin=new(0,8,0,0) });
        filter.TextChanged+=(_,_)=>Filter();
        Text("A snapshot of accessible processes. CPU time is cumulative. Close requests let apps ask about unsaved work.");
        Bar(Make("Refresh",Reload),Make("File location",async () =>
        {
            if(rows.SelectedItem is TaskInfo {Path:not null} item)
                await Task.Run(()=>Apps.Launch(IndexedPath.Entry(item.Path,false),Operation.Reveal));
        }),Make("Request close",()=>CloseSelected(false)),Make("Force end…",()=>CloseSelected(true)));
        Finish();
        Loaded+=async (_,_)=>{filter.Focus();await Reload();};
    }
    void Filter()
    {
        rows.ItemsSource=snapshot.Where(x=>x.Name.Contains(filter.Text,StringComparison.OrdinalIgnoreCase)||x.Pid.ToString()==filter.Text).ToList();
        rows.SelectedIndex=rows.Items.Count==0?-1:0;
    }
    async Task Reload()
    {
        try { snapshot=await Task.Run(()=>SystemTools.Processes(Stop.Token));Filter(); }
        catch(Exception){Feedback.Text="Process snapshot unavailable.";}
    }
    async Task CloseSelected(bool force)
    {
        if(rows.SelectedItem is not TaskInfo item)return;
        string action=force?"Force termination can lose unsaved work. End":"Ask Windows to close";
        if(MessageBox.Show(this,$"{action} {item.Name} (PID {item.Pid})?\n{item.Path}",Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        await Task.Run(()=>SystemTools.Close(item,force,true));
        Feedback.Text="Request sent.";
        await Reload();
    }
}
public sealed class LayoutsWindow : ToolWindow
{
    public LayoutsWindow():base("Saved layouts")
    {
        var rows=Add(new ListBox { Height=180,ItemsSource=AppState.Layouts,DisplayMemberPath=nameof(Layout.Name) });
        Text("Search a layout name from the launcher. Ctrl+K assigns a shortcut. Windows are matched by app and order.");
        Bar(Make("Remove selected",async ()=>
        {
            if(rows.SelectedItem is not Layout item)return;
            await AppState.SaveLayouts(AppState.Layouts.Where(x=>x!=item).ToArray());
            rows.ItemsSource=AppState.Layouts;
        }));
        Finish();
    }
}
public sealed class PackageWindow : ToolWindow
{
    public PackageWindow():base("WinGet · Online",630)
    {
        var query=Field("Query or exact package ID");
        var output=Field("Results from the winget source","",10);
        output.IsReadOnly=true;output.FontFamily=new("Consolas");
        async Task Run(string action)
        {
            string text=query.Text.Trim();
            if (MessageBox.Show(this,$"{action} “{text}” using the online winget source? Windows may ask for additional consent.",Title,MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
            var args=SystemTools.PackageArgs(action,text,AppState.Config.Offline,true);
            output.Text=await Task.Run(()=>SystemTools.Package(args,Stop.Token));
        }
        Bar(Make("Search",()=>Run("search")),Make("Install…",()=>Run("install")),Make("Update…",()=>Run("upgrade")));
        Finish();
    }
}
