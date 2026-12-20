using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Windows.Shapes;
using ShapePath=System.Windows.Shapes.Path;
using static Lumen.Studio;

namespace Lumen;

public sealed partial class ClockWindow:Window
{
    readonly App app=App.Current;
    readonly DispatcherTimer timer=new(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(250)};
    readonly ActionShelf shelf;
    readonly TextBlock value,label,next,hint,heading;
    readonly TextBox duration;
    readonly Button primary,secondary,extraBtn,compact,tune;
    readonly Border choices;
    readonly StackPanel durationRow,presetRow;
    readonly Grid face;
    readonly ShapePath ring;
    readonly Dictionary<string,Button> modes=[];
    readonly Dictionary<string,string> durations=new(){["timer"]="10m",["focus"]="45m",["pomodoro"]="25m"};
    readonly Dictionary<string,string> captions=new(){["timer"]="Timer",["focus"]="Focus",["pomodoro"]="Pomodoro",["watch"]="Stopwatch"};
    string mode="timer",distractions="";
    string? id;
    bool mini,changing,closed;
    int? lastSecond;
    Appointment? Item=>mode=="watch"?null:app.Events.FirstOrDefault(x=>!x.Done && x.Type==mode && x.Id==id);
    readonly Grid core;
    readonly StackPanel main;
    readonly Border footer;
    public ClockWindow()
    {
        Title=Brand.Name+" · Timers and Focus";
        Width=459;Height=505;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;Topmost=true;
        var root=new Grid();_=new StudioFrame(this,root);shelf=new(this,root);
        var body=new DockPanel();root.Children.Add(body);
        var bar=new DockPanel{Height=49,Background=Brushes.Transparent,Margin=new(19,0,11,0)};
        Draggable(this,bar);
        Studio.Dock(bar,Icon("\uE711","Close",Close,11),System.Windows.Controls.Dock.Right);
        Studio.Dock(bar,Icon("\uE712","Actions (Ctrl+K)",Commands),System.Windows.Controls.Dock.Right);
        compact=Icon("\uE73F","Compact view (Ctrl+M)",Compact,13);
        Studio.Dock(bar,compact,System.Windows.Controls.Dock.Right);
        heading=Text("Timers and Focus",14,"Ink",true);bar.Children.Add(heading);
        Studio.Dock(body,bar,System.Windows.Controls.Dock.Top);
        var segments=new UniformGrid{Columns=4,Rows=1};
        choices=new Border{Child=segments,CornerRadius=new(9),Margin=new(17,2,17,0),Padding=new(3)};
        choices.SetResourceReference(Border.BackgroundProperty,"Inset");
        foreach(var item in captions)
        {
            var name=Text(item.Value,12.5);
            name.HorizontalAlignment=HorizontalAlignment.Center;
            var b=Describe(new Button{Style=(Style)FindResource("QuietButton"),Content=new Border{Child=name,CornerRadius=new(6),Height=28},Padding=new(0)},item.Value);
            b.Click+=(_,_)=>SelectMode(item.Key);
            modes[item.Key]=b;segments.Children.Add(b);
        }
        Studio.Dock(body,choices,System.Windows.Controls.Dock.Top);
        next=Text("",12,"Muted");next.TextAlignment=TextAlignment.Center;next.Margin=new(16,0,16,0);
        footer=new Border{Height=39,BorderThickness=new(0,1,0,0),Child=next};
        footer.SetResourceReference(Border.BorderBrushProperty,"Hairline");
        Studio.Dock(body,footer,System.Windows.Controls.Dock.Bottom);
        main=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new(12,5,12,9)};
        var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Content=main};
        body.Children.Add(scroll);
        face=new Grid{Width=196,Height=196,Margin=new(0,0,0,4)};
        var track=new Ellipse{StrokeThickness=5};track.SetResourceReference(Shape.StrokeProperty,"Track");face.Children.Add(track);
        ring=new ShapePath{StrokeThickness=5,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
        ring.SetResourceReference(Shape.StrokeProperty,"Accent");face.Children.Add(ring);
        core=new Grid();
        core.Children.Add(face);main.Children.Add(core);
        var numbers=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        label=Text("",12,"Muted",true);label.HorizontalAlignment=HorizontalAlignment.Center;label.MaxWidth=146;
        value=Text("10:00",40,"Ink",true);value.HorizontalAlignment=HorizontalAlignment.Center;
        value.FontFamily=new FontFamily("Segoe UI Variable Display, Segoe UI");
        System.Windows.Documents.Typography.SetNumeralAlignment(value,FontNumeralAlignment.Tabular);
        numbers.Children.Add(label);numbers.Children.Add(value);
        core.Children.Add(numbers);
        durationRow=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new(0,8,0,0)};
        duration=Describe(new TextBox{Width=84,Height=30,Padding=new(7,3,7,3),TextAlignment=TextAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,MaxLength=10,ToolTip="30s, 10m, 2h or a number of minutes"},"Duration");
        duration.TextChanged+=(_,_)=>{if(!changing && mode!="watch"){durations[mode]=duration.Text;lastSecond=null;Tick();}};
        durationRow.Children.Add(Icon("\uE738","Subtract five minutes",()=>Adjust(-5),12));
        durationRow.Children.Add(duration);durationRow.Children.Add(Icon("\uE710","Add five minutes",()=>Adjust(5),12));
        tune=Icon("\uE713","Choose distracting apps",Rules,14);tune.Margin=new(6,0,0,0);durationRow.Children.Add(tune);
        main.Children.Add(durationRow);
        presetRow=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new(0,6,0,0)};
        foreach(string preset in new[]{"5m","15m","25m","45m"})
        {
            string val=preset;
            var chip=Describe(new Button{Content=val,Style=(Style)FindResource("QuietButton"),FontSize=11.5,Padding=new(8,2,8,2),MinHeight=24,Margin=new(3,0,3,0)},val+" preset");
            chip.Click+=(_,_)=>{duration.Text=val;};
            presetRow.Children.Add(chip);
        }
        main.Children.Add(presetRow);
        hint=Text("",12,"Muted");
        hint.TextAlignment=TextAlignment.Center;hint.Margin=new(4,7,4,11);hint.TextWrapping=TextWrapping.Wrap;hint.MaxHeight=36;
        AutomationProperties.SetLiveSetting(hint,AutomationLiveSetting.Polite);main.Children.Add(hint);
        var controls=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        primary=Small("Start",Act);primary.MinWidth=111;primary.Height=34;primary.FontSize=13.5;
        primary.SetResourceReference(BackgroundProperty,"Accent");primary.SetResourceReference(ForegroundProperty,"OnAccent");
        secondary=Small("Stop",Stop);secondary.MinWidth=80;secondary.Height=34;secondary.Margin=new(8,0,0,0);
        extraBtn=Small("Lap",ExtraAction);extraBtn.MinWidth=68;extraBtn.Height=34;extraBtn.Margin=new(8,0,0,0);
        controls.Children.Add(primary);controls.Children.Add(secondary);controls.Children.Add(extraBtn);main.Children.Add(controls);
        PreviewKeyDown+=Keys;
        timer.Tick+=(_,_)=>Tick();
        IsVisibleChanged+=(_,_)=>{if(!IsVisible)timer.Stop();else if(IsLoaded)Tick();};
        StateChanged+=(_,_)=>Tick();
        app.AgendaChanged+=Refresh;
        Closed+=(_,_)=>{closed=true;timer.Stop();app.AgendaChanged-=Refresh;};
        Loaded+=(_,_)=>Refresh();
        var active=app.ActiveFocus??app.Events.FirstOrDefault(x=>!x.Done && x.Type=="timer");
        distractions=app.Distractions;
        SelectMode(active?.Type??"timer",active?.Id);
    }
    internal void SelectMode(string kind,string? selected=null)
    {
        if(!modes.ContainsKey(kind))return;
        mode=kind;
        id=selected??app.Events.FirstOrDefault(e=>!e.Done && e.Type==mode)?.Id;
        changing=true;
        duration.Text=durations.GetValueOrDefault(mode,"");
        changing=false;
        foreach(var (key,button) in modes)
        {
            var box=(Border)button.Content;
            if(key==mode)box.SetResourceReference(Border.BackgroundProperty,"GlassSelection");
            else box.Background=Brushes.Transparent;
            ((TextBlock)box.Child).SetResourceReference(TextBlock.ForegroundProperty,key==mode?"Ink":"Muted");
            AutomationProperties.SetItemStatus(button,key==mode?"Selected":"");
        }
        Refresh();
    }
    Appointment? Draft()
    {
        string value=duration.Text.Trim();
        if(value.Length==0 || value.Any(char.IsWhiteSpace))return null;
        if(value.All(char.IsAsciiDigit))value+="m";
        return Agenda.Parse(mode+" "+value,DateTimeOffset.Now);
    }
    void Adjust(int delta)
    {
        double secs=Draft()?.LengthSeconds??0;
        if(delta<0 && secs>0 && secs<=60){duration.Text=Math.Max(5,(int)secs-10)+"s";return;}
        double minutes=secs/60;
        duration.Text=Math.Clamp((int)Math.Ceiling(minutes)+delta,1,999999)+"m";
    }
    void ExtraAction()
    {
        if(mode=="watch"){Lap();return;}
        if(Item is not Appointment active)return;
        var updated=active.PausedSeconds.HasValue
            ? active with { PausedSeconds=active.PausedSeconds.Value+300, LengthSeconds=active.LengthSeconds+300 }
            : active with { Start=active.Start.AddMinutes(5), LengthSeconds=active.LengthSeconds+300 };
        app.AddTimer(updated,distractions);
    }
    void Refresh()
    {
        if(closed)return;
        bool watch=mode=="watch";
        if(id!=null && Item==null)id=app.Events.FirstOrDefault(x=>x.Type==mode && !x.Done)?.Id;
        var active=Item;
        bool running=watch?app.Stopwatch.IsRunning:active is {PausedSeconds:null};
        bool started=watch?app.Stopwatch.Elapsed>TimeSpan.Zero:active!=null;
        bool focus=mode is "focus" or "pomodoro";
        heading.Text=mini?captions[mode]:"Timers and Focus";
        choices.Visibility=mini?Visibility.Collapsed:Visibility.Visible;
        face.Visibility=mini?Visibility.Collapsed:Visibility.Visible;
        label.Visibility=mini?Visibility.Collapsed:Visibility.Visible;
        durationRow.Visibility=watch || started || mini?Visibility.Collapsed:Visibility.Visible;
        presetRow.Visibility=durationRow.Visibility;
        tune.Visibility=focus?Visibility.Visible:Visibility.Collapsed;
        primary.Content=running?"Pause":started?"Resume":"Start "+(mode=="watch"?"watch":captions[mode].ToLowerInvariant());
        secondary.Content=watch?"Reset":"Stop";
        secondary.Visibility=started?Visibility.Visible:Visibility.Collapsed;
        extraBtn.Content=watch?"Lap":"+5m";
        extraBtn.Visibility=!mini && ((watch && running) || (!watch && started))?Visibility.Visible:Visibility.Collapsed;
        label.Text=watch?running?"Running":"Stopwatch":active?.PausedSeconds!=null?"Paused":active?.Title??captions[mode];
        label.ToolTip=label.Text;
        hint.Visibility=mini?Visibility.Collapsed:Visibility.Visible;
        if(active!=null)hint.Text=running?"Ends at "+active.Start.LocalDateTime.ToString("t")+(app.Guarded && focus?"  ·  App reminders on":""):"Paused";
        else if(watch)hint.Text=app.Laps.Count>0?$"Lap {app.Laps.Count}  ·  {Format(app.Laps[^1].TotalSeconds)}":"Press Ctrl + L or Lap to record a split";
        else if(focus)hint.Text=distractions.Length==0?"No distracting apps selected":"App reminders  ·  "+distractions.Replace(";"," · ");
        else hint.Text="Use s for seconds, m for minutes or h for hours";
        var scheduled=app.Events.FirstOrDefault(e=>e.Scheduled && !e.Done && e.Start>DateTimeOffset.Now);
        int runningTimers=app.Events.Count(e=>!e.Scheduled && !e.Done);
        var other=app.ActiveFocus;
        next.Text=other!=null && other.Id!=active?.Id?other.Title+"  ·  Ctrl + K to switch or end focus":
            runningTimers>1?$"{runningTimers} active timers  ·  Ctrl + K to switch":
            scheduled==null?"Actions   Ctrl K      ·      Compact view   Ctrl M":"Up next   ·   "+scheduled.Display;
        next.ToolTip=next.Text;
        footer.Visibility=mini?Visibility.Collapsed:Visibility.Visible;
        main.Margin=mini?new(5,0,5,8):new(12,5,12,9);
        lastSecond=null;Tick();
    }
    static string Format(double seconds)
    {
        int n=(int)Math.Clamp(seconds,0,int.MaxValue);
        return (n>=3600?$"{n/3600:00}:":"")+$"{n%3600/60:00}:{n%60:00}";
    }
    void Tick()
    {
        var active=Item;
        bool watch=mode=="watch";
        bool runs=watch?app.Stopwatch.IsRunning:active is {PausedSeconds:null};
        if(runs && IsVisible && WindowState!=WindowState.Minimized && !closed)timer.Start();else timer.Stop();
        double length=active?.LengthSeconds??(watch?0:Draft()?.LengthSeconds??0);
        double t=watch?app.Stopwatch.Elapsed.TotalSeconds:active?.PausedSeconds??(active==null?length:(active.Start-DateTimeOffset.Now).TotalSeconds);
        int seconds=(int)Math.Clamp(watch?Math.Floor(t):Math.Ceiling(t),0,int.MaxValue);
        if(seconds==lastSecond)return;
        lastSecond=seconds;
        value.Text=Format(seconds);
        value.FontSize=mini?30:seconds>=360000?23:seconds>=3600?30:42;
        if(!watch && active==null)primary.IsEnabled=length>0;
        else primary.IsEnabled=true;
        double progress=watch?(seconds%60)/60d:length>0?Math.Clamp(t/length,0,1):0;
        if(mini || progress<=0){ring.Data=null;return;}
        double angle=Math.Min(.99999,progress)*Math.PI*2;
        const double radius=95.5;
        var path=new StreamGeometry();
        using(var dc=path.Open())
        {
            dc.BeginFigure(new(98,2.5),false,false);
            dc.ArcTo(new(98+Math.Sin(angle)*radius,98-Math.Cos(angle)*radius),new Size(radius,radius),0,progress>.5,SweepDirection.Clockwise,true,false);
        }
        path.Freeze();ring.Data=path;
    }
    void Act()
    {
        try
        {
            if(mode=="watch")
            {
                if(app.Stopwatch.IsRunning)app.Stopwatch.Stop();else app.Stopwatch.Start();
                Refresh();return;
            }
            var item=Item;
            if(item==null)
            {
                if(mode is "focus" or "pomodoro" && app.ActiveFocus!=null && MessageBox.Show(this,"Replace the current focus session?",Title,
                    MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                item=Draft()??throw new FormatException("Enter a duration such as 10m.");
            }
            else item=item.PausedSeconds.HasValue?item.Resume(DateTimeOffset.Now):item.Pause(DateTimeOffset.Now);
            id=item.Id;app.AddTimer(item,distractions);
        }
        catch(Exception e){if(mini)Compact();hint.Text=e.Message;}
    }
    void Stop()
    {
        if(mode=="watch"){app.Stopwatch.Reset();app.Laps.Clear();Refresh();return;}
        if(Item is not Appointment active)return;
        if(active.Type=="pomodoro"){durations["pomodoro"]="25m";}
        app.EditAgenda(app.Events.Where(e=>e.Id!=active.Id));
    }
    void Lap()
    {
        if(mode!="watch" || !app.Stopwatch.IsRunning)return;
        app.Laps.Add(app.Stopwatch.Elapsed);Refresh();
    }
    void Rules()
    {
        var dialog=new FocusRules(distractions){Owner=this};
        if(dialog.ShowDialog()!=true)return;
        try
        {
            distractions=dialog.Value;
            app.SaveDistractions(distractions);
            if(Item is Appointment a && a.Type is "focus" or "pomodoro")app.AddTimer(a,distractions);
            Refresh();
        }
        catch(Exception ex){hint.Text=ex.Message;}
    }
    void Compact()
    {
        double center=Left+ActualWidth/2;
        mini=!mini;
        Width=mini?330:459;Height=mini?184:505;
        Left=center-Width/2;
        var text=mini?"Expand (Ctrl+M)":"Compact view (Ctrl+M)";
        compact.Content=Symbol(mini?"\uE740":"\uE73F",13,"Ink");
        compact.ToolTip=text;Describe(compact,text);Refresh();
    }
    public void Redirect(string name)
    {
        if(mini)Compact();
        hint.Text=name+" can wait. Stop to end focus.";
        Activate();Native.SetForegroundWindow(new WindowInteropHelper(this).Handle);
    }
    void Keys(object sender,KeyEventArgs e)
    {
        if(shelf.Opened || e.Handled)return;
        var mods=Keyboard.Modifiers;
        if(mods==ModifierKeys.None && e.Key==Key.Escape){e.Handled=true;Close();return;}
        if(mods==ModifierKeys.Control && e.Key is >=Key.D1 and <=Key.D4)
        {e.Handled=true;SelectMode(captions.Keys.ElementAt(e.Key-Key.D1));return;}
        Action? action=(mods,e.Key) switch{
            (ModifierKeys.Control,Key.K)=>Commands,(ModifierKeys.Control,Key.M)=>Compact,(ModifierKeys.Control,Key.L)=>Lap,
            (ModifierKeys.None,Key.Enter) when Keyboard.FocusedElement is not Button=>Act,
            (ModifierKeys.None,Key.Space) when Keyboard.FocusedElement is not (Button or TextBox)=>Act,
            _=>null};
        if(action!=null){e.Handled=true;if(!e.IsRepeat)action();}
    }
    void Commands()
    {
        if(mini){Compact();UpdateLayout();}
        var actions=new List<ShelfAction>();
        if(primary.IsEnabled)actions.Add(new((string)primary.Content,"\uE768","Enter",Act));
        if(secondary.IsVisible)actions.Add(new((string)secondary.Content,"\uE71A","",Stop));
        if(mode=="watch")
        {
            if(app.Stopwatch.IsRunning)actions.Add(new("Record lap","\uE823","Ctrl L",Lap));
            if(app.Laps.Count>0)actions.Add(new("Show lap times","\uE8FD","",()=>{
                TimeSpan previous=TimeSpan.Zero;
                var splits=app.Laps.Select((lap,i)=>{var span=lap-previous;previous=lap;return $"Lap {i+1}     {span:mm\\:ss\\.ff}     {lap:hh\\:mm\\:ss\\.ff}";});
                new ReviewWindow("Lap times",string.Join("\r\n",splits),false){Owner=this}.ShowDialog();
            }));
        }
        if(mode is "focus" or "pomodoro")actions.Add(new("Choose distracting apps…","\uE713","",Rules));
        if(app.ActiveFocus is { } active && active.Id!=Item?.Id)actions.Add(new("End focus","\uE71A","",app.EndFocus));
        actions.Add(new("New timer","\uE710","",()=>{SelectMode("timer");id=null;Refresh();duration.Focus();duration.SelectAll();},"Timer"));
        actions.Add(new("Start a five-minute break","\uE823","",()=>{SelectMode("timer");id=null;duration.Text="5m";Act();},"Timer"));
        actions.Add(new("Compact view","\uE73F","Ctrl M",Compact,"Window"));
        actions.Add(new(Topmost?"Stop keeping on top":"Keep on top","\uE718","",()=>Topmost=!Topmost,"Window"));
        foreach(var item in app.Events.Where(i=>!i.Done && !i.Scheduled))
            actions.Add(new(item.Title+(item.PausedSeconds!=null?" · Paused":" · "+item.Start.LocalDateTime.ToString("t")),"\uE823","",()=>SelectMode(item.Type,item.Id),"Running"));
        shelf.Show(actions);
    }
}

internal sealed class FocusRules:ToolWindow
{
    readonly List<string> names;
    readonly StackPanel rows;
    public string Value=>string.Join(";",names);
    public FocusRules(string initial):base("Distracting apps",438)
    {
        names=initial.Split(';',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).ToList();
        rows=Studio.Group(Form,"During focus","When you open one of these apps, the timer comes to the front. You can pause here or end focus from the tray.");
        var input=Field("Process name (e.g. discord, chrome)");
        void AddName(string raw)
        {
            string name=raw.Trim();
            if(name.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))name=name[..^4];
            if(name=="" || name.Contains(';') || name.Equals(Brand.Name,StringComparison.OrdinalIgnoreCase))return;
            if(!names.Contains(name,StringComparer.OrdinalIgnoreCase))names.Add(name);
        }
        void ShowApps()
        {
            rows.Children.Clear();
            foreach(string name in names.ToArray())
                Studio.Row(rows,name,Studio.Icon("\uE738","Remove "+name,()=>{names.Remove(name);ShowApps();},11));
            Studio.Link(rows,"Browse for apps…","\uE710",()=>{
                var dialog=new Microsoft.Win32.OpenFileDialog{Filter="Windows apps|*.exe",Multiselect=true};
                if(dialog.ShowDialog(this)!=true)return;
                foreach(var path in dialog.FileNames)AddName(System.IO.Path.GetFileNameWithoutExtension(path));
                ShowApps();
            });
        }
        input.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter && input.Text.Trim()!=""){e.Handled=true;AddName(input.Text);input.Clear();ShowApps();}};
        ShowApps();
        var apply=Button("Done",()=>{if(input.Text.Trim()!=""){AddName(input.Text);input.Clear();}DialogResult=true;});apply.IsDefault=true;
        Bar(Button("Cancel",Close),apply);
        Finish();
    }
}
