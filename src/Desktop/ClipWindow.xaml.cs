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
    ClipWindow? clipboard;
    void ShowClipboard()
    {
        var destination=previous;
        string? query=IsVisible?Input.Text:null;
        if(IsVisible)Dismiss(false);
        if(clipboard==null)
        {
            var browser=new ClipWindow();
            clipboard=browser;
            browser.Closed+=(_,_)=>{
                clipboard=null;
                if(app.Exiting || modal || !browser.ReturnToSearch || browser.LaunchQuery==null)return;
                Open();
                Input.Text=browser.LaunchQuery;
                Input.CaretIndex=Input.Text.Length;
            };
        }
        clipboard.Present(destination,query);
    }
}
public sealed class ClipRow(ClipSummary clip,string header) : INotifyPropertyChanged
{
    static readonly Brush RimBrush=Freeze(new SolidColorBrush(System.Windows.Media.Color.FromArgb(70,255,255,255)));
    static Brush Freeze(SolidColorBrush b){ if(b.CanFreeze)b.Freeze(); return b; }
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
        ? Freeze(new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex))):null;
    public Brush? Rim=>Color==null?null:RimBrush;
    public BitmapSource? Thumb {get;private set;}
    public void SetImage(BitmapSource value)
    {
        Thumb=value;
        PropertyChanged?.Invoke(this,new(nameof(Thumb)));PropertyChanged?.Invoke(this,new(nameof(Icon)));
    }
}

public partial class ClipWindow : Window
{
    static int iconBrushRevision=-1;
    static readonly Dictionary<string,Brush> iconBrushes=[];
    readonly Dictionary<long,BitmapSource> thumbCache=[];
    readonly Queue<long> thumbOrder=[];
    readonly DispatcherTimer searchDebounce;
    readonly DispatcherTimer receiptTimer=new(){Interval=TimeSpan.FromMilliseconds(1450)};
    readonly App app=App.Current;
    readonly ClipboardAccess service;
    readonly ActionShelf shelf;
    nint target;
    bool canPaste=>target!=0;
    internal string? LaunchQuery {get;private set;}
    readonly Func<ClipboardItem,bool,Task> copy;
    Glass? glass;
    readonly CancellationTokenSource closed=new();
    CancellationTokenSource loading=new(),previewing=new();
    bool pending=true,running,dialog,closing,refreshQueued;
    int offset,category;
    string? queuedTransfer;
    bool searchPending;
    ClipRow? Current=>Clips.SelectedItem as ClipRow;
    internal bool ReturnToSearch {get;private set;}
    static readonly (string Name,string Filter,string Icon)[] Types=[
        ("All Types","","\uECA5"),("Text","Text","\uE8E9"),("Images","Image","\uEB9F"),
        ("Files","Files","\uE8A5"),("Links","Link","\uE71B"),("Emails","Email","\uE715"),("Colors","Color","\uE790"),
        ("Pinned","Pinned","\uE718")];
    internal static Brush IconBrush(string type)
    {
        if(iconBrushRevision!=Theme.Revision)
        {
            iconBrushes.Clear();
            iconBrushRevision=Theme.Revision;
        }
        if(iconBrushes.TryGetValue(type,out var cached))return cached;
        var theme=(SolidColorBrush)Application.Current.FindResource("Panel");
        if(Theme.Contrast)return iconBrushes[type]=(Brush)Application.Current.FindResource("Ink");
        bool bright=.2126*theme.Color.ScR+.7152*theme.Color.ScG+.0722*theme.Color.ScB>.45;
        string color=type switch
        {
            "Files"=>bright?"#916B2C":"#E5C67E","Link"=>bright?"#255AAE":"#8DBAFF",
            "Email"=>bright?"#7352A3":"#C2A3F6","Image"=>bright?"#167760":"#74D8B1",
            "Color"=>bright?"#AA4249":"#F29E9A","Pinned"=>bright?"#A35B28":"#FFB079",
            _=>""
        };
        Brush brush;
        if(color=="")brush=(Brush)Application.Current.FindResource("Muted");
        else
        {
            var sb=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            if(sb.CanFreeze)sb.Freeze();
            brush=sb;
        }
        return iconBrushes[type]=brush;
    }
    internal void Present(nint destination,string? query)
    {
        if(dialog || running)return;
        LaunchQuery=query;
        target=destination!=new WindowInteropHelper(this).Handle && Native.IsWindow(destination)?destination:0;
        if(!IsVisible)Show();
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        Activate();
        UpdateTransfer();
        if(!EditingCopy && !shelf.Opened && !TypeOverlay.IsVisible)SearchBox.Focus();
    }
    void UpdateTransfer()
    {
        if(InVariants)
        {
            VariantBadge.Text=VariantPastes?"Paste as":"Copy as";
            VariantButton(variantValue!=null);
        }
        else if(!Multiple)PrimaryTitle.Text=!canPaste || app.Clips.PrimaryCopy?"Copy to Clipboard":"Paste";
    }
    internal ClipWindow(Func<ClipboardItem,bool,Task>? copy=null)
    {
        service=app.ClipboardService;
        this.copy=copy??service.Copy;
        InitializeComponent();
        System.Windows.Shell.WindowChrome.SetWindowChrome(this,new System.Windows.Shell.WindowChrome{
            CaptionHeight=0,CornerRadius=new(0),GlassFrameThickness=new(0),ResizeBorderThickness=new(14),UseAeroCaptionButtons=false});
        searchDebounce=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(55)};
        searchDebounce.Tick+=(_,_)=>{searchDebounce.Stop();if(!closing)Reload(typed:true);};
        receiptTimer.Tick+=(_,_)=>ClearReceipt();
        shelf=new(this,Workspace);
        shelf.Dismissed+=()=>{
            if(!closing && IsActive && !VariantOutput.IsKeyboardFocused)SearchBox.Focus();
            if(!shelf.Choosing && !InVariants && refreshQueued && !running && !closing){refreshQueued=false;Reload(true);}
        };
        Studio.Draggable(this,SearchBar);
        Title=Brand.Name+" · Clipboard History";
        SourceInitialized+=(_,_)=>Place();
        LocationChanged+=(_,_)=>{if(IsVisible && !closing && WindowState!=WindowState.Minimized)glass?.Show();};
        StateChanged+=(_,_)=>{if(WindowState==WindowState.Minimized)glass?.Hide();else RefreshGlass();};
        SizeChanged+=(_,_)=>{FitBrowser();RefreshGlass();};
        Preview.SizeChanged+=(_,_)=>SwatchFrame.Width=SwatchFrame.Height=Math.Clamp(Preview.ActualHeight-64,30,86);
        DpiChanged+=(_,_)=>Dispatcher.InvokeAsync(RefreshGlass);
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
            receiptTimer.Stop();
            searchDebounce.Stop();
            service.Changed-=Refresh;
            ResetVariantJob();
            closed.Cancel();loading.Cancel();previewing.Cancel();filterLoading?.Cancel();
            glass?.Dispose();
            _=ForgetCachedSummaries();
        };
        IsVisibleChanged+=(_,_)=>{if(IsVisible)glass?.Show();else glass?.Hide();};
        Deactivated+=(_,_)=>
        {
            queuedTransfer=null;
            if(dialog || closing || app.Exiting)return;
            // A persistent browser must never paste into a stale foreground window.
            target=0;
            UpdateTransfer();
        };
        Activated+=(_,_)=>
        {
            if(!closing && !dialog && IsLoaded && !InVariants && !Multiple && displayedOptions!=app.Clips)
            {
                RefreshState();
                Reload(true);
            }
        };
        PreviewTextInput+=TypeToSearch;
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
            int rw=rect.Right-rect.Left,rh=rect.Bottom-rect.Top;
            double w=rw/scale,h=rh/scale;
            Width=Math.Min(768,w);Height=Math.Min(506,h);
            int x=rect.Left+(int)((rw-Width*scale)/2);
            int y=rect.Top+(int)Math.Max(0,Math.Min(rh-Height*scale,rh*Theme.Current.Position/100.0));
            Studio.PositionPhysical(this,x,y,scale);
        }
        FitBrowser();
        RefreshGlass();
        BuildTypes();
        Highlight();
    }
    void FitBrowser()
    {
        double width=ActualWidth>0?ActualWidth:Width;
        double height=ActualHeight>0?ActualHeight:Height;
        bool compact=width<550;
        Right.Visibility=compact?Visibility.Collapsed:Visibility.Visible;
        Browser.ColumnDefinitions[1].Width=compact?new(0):new(57,GridUnitType.Star);
        Info.Visibility=app.Clips.ShowInfo && height>=470?Visibility.Visible:Visibility.Collapsed;
    }
    internal void RefreshGlass()
    {
        if(closing || WindowState==WindowState.Minimized)return;
        var handle=new WindowInteropHelper(this).Handle;
        if(handle==0)return;
        glass??=new(handle);
        double scale=VisualTreeHelper.GetDpi(this).DpiScaleX;
        double w=ActualWidth>0?ActualWidth:Width,h=ActualHeight>0?ActualHeight:Height;
        int Px(double n)=>(int)Math.Round(scale*n);
        bool active=glass.Apply(Theme.Current.Glass && app.Transparency && !SystemParameters.HighContrast && !SystemParameters.IsRemoteSession,
            Px(w-28),Px(h-28),Px(14),Px(16));
        Surface.SetResourceReference(BackgroundProperty,active?"SurfaceBrush":"Panel");
        if(active && IsVisible)glass.Show();
    }
    void TypeToSearch(object sender,TextCompositionEventArgs e)
    {
        if(SearchBox.IsKeyboardFocused || !SearchBox.IsEnabled || dialog || shelf.Opened || TypeOverlay.IsVisible ||
            string.IsNullOrEmpty(e.Text) || e.Text.Any(char.IsControl))return;
        e.Handled=true;
        SearchBox.Focus();
        int start=SearchBox.SelectionStart;
        int room=SearchBox.MaxLength-SearchBox.Text.Length+SearchBox.SelectionLength;
        if(e.Text.Length>room)return;
        SearchBox.SelectedText=e.Text;
        SearchBox.Select(start+e.Text.Length,0);
    }
    void ResetQueryClick(object sender,RoutedEventArgs args){SearchBox.Clear();SearchBox.Focus();}
    void SearchChanged(object sender,TextChangedEventArgs args)
    {
        ResetQuery.Visibility=SearchBox.Text.Length>0 && SearchBox.IsEnabled?Visibility.Visible:Visibility.Collapsed;
        SearchBox.Margin=new(0,0,ResetQuery.Visibility==Visibility.Visible?32:0,0);
        Prompt.Visibility=SearchBox.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        if(!IsLoaded)return;
        if(InVariants){FilterVariants();return;}
        queuedTransfer=null;
        loading.Cancel();
        pending=searchPending=true;
        Primary.IsEnabled=false;
        offset=0;
        searchDebounce.Stop();
        if(SearchBox.Text.Length==0)Reload(typed:true);
        else searchDebounce.Start();
    }
    void State()
    {
        if(unreadable>0){Status.Text=unreadable==1?"1 unreadable entry skipped":$"{unreadable} unreadable entries skipped";return;}
        Status.Text=!app.Clips.Enabled?"History off":app.Clips.Paused?"History paused":category==0?"Clipboard History":Types[category].Name;
    }
    ClipOptions? displayedOptions;
    void RefreshState()
    {
        displayedOptions=app.Clips;
        bool active=app.Clips.Enabled && !app.Clips.Paused;
        Pause.Content=active?"\uE77F":app.Clips.Enabled?"\uE769":"\uE7BA";
        Pause.SetResourceReference(ForegroundProperty,active?"Muted":"Accent");
        FitBrowser();
        var label=active?"Pause history":app.Clips.Enabled?"Resume history":"Enable history";
        Pause.ToolTip=label;AutomationProperties.SetName(Pause,label);
        UpdateTransfer();
        State();
    }
    void Refresh()
    {
        if(InVariants || dialog || running || Multiple || shelf.Opened || TypeOverlay.IsVisible || searchPending) {refreshQueued=true;return;}
        if(!closing)Reload(true);
    }
    async void Reload(bool preserve=false,bool typed=false)
    {
        if(closing)return;
        if(InVariants){refreshQueued=true;return;}
        searchDebounce.Stop();
        searchPending=typed;
        if(!typed)queuedTransfer=null;
        if(shelf.Opened)shelf.Hide();
        var oldLoading=loading;
        loading=CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
        try { oldLoading.Cancel(); } catch { }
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
            pending=searchPending=false;
            Clips.SelectedIndex=rows.Count==0?-1:Math.Max(0,rows.FindIndex(x=>x.Item.Id==id));
            if(Current!=null)Clips.ScrollIntoView(Current);
            Primary.IsEnabled=Current!=null;
            Primary.Visibility=PrimaryDivider.Visibility=Current!=null?Visibility.Visible:Visibility.Collapsed;
            State();
            _=Dispatcher.InvokeAsync(Thumbnails,DispatcherPriority.Background);
            var transfer=queuedTransfer;
            queuedTransfer=null;
            if(transfer!=null && Current!=null && IsActive && !TypeOverlay.IsVisible)Run(transfer);
        }
        catch(OperationCanceledException){}
        catch(Exception)
        {
            if(token.IsCancellationRequested)return;
            queuedTransfer=null;pending=searchPending=false;Clips.ItemsSource=null;Status.Text="Couldn’t open protected history.";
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
            if(thumbCache.TryGetValue(row.Item.Id,out var cachedThumb))
            {
                row.SetImage(cachedThumb);
                continue;
            }
            if(!decoding.Add(row))continue;
            try
            {
                var png=await service.With(v=>v.Get(row.Item.Id).Png,token);
                if(png==null || token.IsCancellationRequested)continue;
                var image=await Task.Run(()=>ClipboardAccess.Image(png,52),token);
                if(!token.IsCancellationRequested)
                {
                    if(thumbCache.Count>=64 && thumbOrder.TryDequeue(out long oldId))thumbCache.Remove(oldId);
                    thumbCache[row.Item.Id]=image;
                    thumbOrder.Enqueue(row.Item.Id);
                    row.SetImage(image);
                }
            }
            catch(Exception){ /* Keep the image icon if decoding is unavailable. */ }
            finally {decoding.Remove(row);}
        }
    }
    void PreviousPage(object sender,RoutedEventArgs e){offset=Math.Max(0,offset-100);Reload();}
    void NextPage(object sender,RoutedEventArgs e){offset+=100;Reload();}
    void CloseClick(object sender,RoutedEventArgs args)=>Close();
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
