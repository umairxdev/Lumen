using static Lumen.Studio;
using Microsoft.Win32;
namespace Lumen;

public partial class Settings
{
    internal ListBox? ClipTabs;
    int clipPart;
    static int ClipboardSection(string query)
    {
        var q=query.ToLowerInvariant().Split(' ',StringSplitOptions.RemoveEmptyEntries);
        bool Has(string words)=>q.Any(w=>w.Length>=3 && words.Split(' ').Any(x=>x.StartsWith(w,StringComparison.Ordinal)));
        return Has("shortcuts hotkey")?2:Has("paste pasting sequence enter newline copy plain rich images ocr recognition preview format")?1:
            Has("deleted clear limit storage retention days pause excluded capture forever unlimited")?0:-1;
    }
    void ClipboardPage()
    {
        var c=app.Clips;
        async void Apply(ClipOptions next)
        {
            if(writing)return;
            if((next.Days>0 && (c.Days==0 || next.Days<c.Days) ||
                next.Megabytes>0 && (c.Megabytes==0 || next.Megabytes<c.Megabytes)) &&
                !Confirm("This limit may permanently remove older unpinned entries. Apply it now?"))
            {RefreshPage();return;}
            await Change(async ()=>{
                await app.SetClips(next);
                if(c.Days!=next.Days || c.Megabytes!=next.Megabytes)
                    await app.ClipboardService.With(v=>{v.Retain(next.Days,next.Megabytes*1048576L,DateTimeOffset.UtcNow.ToUnixTimeSeconds());return true;});
            });
        }
        var status=Studio.Text(c.Enabled?c.Paused?"Capture paused":"Capture on":"Capture off",12,"Muted");
        status.Margin=new(0,0,6,0);HeaderActions.Children.Add(status);
        HeaderActions.Children.Add(Describe(Switch(c.Enabled,on=>Apply(c with{Enabled=on,Paused=false})),"Record clipboard history"));
        var tabs=ClipTabs=Describe(new ListBox{Style=(Style)FindResource("Segments")},"Clipboard settings");
        foreach(string label in new[]{"History","Pasting & preview","Shortcuts"})
        {
            var title=Studio.Text(label,12.5);title.TextAlignment=TextAlignment.Center;
            tabs.Items.Add(Describe(new ListBoxItem{Content=title,Cursor=Cursors.Hand,Padding=new(2,5,2,5)},label));
        }
        tabs.SelectedIndex=clipPart;
        var shell=new Border{CornerRadius=new(9),Child=tabs,Padding=new(3,1,3,1),Margin=new(0,0,0,18)};
        shell.SetResourceReference(Border.BackgroundProperty,"Inset");
        Page.Children.Add(shell);
        var body=new StackPanel();Page.Children.Add(body);
        tabs.SelectionChanged+=(_,e)=>{
            if(e.OriginalSource!=tabs || tabs.SelectedIndex<0)return;
            clipPart=tabs.SelectedIndex;
            body.Children.Clear();Scroll.ScrollToHome();ContentForPart();
        };
        ContentForPart();
        void ContentForPart()
        {
            if(clipPart==2)
            {
                var commands=Group(body,"Global shortcuts");
                foreach(var id in new[]{"clips","sequence","sequence-reset"})BindRow(commands,id);
                var keys=Group(body,"In Clipboard History");
                foreach(var (title,key) in new[]{("Paste or copy selected","Enter"),("Copy selected","Ctrl + Enter"),("Copy with mouse","Double-click"),("Paste as plain text","Ctrl + Shift + V"),("Quick Look preview","F3"),("Transform a copy","Ctrl + T"),("Pin or unpin","Ctrl + ."),("Rename entry","Ctrl + E"),("Save as note","Ctrl + N"),("Filter by type","Ctrl + P"),("Filter by app","Ctrl + Shift + P"),("Filter by date","Ctrl + D"),("Select multiple entries","Shift + ↑ / ↓"),("All actions","Ctrl + K")})
                    Row(keys,title,Studio.Text(key,12.5,"Muted"));
                return;
            }
            if(clipPart==0)
            {
                var g=Group(body,"Capture","Copies are encrypted locally. Pause before copying secrets.");
                if(c.Enabled)Row(g,"Pause capture",Switch(c.Paused,on=>Apply(c with{Paused=on})));
                ComboBox Limit(Dictionary<int,string> values,int current,string unit,Action<int> update)
                {
                    if(!values.ContainsKey(current))values.Add(current,current+" "+unit);
                    return Options([..values.Values,"Custom…"],values[current],value=>{
                        if(value!="Custom…"){update(values.First(x=>x.Value==value).Key);return;}
                        var d=new CustomLimit(unit,current);
                        if(ShowTool(d))update(d.Limit);else RefreshPage();
                    },164);
                }
                Row(g,"Keep unpinned entries",Limit(new(){{1,"1 day"},{7,"1 week"},{30,"1 month"},{90,"3 months"},{180,"6 months"},{365,"1 year"},{0,"Forever"}},c.Days,"days",days=>Apply(c with{Days=days})));
                Row(g,"Storage limit",Limit(new(){{100,"100 MB"},{250,"250 MB"},{500,"500 MB"},{1024,"1 GB"},{5120,"5 GB"},{0,"Unlimited"}},c.Megabytes,"MB",mb=>Apply(c with{Megabytes=mb})));
                var exclusions=c.Exclusions.Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
                Link(g,"Excluded applications","\uE8F0",()=>{
                    var editor=new ExclusionsDialog(exclusions);
                    if(ShowTool(editor))Apply(c with{Exclusions=editor.Output});
                },exclusions.Length+" apps");
                var storage=Group(body,"Saved on this PC","Pins are exempt from limits. Sizes exclude database overhead.");
                var used=Studio.Text("Checking…",12.5,"Muted");
                var pinned=Studio.Text("",12.5,"Muted");
                Row(storage,"Unpinned",used,"","\uE77F");
                Row(storage,"Pinned",pinned,"","\uE718");
                Link(storage,"Clear history…","\uE74D",()=>{if(ShowTool(new ClearClips()))RefreshPage();},"Choose time range");
                _=ShowStorage();
                async Task ShowStorage()
                {
                    try
                    {
                        var data=await app.ClipboardService.Usage();
                        used.Text=ClearClips.DescribeSize(data.Regular,data.RegularBytes);
                        pinned.Text=ClearClips.DescribeSize(data.Pinned,data.PinnedBytes);
                    }
                    catch(Exception){used.Text=pinned.Text="Unavailable";}
                }
                return;
            }
            Pasting();
        }
        void Pasting()
        {
            var g=Group(body,"Pasting");
            Row(g,"When I press Enter",Options(["Paste to active app","Copy to clipboard"],c.PrimaryCopy?"Copy to clipboard":"Paste to active app",x=>Apply(c with{PrimaryCopy=x=="Copy to clipboard"}),164));
            Row(g,"Prefer plain text",Switch(c.PreferPlain,x=>Apply(c with{PreferPlain=x})));
            Row(g,"Move reused items to the top",Switch(c.MoveToTop,x=>Apply(c with{MoveToTop=x})));
            Row(g,"Reset paste sequence after",Options(["3 seconds","5 seconds","10 seconds","30 seconds","1 minute"],c.SequenceSeconds==60?"1 minute":c.SequenceSeconds+" seconds",
                value=>Apply(c with{SequenceSeconds=value=="1 minute"?60:int.Parse(value.Split(' ')[0])})));
            Row(g,"New line after each text item",Switch(c.SequenceNewLine,x=>Apply(c with{SequenceNewLine=x})),
                "Only for Paste Sequentially. Images and files stay unchanged.");
            g=Group(body,"Preview and search");
            Row(g,"Show entry details",Switch(c.ShowInfo,x=>Apply(c with{ShowInfo=x})));
            Row(g,"Recognize text in images",Switch(c.Recognize,x=>Apply(c with{Recognize=x})),"Search future screenshots using on-device text recognition.");
            if(c.Recognize)Row(g,"Recognition mode",Options(["Fast","Detailed"],c.Accurate?"Detailed":"Fast",x=>Apply(c with{Accurate=x=="Detailed"})));
        }
    }
}

internal sealed class CustomLimit:ToolWindow
{
    internal int Limit;
    public CustomLimit(string unit,int value):base("Custom limit",366)
    {
        var text=Field("Limit in "+unit,value>0?value.ToString():"");
        var save=Button("Apply",()=>{
            if(!int.TryParse(text.Text,out Limit) || Limit<1 || Limit>1000000){Feedback.Text="Use a whole number from 1 to 1,000,000.";return;}
            DialogResult=true;
        });
        save.IsDefault=true;
        Bar(Button("Cancel",Close),save);Finish();Loaded+=(_,_)=>{text.Focus();text.SelectAll();};
    }
}

internal sealed class ExclusionsDialog:ToolWindow
{
    internal string Output="";
    public ExclusionsDialog(string[] initial):base("Excluded applications",454)
    {
        var entries=new SortedSet<string>(initial,StringComparer.OrdinalIgnoreCase);
        Text("Skip copies from these Windows processes. Existing entries are kept.");
        var list=Add(new StackPanel{Margin=new(0,5,0,8)});
        var name=Field("Process name or executable");
        void Render()
        {
            list.Children.Clear();
            var group=Studio.Group(list);
            foreach(var item in entries)
            {
                string current=item;
                Studio.Row(group,item,Studio.Icon("\uE711","Remove "+item,()=>{entries.Remove(current);Render();},10),"","\uE7F4");
            }
            if(entries.Count==0)list.Children.Add(Studio.Text("No applications excluded",13,"Muted"));
        }
        void AddProcess()
        {
            var text=name.Text.Trim();
            if(text.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))text=text[..^4];
            if(text.Length is 0 or >255 || text.Contains(';') || text.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
            {Feedback.Text="Enter a process name or choose an .exe file.";return;}
            entries.Add(text);name.Clear();Feedback.Text="";Render();
        }
        var browse=Studio.Icon("\uE8B7","Browse for an application",()=>{
            var picker=new OpenFileDialog{Title="Choose an application",Filter="Applications|*.exe",CheckFileExists=true};
            if(picker.ShowDialog(this)==true){name.Text=Path.GetFileName(picker.FileName);AddProcess();}
        });
        var add=Studio.Icon("\uE710","Add process",AddProcess);
        Form.Children.Remove(name);
        var entry=Add(new DockPanel());
        Studio.Dock(entry,add,System.Windows.Controls.Dock.Right);Studio.Dock(entry,browse,System.Windows.Controls.Dock.Right);entry.Children.Add(name);
        name.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;AddProcess();}};
        Render();
        var save=Button("Done",()=>{
            if(name.Text.Trim()!=""){AddProcess();if(name.Text.Trim()!="")return;}
            Output=string.Join(';',entries);DialogResult=true;
        });
        save.IsDefault=true;
        var defaults=Button("Restore defaults",()=>{
            entries.Clear();
            foreach(var item in new ClipOptions().Exclusions.Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
                entries.Add(item);
            Render();
            Feedback.Text="Default password-manager exclusions restored.";
        });
        Bar(defaults,Button("Cancel",Close),save);Finish();
    }
}
