using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClipboardItem = Lumen.Windows.Clip;
using Visibility = System.Windows.Visibility;

namespace Lumen;

public partial class Palette
{
    async Task ShowClipboard()
    {
        var target=previous;
        bool returnToSearch=IsVisible;
        if(returnToSearch && actionTarget!=null)Back();
        modal=true;
        var browser=new ClipWindow(true,target);
        try
        {
            if(returnToSearch)Hide();
            browser.ShowDialog();
        }
        finally {modal=false;}
        if(app.Exiting)return;
        if(browser.ReturnToSearch && returnToSearch)
        {
            previous=target;
            Position();
            Show();
            Activate();
            Input.Focus();
            UpdateResults();
            glass?.Show();
            return;
        }
        Dismiss(false);
        if(browser.Paste is { } value)
        {
            await app.ClipboardService.Paste(value.Clip,target,plain:value.Plain);
            if(app.Clips.MoveToTop && browser.UsedId is long id)await browser.Touch(id);
        }
        else if(browser.RestoreFocus && Native.IsWindow(target))Native.SetForegroundWindow(target);
    }
}
public sealed class ClipRow(ClipSummary clip,string header) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public ClipSummary Item=>clip;
    public string Title=>clip.Display;
    public string Header=>header;
    public string Accessible=>clip.Type+", "+Title+(clip.Pinned?", pinned":"");
    public string Time=>DateTimeOffset.FromUnixTimeSeconds(clip.At).ToLocalTime().ToString("HH:mm");
    public Brush Tone {get;}=ClipWindow.IconBrush(clip.Type);
    public string Icon=>Thumb!=null?"":clip.Type switch
    {
        "Image"=>"\uEB9F","Files"=>"\uE8A5","Link"=>"\uE71B","Email"=>"\uE715","Color"=>"",_=>"\uE8E9"
    };
    public Brush? Color {get;}=clip.Type=="Color" && ClipboardItem.Swatch(clip.Text) is string hex
        ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)):null;
    public Brush? Rim=>Color==null?null:new SolidColorBrush(System.Windows.Media.Color.FromArgb(70,255,255,255));
    public BitmapSource? Thumb {get;private set;}
    public void SetImage(BitmapSource value)
    {
        Thumb=value;
        PropertyChanged?.Invoke(this,new(nameof(Thumb)));PropertyChanged?.Invoke(this,new(nameof(Icon)));
    }
}

public partial class ClipWindow : Window
{
    readonly App app=App.Current;
    readonly ClipboardAccess service;
    readonly ActionShelf shelf;
    readonly bool canPaste;
    readonly nint target;
    Glass? glass;
    readonly CancellationTokenSource closed=new();
    CancellationTokenSource loading=new(),previewing=new();
    bool pending=true,running,dialog,closing,refreshQueued;
    int offset,category;
    ClipRow? Current=>Clips.SelectedItem as ClipRow;
    public (ClipboardItem Clip,bool Plain)? Paste {get;private set;}
    internal bool ReturnToSearch {get;private set;}
    internal bool RestoreFocus {get;private set;}=true;
    static readonly (string Name,string Filter,string Icon)[] Types=[
        ("All Types","","\uECA5"),("Text","Text","\uE8E9"),("Images","Image","\uEB9F"),
        ("Files","Files","\uE8A5"),("Links","Link","\uE71B"),("Emails","Email","\uE715"),("Colors","Color","\uE790"),
        ("Pinned","Pinned","\uE718")];
    internal static Brush IconBrush(string type)
    {
        var theme=(SolidColorBrush)Application.Current.FindResource("Panel");
        if(SystemParameters.HighContrast || Theme.Current==new Appearance(Opacity:100,Glass:false))return (Brush)Application.Current.FindResource("Ink");
        bool bright=theme.Color.ScR>.4;
        string color=type switch
        {
            "Files"=>bright?"#916B2C":"#E5C67E","Link"=>bright?"#255AAE":"#8DBAFF",
            "Email"=>bright?"#7352A3":"#C2A3F6","Image"=>bright?"#167760":"#74D8B1",
            "Color"=>bright?"#AA4249":"#F29E9A","Pinned"=>bright?"#A35B28":"#FFB079",
            _=>""
        };
        return color==""?(Brush)Application.Current.FindResource("Muted"):new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    }
    public ClipWindow(bool canPaste=true,nint target=0)
    {
        this.canPaste=canPaste;this.target=target;
        service=app.ClipboardService;
        InitializeComponent();
        shelf=new(this,Workspace);
        shelf.Dismissed+=()=>{
            if(!closing && IsActive && !VariantOutput.IsKeyboardFocused)SearchBox.Focus();
            if(!shelf.Choosing && !InVariants && refreshQueued && !running && !closing){refreshQueued=false;Reload(true);}
        };
        Studio.Draggable(this,SearchBar);
        Title=Brand.Name+" · Clipboard History";
        SourceInitialized+=(_,_)=>Place();
        Loaded+=(_,_)=>{
            SearchBox.Focus();
            Keyboard.Focus(SearchBox);
            service.Changed+=Refresh;
            Clips.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler(Scroll));
            RefreshState();
            Reload();
            _=PrepareHistory();
        };
        Closed+=(_,_)=>
        {
            closing=true;
            service.Changed-=Refresh;
            ResetVariantJob();
            closed.Cancel();loading.Cancel();previewing.Cancel();filterLoading?.Cancel();
            glass?.Dispose();
            _=ForgetCachedSummaries();
        };
        IsVisibleChanged+=(_,_)=>{if(IsVisible)glass?.Show();else glass?.Hide();};
        Deactivated+=(_,_)=>{if(!dialog && !closing && IsVisible && !app.Exiting && canPaste)
            {RestoreFocus=false;Close();}};
    }
    async Task PrepareHistory()
    {
        try
        {
            var token=closed.Token;
            await Task.Delay(120,token);
            var start=System.Diagnostics.Stopwatch.GetTimestamp();
            while(await service.With(v=>v.PrepareSearch(token),token))
            {
                if(System.Diagnostics.Stopwatch.GetElapsedTime(start)>TimeSpan.FromSeconds(2))break;
                await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Background,token);
            }
        }
        catch(Exception){ /* Optional preparation. Normal search is always available. */ }
    }
    async Task ForgetCachedSummaries()
    {
        try{await service.With(v=>{v.ForgetPreviews();return true;});}catch(Exception){ }
    }
    void Place()
    {
        var work=new Native.Monitor{Size=Marshal.SizeOf<Native.Monitor>()};
        nint monitor=Native.MonitorFromWindow(target,2);
        double scale=Native.GetDpiForMonitor(monitor,0,out uint dpi,out _)==0?dpi/96.0:1;
        if(Native.GetMonitorInfo(monitor,ref work))
        {
            var rect=work.Work;
            double w=(rect.Right-rect.Left)/scale,h=(rect.Bottom-rect.Top)/scale;
            Width=Math.Min(768,w);Height=Math.Min(506,h);
            Left=rect.Left/scale+(w-Width)/2;
            Top=rect.Top/scale+Math.Min(h-Height,h*Theme.Current.Position/100);
        }
        if(Height<440) Info.Visibility=Visibility.Collapsed;
        if(Width<530) { Right.Visibility=Visibility.Collapsed;Browser.ColumnDefinitions[1].Width=new(0); }
        var handle=new WindowInteropHelper(this).Handle;
        glass=new(handle);
        int Px(double n)=>(int)Math.Round(scale*n);
        if(glass.Apply(Theme.Current.Glass && app.Transparency && !SystemParameters.HighContrast && !SystemParameters.IsRemoteSession,
            Px(Width-28),Px(Height-28),Px(14),Px(16)))Surface.SetResourceReference(BackgroundProperty,"SurfaceBrush");
        BuildTypes();
        Highlight();
    }
    void SearchChanged(object sender,TextChangedEventArgs args)
    {
        Prompt.Visibility=SearchBox.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        if(!IsLoaded)return;
        if(InVariants){FilterVariants();return;}
        offset=0;Reload();
    }
    void State()
    {
        if(unreadable>0){Status.Text=unreadable==1?"1 unreadable entry skipped":$"{unreadable} unreadable entries skipped";return;}
        Status.Text=!app.Clips.Enabled?"History off":app.Clips.Paused?"History paused":category==0?"Clipboard History":Types[category].Name;
    }
    void RefreshState()
    {
        bool active=app.Clips.Enabled && !app.Clips.Paused;
        Pause.Content=active?"\uE77F":app.Clips.Enabled?"\uE769":"\uE7BA";
        Pause.SetResourceReference(ForegroundProperty,active?"Muted":"Accent");
        Info.Visibility=app.Clips.ShowInfo && Height>=440?Visibility.Visible:Visibility.Collapsed;
        var label=active?"Pause history":app.Clips.Enabled?"Resume history":"Enable history";
        Pause.ToolTip=label;AutomationProperties.SetName(Pause,label);
        PrimaryTitle.Text=!canPaste || app.Clips.PrimaryCopy?"Copy to Clipboard":"Paste";
        State();
    }
    void Refresh()
    {
        if(InVariants || dialog || running || Multiple || shelf.Opened || TypeOverlay.IsVisible) {refreshQueued=true;return;}
        if(!closing)Reload(true);
    }
    async void Reload(bool preserve=false)
    {
        if(closing)return;
        if(InVariants){refreshQueued=true;return;}
        if(shelf.Opened)shelf.Hide();
        loading.Cancel();loading.Dispose();loading=CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
        var token=loading.Token;
        var id=preserve?Current?.Item.Id:null;
        string q=SearchBox.Text.Trim(),kind=Types[category].Filter;
        int page=offset;
        var scope=clipScope;
        pending=true;Primary.IsEnabled=false;
        try
        {
            var (results,skipped)=await service.With(v=>(v.Search(q,token,page,kind,101,cache:true,scope:scope),v.UnreadableEntries),token);
            if(token.IsCancellationRequested)return;
            unreadable=skipped;
            if(results.Count==0 && page>0){offset=Math.Max(0,offset-100); Reload();return;}
            var rows=new List<ClipRow>();
            string last="";
            var now=DateTime.Now;
            foreach(var r in results.Take(100))
            {
                var header=r.Section(now);
                rows.Add(new(r,last==header?"":header));
                last=header;
            }
            Prev.IsEnabled=page>0;Next.IsEnabled=results.Count>100;Page.Text=$"{page+1}–{page+rows.Count}";
            Pages.Visibility=page>0 || results.Count>100?Visibility.Visible:Visibility.Collapsed;
            Browser.Visibility=rows.Count>0?Visibility.Visible:Visibility.Collapsed;
            Empty.Visibility=rows.Count==0?Visibility.Visible:Visibility.Collapsed;
            if(rows.Count==0)
            {
                bool filtered=q!="" || kind!="" || scope.Active;
                bool paused=!app.Clips.Enabled || app.Clips.Paused;
                EmptyTitle.Text=filtered?"No matching entries":!app.Clips.Enabled?"Keep your clipboard history":app.Clips.Paused?"History is paused":"Ready for your next copy";
                Explanation.Text=filtered?"Try a different search or clear the filters.":!app.Clips.Enabled?
                    "Save future copies on this PC with Windows account encryption. Some apps don’t mark passwords as private. Review exclusions in Settings before copying sensitive text.":
                    app.Clips.Paused?"Resume history to capture future copies.":"Copy text, images, files, links, emails or colors to see them here.";
                Enable.Visibility=paused || filtered?Visibility.Visible:Visibility.Collapsed;
                Enable.Content=filtered?"Clear filters":app.Clips.Enabled?"Resume history":"Enable history";
            }
            active=anchor=-1;refreshQueued=false;
            Clips.ItemsSource=rows;
            pending=false;
            Clips.SelectedIndex=rows.Count==0?-1:Math.Max(0,rows.FindIndex(x=>x.Item.Id==id));
            if(Current!=null)Clips.ScrollIntoView(Current);
            Primary.IsEnabled=Current!=null;
            Primary.Visibility=PrimaryDivider.Visibility=Current!=null?Visibility.Visible:Visibility.Collapsed;
            State();
            _=Dispatcher.InvokeAsync(Thumbnails,DispatcherPriority.Background);
        }
        catch(OperationCanceledException){}
        catch(Exception)
        {
            if(token.IsCancellationRequested)return;
            pending=false;Clips.ItemsSource=null;Status.Text="Couldn’t open protected history.";
            Browser.Visibility=Primary.Visibility=PrimaryDivider.Visibility=Enable.Visibility=Visibility.Collapsed;
            Empty.Visibility=Visibility.Visible;
            EmptyTitle.Text="History unavailable";
            Explanation.Text="Check disk space and your Windows account, then reopen Clipboard History. Existing entries are unchanged.";
        }
    }
    void Scroll(object sender,ScrollChangedEventArgs e)=>Thumbnails();
    readonly HashSet<ClipRow> decoding=[];
    async void Thumbnails()
    {
        if(closing || pending || !Browser.IsVisible)return;
        var token=loading.Token;
        foreach(var row in Clips.Items.Cast<ClipRow>().Where(x=>x.Item.Type=="Image" && x.Thumb==null &&
            Clips.ItemContainerGenerator.ContainerFromItem(x) is ListBoxItem).ToArray())
        {
            if(token.IsCancellationRequested)return;
            if(!decoding.Add(row))continue;
            try
            {
                var image=await service.With(v=>ClipboardAccess.Image(v.Get(row.Item.Id).Png!,52),token);
                if(!token.IsCancellationRequested)row.SetImage(image);
            }
            catch(Exception){ /* Keep the image icon if decoding is unavailable. */ }
            finally {decoding.Remove(row);}
        }
    }
    void PreviousPage(object sender,RoutedEventArgs e){offset=Math.Max(0,offset-100);Reload();}
    void NextPage(object sender,RoutedEventArgs e){offset+=100;Reload();}
    void BackClick(object sender,RoutedEventArgs args){if(InVariants){ExitVariants();return;}ReturnToSearch=true;Close();}
    async void PauseClick(object sender,RoutedEventArgs args)
    {
        if(sender==Enable && (SearchBox.Text.Trim()!="" || category!=0 || clipScope.Active)){ClearFilters();return;}
        if(!app.Clips.Enabled && sender!=Enable){SettingsClick(sender,args);return;}
        try
        {
            await app.SetClips(app.Clips with {Enabled=true,Paused=app.Clips.Enabled && !app.Clips.Paused});
            RefreshState();Reload(true);SearchBox.Focus();
        }
        catch(Exception){Status.Text="Couldn’t change clipboard access.";}
    }
    bool Own(Window w)
    {
        dialog=true;
        try {w.Owner=this;return w.ShowDialog()==true;}
        finally {dialog=false;if(!closing)SearchBox.Focus();}
    }
    void SettingsClick(object sender,RoutedEventArgs e)
    {
        Own(new ClipboardSettings());RefreshState();BuildTypes();Highlight();Reload(true);
    }
}
