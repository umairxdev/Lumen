using System.Windows.Automation;
using System.Windows.Controls.Primitives;

namespace Lumen;

public sealed partial class ExtensionsWindow:WorkspaceWindow
{
    readonly TextBox search;
    readonly ComboBox scope;
    readonly ListBox items;
    readonly Grid layout=new();
    readonly StackPanel detail=new(){Margin=new(20,19,20,20)};
    readonly ScrollViewer scroll;
    readonly StackPanel empty=new(){MaxWidth=356,Margin=new(20,16,20,16),VerticalAlignment=VerticalAlignment.Center};
    readonly ScrollViewer placeholder;
    readonly List<AddonPackage> examples=[];
    ExtensionRow[] rows=[];
    readonly string initialScope;
    bool updating;
    internal bool Ready {get;private set;}
    internal bool ShowingEmpty=>placeholder.Visibility==Visibility.Visible;
    internal ExtensionRow? Current=>items.SelectedItem as ExtensionRow;
    public Entry? Chosen {get;private set;}

    public ExtensionsWindow(bool run=false):base(run?"Run command":"Extensions",760,476)
    {
        initialScope=run?"Commands":"All items";
        scope=Studio.Describe(Studio.Options(["All items","Installed","Commands","Workflows","Examples"],initialScope,_=>Filter(),134),"Filter extensions");
        scope.VerticalAlignment=VerticalAlignment.Center;
        Studio.Dock(Header,scope,Dock.Right);
        var bar=Studio.Search(out search,run?"Find a command…":"Search extensions and commands…",17,false);
        bar.Margin=new(0,0,10,0);bar.VerticalAlignment=VerticalAlignment.Center;
        Header.Children.Add(bar);
        Work.Children.Add(layout);
        layout.ColumnDefinitions.Add(new(){Width=new(43,GridUnitType.Star),MinWidth=198});
        layout.ColumnDefinitions.Add(new(){Width=new(57,GridUnitType.Star),MinWidth=244});
        items=Studio.Describe(new ListBox{Margin=new(8),Style=(Style)FindResource("QuietList"),
            ItemTemplate=(DataTemplate)FindResource("ExtensionItem")},"Extensions, commands and workflows");
        layout.Children.Add(items);
        scroll=new ScrollViewer{Content=detail,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};
        var side=new Border{BorderThickness=new(1,0,0,0),Child=scroll};
        side.SetResourceReference(Border.BorderBrushProperty,"GlassRule");
        side.SetResourceReference(Border.BackgroundProperty,"Canvas");
        Grid.SetColumn(side,1);layout.Children.Add(side);
        placeholder=new ScrollViewer{Content=empty,VerticalContentAlignment=VerticalAlignment.Center,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        Work.Children.Add(placeholder);
        search.TextChanged+=(_,_)=>Filter(Current?.Key);
        items.SelectionChanged+=(_,_)=>{if(!updating)Details();};
        items.MouseDoubleClick+=(_,e)=>{
            if(ItemsControl.ContainerFromElement(items,e.OriginalSource as DependencyObject) is ListBoxItem){e.Handled=true;RunPrimary();}
        };
        PreviewKeyDown+=Keys;
        Loaded+=async (_,_)=>{
            search.Focus();Reload();
            foreach(var name in new[]{"hello","linkkit","game","template"})
            {
                try
                {
                    var path=Path.Combine(AppContext.BaseDirectory,"Examples",name+".lumenx");
                    var package=await Task.Run(async()=>AddonPackage.Read(await MediaClient.Read(path,AddonPackage.MaxBytes,Stop.Token)),Stop.Token);
                    if(Stop.IsCancellationRequested)return;
                    examples.Add(package);
                }
                catch(OperationCanceledException){return;}
                catch(Exception ex) when(ex is IOException or InvalidDataException or InvalidOperationException or FormatException or UnauthorizedAccessException or System.Text.Json.JsonException){}
            }
            Ready=true;Reload();
        };
        Activated+=(_,_)=>{if(Ready && !Busy)Reload();};
    }
    internal void FilterFor(string type,string value)
    {
        updating=true;search.Text=value;scope.SelectedItem=type;updating=false;
        Filter();
    }
    internal void RefreshInventory()=>Reload();
    void Reload(string? key=null)
    {
        key??=Current?.Key;
        rows=ExtensionRow.Items(AppState.Commands,AppState.Config.Offline,examples);
        Filter(key);
    }
    void Filter(string? key=null)
    {
        if(updating)return;
        updating=true;
        var filtered=ExtensionRow.Filter(rows,scope.SelectedItem as string??initialScope,search.Text);
        items.ItemsSource=filtered;
        items.SelectedItem=filtered.FirstOrDefault(x=>x.Key==key)??filtered.FirstOrDefault();
        if(items.SelectedItem!=null)items.ScrollIntoView(items.SelectedItem);
        updating=false;
        Details();
    }
    void Jump(string type,string key)
    {
        updating=true;scope.SelectedItem=type;search.Clear();updating=false;
        Reload(key);
        search.Focus();
    }
    void Keys(object sender,KeyEventArgs e)
    {
        if(e.Handled || Shelf.Opened || Busy || scope.IsDropDownOpen || e.Key==Key.ImeProcessed)return;
        if(Keyboard.Modifiers==ModifierKeys.Control)
        {
            switch(e.Key)
            {
                case Key.F:search.Focus();search.SelectAll();break;
                case Key.N:Create();break;
                case Key.I:Install();break;
                case Key.P:scope.Focus();scope.IsDropDownOpen=true;break;
                default:return;
            }
            e.Handled=true;return;
        }
        if(Keyboard.Modifiers!=ModifierKeys.None || Keyboard.FocusedElement is ButtonBase or ComboBox)return;
        if(e.Key==Key.Enter)
        {
            e.Handled=true;if(!e.IsRepeat)RunPrimary();return;
        }
        if(!search.IsKeyboardFocused || items.Items.Count==0 || e.Key is not (Key.Up or Key.Down))return;
        e.Handled=true;
        items.SelectedIndex=Math.Clamp(items.SelectedIndex+(e.Key==Key.Down?1:-1),0,items.Items.Count-1);
        items.ScrollIntoView(items.SelectedItem);
    }
    private protected override bool Escape()
    {
        if(search.Text.Length>0){search.Clear();return true;}
        if((string)scope.SelectedItem!=initialScope){scope.SelectedItem=initialScope;search.Focus();return true;}
        return false;
    }
    void Details()
    {
        detail.Children.Clear();scroll.ScrollToTop();
        bool has=Current!=null;
        layout.Visibility=has?Visibility.Visible:Visibility.Collapsed;
        placeholder.Visibility=has?Visibility.Collapsed:Visibility.Visible;
        Notice(AppState.Commands.SafeMode?"Safe mode  ·  Execution paused":initialScope=="Commands"?"Run command":"Extensions");
        if(Current is not {} row){Empty();return;}
        var type=Studio.Text(row.Category,12,"Accent",true);
        type.Margin=new(1,0,0,5);detail.Children.Add(type);
        var name=Paragraph(row.Name,20,"Ink");name.FontWeight=FontWeights.SemiBold;
        name.Margin=new(0,0,0,5);detail.Children.Add(name);
        if(row.Example==null)detail.Children.Add(Paragraph(row.Detail));
        if(row.Blocked!="")
        {
            var why=Paragraph(row.Blocked switch{
                "Disabled"=>"This item is disabled. Review it before enabling it in Actions.",
                "Safe mode"=>"Safe mode prevents all scripts and workflows from running.",
                "Online only"=>"This extension needs a network connection. Strict offline mode is on.",
                _=>"One or more steps need an available extension. Review the workflow."
            },12,"Accent");why.Margin=new(1,10,0,0);detail.Children.Add(why);
        }
        if(row.Flow!=null)WorkflowDetails(row);
        else if(row.Command!=null)CommandDetails(row);
        else PackageDetails(row);
    }
    void Empty()
    {
        empty.Children.Clear();
        bool query=search.Text.Length>0;
        empty.Children.Add(Studio.Symbol(query?"\uE721":"\uE74C",28,"Accent"));
        var heading=Paragraph(query?"No matching items":(scope.SelectedItem as string) switch{
            "Workflows"=>"No workflows yet","Installed"=>"No extensions installed",
            "Examples"=>"No new examples","Commands"=>"No commands yet",_=>"Add an extension"
        },17,"Ink");
        heading.FontWeight=FontWeights.SemiBold;heading.Margin=new(0,12,0,6);heading.TextAlignment=TextAlignment.Center;
        empty.Children.Add(heading);
        var hint=Paragraph(query?"Try a different name or clear the search.":"Add a trusted package or a local script. Review the code first. It runs with your Windows permissions.");
        hint.TextAlignment=TextAlignment.Center;empty.Children.Add(hint);
        if(query){Primary("Clear search",()=>{search.Clear();search.Focus();});return;}
        var group=Studio.Group(empty);((FrameworkElement)group.Parent).Margin=new(0,17,0,0);
        if(rows.Any(x=>x.Example!=null))Studio.Link(group,"Review examples","\uE8F1",()=>Jump("Examples",""));
        Studio.Link(group,"Install extension…","\uE896",Install,"Ctrl + I");
        Studio.Link(group,"Add a script…","\uE756",Script);
        if(rows.Any(x=>x.Command!=null && x.Runnable!=null))Studio.Link(group,"Create workflow…","\uE71B",()=>Edit(null));
        Primary("Add…",Create);
    }
    void PackageDetails(ExtensionRow row)
    {
        var package=row.Example?.Info??row.Installed!.Package;
        if(row.Example!=null)
        {
            var desc=Paragraph(row.Detail+"  ·  "+(package.Commands[0].Runtime=="python"?"Python":"PowerShell")+" example");
            desc.Margin=new(1,10,0,0);detail.Children.Add(desc);
        }
        var group=Studio.Group(detail,"Commands");
        foreach(var cmd in package.Commands)
        {
            if(row.Example!=null)Studio.Link(group,cmd.Name,"\uE943",()=>Source(row,cmd),"Source");
            else Studio.Link(group,cmd.Name,"\uE756",()=>Jump("Commands","addon:"+package.Id+"/"+cmd.Id));
        }
        var heading=Studio.Text("Declared access",12,"Muted",true);
        heading.Margin=new(3,18,0,6);detail.Children.Add(heading);
        foreach(var item in package.Permissions)
        {
            var line=new DockPanel{Margin=new(3,4,0,3)};
            var glyph=Studio.Symbol(item switch{"tools"=>"\uE945","network"=>"\uE774",_=>"\uE77B"},13);
            glyph.Margin=new(0,0,10,0);Studio.Dock(line,glyph,Dock.Left);
            line.Children.Add(Paragraph(Permission(item),13,"Ink"));
            detail.Children.Add(line);
        }
        if(row.Example!=null)Primary("Review installation",()=>Review(row.Example));
        else Primary("Settings",()=>Configure(row.Installed!));
    }
    void CommandDetails(ExtensionRow row)
    {
        var cmd=row.Command!;
        var group=Studio.Group(detail,"Command");
        Studio.Row(group,"Runtime",Studio.Text(cmd.Runtime,12,"Muted"));
        Studio.Row(group,"Timeout",Studio.Text(cmd.Timeout+" s",12,"Muted"));
        Studio.Link(group,"View source","\uE943",()=>Source(row,cmd));
        if(cmd.Inputs.Length>0)
        {
            group=Studio.Group(detail,"Inputs");
            foreach(var input in cmd.Inputs)Studio.Row(group,input.Label,Studio.Text(input.Type,12,"Muted"));
        }
        if(row.Runnable!=null)Primary("Open command",()=>Open(row));
        else Primary("Show extension",()=>Jump("Installed","group:"+row.Installed!.Package.Id));
    }
    void WorkflowDetails(ExtensionRow row)
    {
        var group=Studio.Group(detail,"Steps");
        int number=0;
        foreach(var step in row.Flow!.Steps)
        {
            var cmd=rows.FirstOrDefault(x=>x.Key=="addon:"+step.Command);
            Studio.Row(group,$"{++number}.  "+(cmd?.Name??step.Command),Studio.Text(cmd==null?"Missing":step.When,12,"Muted"));
        }
        if(initialScope=="Commands" && row.Runnable!=null)Primary("Open workflow",()=>Open(row));
        else Primary("Edit workflow",()=>Edit(row.Flow));
    }
    internal static string Permission(string item)=>item switch{
        "unrestricted"=>"Runs as your Windows user","network"=>"Network access","tools"=>"AI tool access when approved",_=>item
    };
}
