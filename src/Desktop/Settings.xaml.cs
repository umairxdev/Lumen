using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using static Lumen.Studio;

namespace Lumen;

public partial class Settings : Window
{
    readonly App app=App.Current;
    readonly StudioFrame frame;
    readonly TextBox search;
    readonly DispatcherTimer dismiss=new(){Interval=TimeSpan.FromSeconds(5)};
    sealed record Section(string Id,string Title,string Glyph,string Color,string Terms,Action Render);
    readonly Section[] sections;
    readonly Stack<string> back=[];
    string page="";
    string? beforeSearch;
    bool changing,writing;
    public Settings():this("general"){}
    internal Settings(string initial,string? itemId=null)
    {
        preferredBinding=itemId;
        InitializeComponent();
        Title=Brand.Name+" Settings";
        RailName.Text="Settings";
        var layout=Layout;
        Content=null;
        frame=new(this,layout,true);
        Draggable(this,PageHeader);Draggable(this,RailTitle);
        SearchHost.Children.Add(Search(out search,"Search settings"));
        CloseHost.Children.Add(Icon("\uE711","Close settings (Esc)",Close,11));
        sections=[
            new("general","General","\uE713","#858996","launcher shortcut keyboard sign in startup login ranking search personalize hyper about version upgrade updates checksum",General),
            new("appearance","Appearance","\uE790","#6968D3","widget widgets agenda upcoming clock date time color dark light glass frosted solid transparency blur shadow style theme themes density row spacing font size contrast accent material motion icons position compact",AppearancePage),
            new("shortcuts","Shortcuts","\uE765","#5075C9","hotkey hotkeys command global alias key bindings keyboard apps assigned symbols",Shortcuts),
            new("privacy","Privacy","\uE72E","#379478","offline browser companion history tracking ranking usage personal context clear",Privacy),
            new("data","Backup & Sync","\uE895","#387A9C","backup sync restore snapshots import export folder synchronization encryption encrypted community pack recovery share",DataPage),
            new("clips","Clipboard History","\uE77F","#D17844","clipboard history retention days forever unlimited images text excluded applications apps paste pasting sequence enter newline copy pin combined ocr recognition preview capture storage delete clear shortcuts hotkey pause plain format rich",ClipboardPage),
            new("notes","Notes","\uE70B","#C39032","editor markdown font daily always top pinned quick capture spelling task editing preview",NotesPage),
            new("files","File Search","\uE8B7","#3884C8","scan folders locations drive ntfs journal file indexing exclude hidden rebuild pause",FilesPage),
            new("text","Snippets & Links","\uE8C8","#A568B2","snippets expansion text currency rates ecb exchange csv quicklinks aliases urls",TextPage),
            new("models","AI & Dictation","\uE945","#716DCC","writing local models language speech recognition translation whisper gguf memory prompts providers tools mcp daily skills",AIPage),
            new("extensions","Extensions","\uE74C","#5E8397","scripts commands workflows plugins developer safe mode pause extensions permissions",ExtensionsPage)];
        search.TextChanged+=(_,_)=>{
            if(search.Text=="")beforeSearch=null;
            else beforeSearch??=page;
            Filter();
        };
        PreviewKeyDown+=Keys;
        dismiss.Tick+=(_,_)=>{dismiss.Stop();Feedback.Visibility=Visibility.Collapsed;};
        Closed+=(_,_)=>{dismiss.Stop();Theme.Apply(app.Config.Theme,app.Light);app.Palette.RefreshAppearance();};
        Closing+=(_,e)=>{if(writing && !app.Exiting){e.Cancel=true;Notice("Finishing your change…");}};
        Filter(initial);
    }
    internal void SelectTab(int index)=>Go(sections[index].Id);
    internal string CurrentSection=>page;
    internal void FindSettings(string query)=>search.Text=query;
    void ClearSearch(object sender,RoutedEventArgs e)=>CancelSearch();
    internal void CancelSearch()
    {
        string? restore=beforeSearch;
        search.Clear();
        if(!string.IsNullOrEmpty(restore) && page!=restore)Go(restore,false);
        search.Focus();
    }
    void Keys(object sender,KeyEventArgs e)
    {
        if(e.Handled || e.Key==Key.ImeProcessed || Keyboard.FocusedElement is ComboBox{IsDropDownOpen:true})return;
        if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control)
        {
            e.Handled=true;
            if(page=="shortcuts" && commandSearch!=null && !commandSearch.IsKeyboardFocused && Scroll.IsVisible)
            { commandSearch.Focus(); commandSearch.SelectAll(); }
            else { search.Focus(); search.SelectAll(); }
            return;
        }
        if(e.Key==Key.Escape)
        {
            e.Handled=true;
            if(page=="shortcuts" && commandSearch is {Text.Length:>0} && !search.IsKeyboardFocused && Scroll.IsVisible)
            {commandSearch.Clear();commandSearch.Focus();}
            else if(search.Text.Length>0)CancelSearch();
            else Close();
            return;
        }
        if(e.Key==Key.System && e.SystemKey==Key.Left && back.Count>0)
        {
            e.Handled=true;Go(back.Pop(),false);return;
        }
        if(!search.IsKeyboardFocused || Routes.Items.Count==0)return;
        if(e.Key is Key.Down or Key.Up)
        {
            e.Handled=true;
            Routes.SelectedIndex=Math.Clamp(Routes.SelectedIndex+(e.Key==Key.Down?1:-1),0,Routes.Items.Count-1);
            Routes.ScrollIntoView(Routes.SelectedItem);
        }
        else if(e.Key==Key.Return)
        {
            e.Handled=true;search.Clear();
            Page.MoveFocus(new(FocusNavigationDirection.First));
        }
    }
    void Filter(string? requested=null)
    {
        changing=true;
        string[] words=search.Text.Trim().Split(' ',StringSplitOptions.RemoveEmptyEntries);
        string pick=requested??page;
        Routes.Items.Clear();
        foreach(var section in sections)
        {
            if(!words.All(s=>(section.Title+" "+section.Terms).Contains(s,StringComparison.OrdinalIgnoreCase)))continue;
            var icon=Symbol(section.Glyph,12,"Ink");icon.Foreground=Brushes.White;
            var solid=new SolidColorBrush((Color)ColorConverter.ConvertFromString(section.Color));
            if(solid.CanFreeze)solid.Freeze();
            Brush brush=solid;
            var tile=new Border{Height=21,Width=21,CornerRadius=new(5),Background=brush,Child=icon,Margin=new(0,0,10,0)};
            if(SystemParameters.HighContrast){tile.Background=SystemColors.HighlightBrush;icon.Foreground=SystemColors.HighlightTextBrush;}
            var content=new DockPanel();Studio.Dock(content,tile,System.Windows.Controls.Dock.Left);
            content.Children.Add(Studio.Text(section.Title,13));
            var item=Describe(new ListBoxItem{Tag=section,Content=content,Padding=new(8,5,6,5),Cursor=Cursors.Hand,
                Margin=new(0,Routes.Items.Count>0 && words.Length==0 && section.Id is "clips" or "models"?15:0,0,0)},section.Title);
            Routes.Items.Add(item);
            if(section.Id==pick)Routes.SelectedItem=item;
        }
        bool hasResults=Routes.Items.Count>0;
        Empty.Visibility=Visibility.Collapsed;
        Scroll.Visibility=HeaderActions.Visibility=hasResults?Visibility.Visible:Visibility.Collapsed;
        NoSettings.Visibility=hasResults?Visibility.Collapsed:Visibility.Visible;
        if(!hasResults){Heading.Text="Search";Feedback.Visibility=Visibility.Collapsed;}
        if(Routes.SelectedIndex<0 && Routes.Items.Count>0)Routes.SelectedIndex=0;
        changing=false;
        if(Routes.SelectedItem is ListBoxItem {Tag:Section current})
        {
            if(current.Id!=page)Render(current,false);else Heading.Text=current.Title;
            if(page=="clips" && words.Length>0 && ClipTabs!=null)
            {
                int part=ClipboardSection(search.Text);
                if(part>=0)ClipTabs.SelectedIndex=part;
            }
            Routes.ScrollIntoView(Routes.SelectedItem);
        }
    }
    void Navigate(object sender,SelectionChangedEventArgs args)
    {
        if(!changing && Routes.SelectedItem is ListBoxItem{Tag:Section next} && next.Id!=page)
            Render(next,search.Text=="");
    }
    void Go(string id,bool push=true)
    {
        if(search.Text!="")search.Clear();
        changing=true;
        var item=Routes.Items.Cast<ListBoxItem>().FirstOrDefault(row=>((Section)row.Tag).Id==id);
        if(item!=null)
        {
            Routes.SelectedItem=item;
            Routes.ScrollIntoView(item);
            Render((Section)item.Tag,push);
        }
        changing=false;
    }
    void Render(Section next,bool push)
    {
        if(push && page!="" && page!=next.Id)back.Push(page);
        commandSearch=null;CommandList=null;CommandScope=null;
        page=next.Id;Heading.Text=next.Title;
        Scroll.ScrollToHome();Page.Children.Clear();HeaderActions.Children.Clear();Feedback.Visibility=Visibility.Collapsed;
        if(back.Count>0)
        {
            var prev=Icon("\uE72B","Back (Alt+Left)",()=>Go(back.Pop(),false),13);
            prev.Margin=new(0,0,6,0);
            HeaderActions.Children.Add(prev);
        }
        next.Render();
    }
    void RefreshPage()
    {
        double offset=Scroll.VerticalOffset;
        Render(sections.First(x=>x.Id==page),false);
        Scroll.ScrollToVerticalOffset(offset);
    }
    void Notice(string text,bool error=false)
    {
        Feedback.SetResourceReference(TextBlock.ForegroundProperty,error?"Alert":"Accent");
        Feedback.Text=text;Feedback.Visibility=Visibility.Visible;
        dismiss.Stop();if(!error)dismiss.Start();
    }
    async Task Change(Func<Task> action,bool reload=true)
    {
        if(writing)return;
        writing=true;Layout.IsEnabled=false;
        try
        {
            await action();
            if(reload)RefreshPage();
        }
        catch(Exception e){RefreshPage();Notice(e.Message,true);}
        finally{writing=false;Layout.IsEnabled=true;}
    }
    void Update(Preferences next,bool register=false)
    {
        app.Config=next;if(register)app.Register();app.Save();
    }
    void General()
    {
        var g=Group(Page,"Launcher");
        string resolvedPreferred=Hotkeys.Resolve(app.Config.Shortcut,app.Config.Hyper);
        bool matchesPreferred=string.Equals(app.Shortcut,resolvedPreferred,StringComparison.OrdinalIgnoreCase);
        string shortcutHint=matchesPreferred?"":app.Shortcut==""
            ?$"{FormatKeys(app.Config.Shortcut)} is in use. Open from the tray or choose another."
            :$"{FormatKeys(app.Config.Shortcut)} is in use; using {FormatKeys(app.Shortcut)}.";
        Row(g,"Open "+Brand.Name,Small(app.Shortcut==""?"Set shortcut":FormatKeys(app.Shortcut),()=>Shortcut()),shortcutHint);
        Row(g,"Start in the tray at sign-in",Switch(app.Login,async on=>await Change(async ()=>{
            await Task.Run(()=>Apps.AtLogin(on));app.Login=on;
        },false)),"Launch Lumen in the background when you sign in to Windows.");
        Row(g,"Hyper modifier",Options(Hotkeys.HyperChoices,app.Config.Hyper,value=>ChangeShortcut(app.Config.Shortcut,value)),"Use a modifier combination for Hyper shortcuts.");
        var s=Group(Page,"Search");
        Row(s,"Learn from my activity",Switch(app.Config.Personalize,on=>Update(app.Config with{Personalize=on})),"Rank frequently used results higher on this PC.");
        Link(s,"Shortcuts and aliases","\uE765",()=>Go("shortcuts"));
        Link(s,"File search","\uE8B7",()=>Go("files"),app.Roots.Length+" folders");
        var help=Group(Page,"Help & updates");
        Link(help,"Check for updates","\uE895",()=>ShowTool(new UpdatesWindow()),"Version "+ReleaseInfo.Current);
        Link(help,"Keyboard shortcuts","\uE765",()=>ShowTool(new KeyboardGuide()),"Ctrl + K for actions");
    }
    void Shortcut()
    {
        var picker=new ShortcutDialog(app.Config.Shortcut){Owner=this};
        if(picker.ShowDialog()==true)ChangeShortcut(picker.Value,app.Config.Hyper);
    }
    void ChangeShortcut(string shortcut,string hyper)
    {
        var requested=Hotkeys.Resolve(shortcut,hyper);
        if(!Hotkeys.Parse(requested,out _,out _)){RefreshPage();Notice("Choose a launcher shortcut that works with this Hyper setting.",true);return;}
        var assigned=new HashSet<(uint,int)>();
        foreach(string key in app.Config.Bindings.Values.Select(x=>x.Shortcut).Append(shortcut))
        {
            if(Hotkeys.Parse(Hotkeys.Resolve(key,hyper),out var mods,out var vk) && !assigned.Add((mods,vk)))
            {RefreshPage();Notice("That combination is already assigned in Lumen.",true);return;}
        }
        var original=app.Config;
        app.Config=app.Config with {Shortcut=shortcut,Hyper=hyper};
        app.Register();
        if(!string.Equals(app.Shortcut,requested,StringComparison.OrdinalIgnoreCase))
        {
            app.Config=original;app.Register();RefreshPage();Notice("The shortcut is in use. Your previous setting is unchanged.",true);return;
        }
        app.Save();RefreshPage();
    }
    static string FormatKeys(string raw)=>raw.Replace("+"," + ").Replace("OemComma",",").Replace("OemPeriod",".");
    void Privacy()
    {
        var group=Group(Page,"Connections");
        Row(group,"Strict offline mode",Switch(app.Config.Offline,on=>Update(app.Config with{Offline=on},true)),
            "Blocks online features in Lumen. External apps and scripts control their own connections.");
        Row(group,"Browser companion",Switch(app.Config.Browser,on=>Update(app.Config with{Browser=on})),
            "Choose tab, bookmark and history access in the extension. Private windows are excluded.");
        group=Group(Page,"Local data");
        Link(group,"Clipboard History","\uE77F",()=>Go("clips"),app.Clips.Enabled?app.Clips.Paused?"Paused":"On":"Off");
        Link(group,"AI personal context","\uE77B",()=>ShowTool(new MemoryWindow()));
        Link(group,"Local usage","\uE9D2",()=>{ShowTool(new UsageWindow());RefreshPage();},"View summary");
        Row(group,"Search ranking",Small("Clear usage…",()=>{
            if(!Confirm("Clear recent and frequent actions? Pins, aliases and keyboard shortcuts will stay."))return;
            Update(app.Config.ClearUsage());Notice("Usage history cleared.");
        }),"Keep pins, aliases and shortcuts.");
    }
    internal bool Confirm(string text)=>MessageBox.Show(this,text,Title,MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)==MessageBoxResult.OK;
    bool ShowTool(Window tool)
    {
        tool.Owner=this;tool.WindowStartupLocation=WindowStartupLocation.CenterOwner;
        return tool.ShowDialog()==true;
    }
    void TextPage()
    {
        var g=Group(Page,"Snippets");
        Link(g,"Manage snippets","\uE8C8",()=>{
            if(app.SnippetsLocked){Notice("Your snippets could not be decrypted.",true);return;}
            ShowTool(new SnippetsWindow());app.Register();RefreshPage();
        },app.Snippets.Length+" saved");
        Row(g,"Expand in the launcher",Switch(app.Config.Expand,on=>{Update(app.Config with{Expand=on});}),"Type an exact !alias followed by Space in the launcher.");
        var links=Group(Page,"Quicklinks");
        Link(links,"Manage quicklinks","\uE71B",()=>{ShowTool(new LinksWindow());RefreshPage();},app.Config.Links.Length+" links");
        Link(links,"Currency rates","\uE8EF",()=>ShowTool(new CurrencyOptions()));
    }
    void AIPage()
    {
        var g=Group(Page,"On this PC");
        Link(g,"Models and runtimes","\uE7F4",()=>{ShowTool(new ModelsWindow());RefreshPage();},app.Models.Installed.Length+" installed");
        Link(g,"Dictation styles","\uE720",()=>ShowTool(new VoiceStyles()));
        var prompts=Group(Page,"Writing");
        Link(prompts,"Personal context","\uE77B",()=>ShowTool(new MemoryWindow()));
        Link(prompts,"Prompt library","\uE8D2",()=>ShowTool(new PromptLibrary()));
        Link(prompts,"Tools and skills","\uE945",()=>{ShowTool(new ToolOptions());RefreshPage();},app.Assistant.Tools?"On":"Off");
        Link(prompts,"Hosted models","\uE753",()=>ShowTool(new ModelProviders()),app.Config.Offline?"Offline":"Review each request");
    }
    void ExtensionsPage()
    {
        var g=Group(Page,"Scripts and workflows","Review the code and its permissions. Enabled scripts run as your Windows user.");
        Link(g,"Manage extensions","\uE74C",()=>{
            var tool=new ExtensionsWindow();
            if(ShowTool(tool) && tool.Chosen!=null)ShowTool(new CommandWindow(tool.Chosen));
            RefreshPage();
        });
        Link(g,"Add a script","\uE710",()=>{ShowTool(new ScriptImport());RefreshPage();});
        var execution=Group(Page,"Execution");
        Row(execution,"Safe mode",Switch(app.Commands.SafeMode,async paused=>{
            if(!paused && !Confirm("Resume previously enabled scripts, workflows and assistant tools?"))
            {RefreshPage();return;}
            await Change(()=>app.SetCommandSafety(paused));
        }),"Stop running commands and pause extensions, workflows and assistant tools. Installed items stay on this PC.");
    }
}
