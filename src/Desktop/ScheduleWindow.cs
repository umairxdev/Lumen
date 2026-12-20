using System.Diagnostics;
using System.Windows.Automation;
using System.Windows.Threading;

namespace Lumen;

public sealed partial class ScheduleWindow:Window
{
    readonly App app=App.Current;
    readonly MonthPicker month;
    readonly TextBox search;
    readonly ListBox results;
    readonly TextBlock status,empty,upNext,upNextTime,day;
    readonly Button primary;
    readonly ActionShelf shelf;
    readonly CancellationTokenSource lifetime=new();
    CancellationTokenSource request=new();
    bool busy,loading;
    Appointment? Current=>(results.SelectedItem as ListBoxItem)?.Tag as Appointment;
    public ScheduleWindow()
    {
        Title=Brand.Name+" · Calendar";Width=788;Height=501;MinWidth=619;MinHeight=424;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid();_=new StudioFrame(this,root,true);
        var row=new DockPanel();root.Children.Add(row);
        var side=new DockPanel{Margin=new(16,5,16,14)};
        var border=new Border{Width=299,Child=side,CornerRadius=new(15,0,0,15),BorderThickness=new(0,0,1,0)};
        border.SetResourceReference(Border.BackgroundProperty,"Sidebar");
        border.SetResourceReference(Border.BorderBrushProperty,"Hairline");
        Studio.Dock(row,border,Dock.Left);
        month=new MonthPicker(DateTime.Today);
        Studio.Draggable(this,month);
        Studio.Dock(side,month,Dock.Top);
        var tools=new DockPanel{Margin=new(3,9,3,12)};
        Studio.Dock(tools,Studio.Small("Today",()=>month.Choose(DateTime.Today)),Dock.Right);
        var zone=Studio.Text(TimeZoneInfo.Local.StandardName,12,"Muted");zone.ToolTip=TimeZoneInfo.Local.DisplayName;tools.Children.Add(zone);
        Studio.Dock(side,tools,Dock.Top);
        var next=new StackPanel{Margin=new(5,2,5,0),VerticalAlignment=VerticalAlignment.Center};
        Studio.Rule(next);
        var label=Studio.Text("Up next",12,"Muted",true);label.Margin=new(0,11,0,6);next.Children.Add(label);
        upNext=Studio.Text("",14,"Ink",true);next.Children.Add(upNext);
        upNextTime=Studio.Text("",12.5,"Muted");upNextTime.Margin=new(0,3,0,0);next.Children.Add(upNextTime);
        side.Children.Add(next);
        var main=new DockPanel();
        row.Children.Add(main);
        var bar=new DockPanel{Height=56,Margin=new(7,0,10,0),Background=Brushes.Transparent};
        Studio.Draggable(this,bar);
        Studio.Dock(bar,Studio.Icon("\uE711","Close calendar",Close,11),Dock.Right);
        Studio.Dock(bar,Studio.Icon("\uE710","New event (Ctrl+N)",()=>Edit(null)),Dock.Right);
        bar.Children.Add(Studio.Search(out search,"Search events",15,false));
        Studio.Dock(main,bar,Dock.Top);
        var divider=new Border{Height=1};divider.SetResourceReference(Border.BackgroundProperty,"Hairline");Studio.Dock(main,divider,Dock.Top);
        day=Studio.Text("",18,"Ink",true);day.Margin=new(21,14,12,12);Studio.Dock(main,day,Dock.Top);
        var footer=new DockPanel{Margin=new(11,0,7,0),Height=36};
        var line=new Border{BorderThickness=new(0,1,0,0),Child=footer};line.SetResourceReference(Border.BorderBrushProperty,"Hairline");
        Studio.Dock(main,line,Dock.Bottom);
        var menu=Studio.Small("Actions   Ctrl K",Commands);menu.Style=(Style)FindResource("QuietButton");
        Studio.Dock(footer,menu,Dock.Right);
        primary=Studio.Small("New event   ↵",()=>Edit(Current));primary.Style=(Style)FindResource("QuietButton");
        Studio.Dock(footer,primary,Dock.Right);
        status=Studio.Text("",11.5,"Muted");AutomationProperties.SetLiveSetting(status,AutomationLiveSetting.Polite);footer.Children.Add(status);
        var listArea=new Grid{Margin=new(10,0,9,8)};
        results=Studio.Describe(new ListBox{Style=(Style)FindResource("QuietList")},"Events");
        listArea.Children.Add(results);
        var blank=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new(10,0,10,30)};
        blank.Children.Add(Studio.Symbol("\uE787",28));
        empty=Studio.Text("",14,"Muted");empty.TextAlignment=TextAlignment.Center;empty.Margin=new(0,14,0,0);
        empty.TextWrapping=TextWrapping.Wrap;blank.Children.Add(empty);blank.IsHitTestVisible=false;
        listArea.Children.Add(blank);main.Children.Add(listArea);
        results.SelectionChanged+=(_,_)=>{
            primary.Content=Current==null?"New event   ↵":"Edit   ↵";
            blank.Visibility=results.Items.Count==0?Visibility.Visible:Visibility.Collapsed;
        };
        shelf=new(this,root);
        month.Selected+=()=>{if(search.Text!="")search.Clear();else Refresh();};
        search.TextChanged+=(_,_)=>Refresh();
        PreviewKeyDown+=Keys;
        Loaded+=(_,_)=>{app.AgendaChanged+=Refresh;search.Focus();Refresh();};
        Closed+=(_,_)=>{app.AgendaChanged-=Refresh;request.Cancel();lifetime.Cancel();};
        SizeChanged+=(_,_)=>{
            border.Width=ActualWidth<680?257:299;
            next.Visibility=ActualHeight<469?Visibility.Collapsed:Visibility.Visible;
            status.Visibility=ActualWidth<688?Visibility.Collapsed:Visibility.Visible;
        };
    }
    static string On(DateTime date)=>date==DateTime.Today?"Today":date==DateTime.Today.AddDays(1)?"Tomorrow":date.ToString("ddd, d MMM");
    void Message(string text,bool error=false)
    {
        status.Text=text;status.ToolTip=text;status.SetResourceReference(TextBlock.ForegroundProperty,error?"Alert":"Muted");
    }
    async void Refresh()
    {
        if(!IsLoaded || lifetime.IsCancellationRequested)return;
        var oldReq=request;
        request=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        try{oldReq.Cancel();}catch{}
        var token=request.Token;
        var selected=Current;
        var date=month.Date;
        var start=month.First;
        string query=search.Text.Trim();
        var snapshot=app.Events;
        loading=true;primary.IsEnabled=false;
        try
        {
            var view=await Task.Run(()=>{
                var now=DateTimeOffset.Now;
                var marked=new HashSet<DateTime>();
                var events=new List<Appointment>();
                Appointment? next=null;
                foreach(var item in snapshot.Where(x=>x.Scheduled))
                {
                    token.ThrowIfCancellationRequested();
                    var soon=item.Instances(now,DateTimeOffset.MaxValue).FirstOrDefault();
                    if(soon!=null && (next==null || next.Start>soon.Start))next=soon;
                    foreach(var e in item.Instances(start,start.AddDays(42)))marked.Add(e.Start.LocalDateTime.Date);
                    if(query.Length>0)
                    {
                        if((item.Title+"\n"+item.Location+"\n"+item.Details).Contains(query,StringComparison.OrdinalIgnoreCase))
                            events.Add(soon??item);
                    }
                    else
                    {
                        events.AddRange(item.Instances(date,date.AddDays(31)));
                        if(events.Count>800)events=events.OrderBy(x=>x.Start).Take(200).ToList();
                    }
                }
                return (events:events.OrderBy(x=>x.Start).Take(201).ToArray(),marked,next);
            },token);
            if(token.IsCancellationRequested)return;
            month.Mark(view.marked);
            upNext.Text=view.next?.Title??"No upcoming events";
            upNextTime.Text=view.next==null?"":On(view.next.Start.LocalDateTime.Date)+"  ·  "+view.next.Start.LocalDateTime.ToString("t");
            day.Text=query!=""?"Search results":(date==DateTime.Today?"Today":date.ToString("dddd"))+", "+date.ToString("d MMMM");
            results.Items.Clear();
            DateTime last=date;
            foreach(var item in view.events.Take(200))
            {
                var local=item.Start.LocalDateTime;
                var entry=new StackPanel{Margin=new(2,4,2,4)};
                if(local.Date!=last || query!="" && results.Items.Count==0)
                {
                    var header=Studio.Text(On(local.Date),12,"Muted",true);header.Margin=new(0,6,0,9);entry.Children.Add(header);
                }
                last=local.Date;
                var body=new DockPanel();
                var times=new StackPanel{Width=65,VerticalAlignment=VerticalAlignment.Center};
                times.Children.Add(Studio.Text(local.ToString("HH:mm"),13,"Ink",true));
                if(item.Type=="Event")times.Children.Add(Studio.Text(local.AddMinutes(item.Duration).ToString("HH:mm"),12,"Muted"));
                Studio.Dock(body,times,Dock.Left);
                var tick=new Border{Width=3,CornerRadius=new(2),Margin=new(0,2,13,2)};
                tick.SetResourceReference(Border.BackgroundProperty,item.Type=="Event"?"Accent":"Muted");Studio.Dock(body,tick,Dock.Left);
                if(item.Link!="")Studio.Dock(body,Studio.Symbol("\uE71B",14,"Accent"),Dock.Right);
                var words=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new(0,0,8,0)};
                words.Children.Add(Studio.Text(item.Title,14,"Ink",true));
                string detail=string.Join("  ·  ",new[]{item.Type=="remind"?"Reminder":"",item.Location,item.Repeat=="None"?"":item.Repeat,item.Early==0?"":item.Early+" min before"}.Where(s=>s!=""));
                words.Children.Add(Studio.Text(detail!=""?detail:item.Link!=""?"Online meeting":item.Duration+" min",12,"Muted"));
                body.Children.Add(words);entry.Children.Add(body);
                var cell=Studio.Describe(new ListBoxItem{Tag=item,Content=entry,Cursor=Cursors.Hand},item.Display);
                cell.MouseDoubleClick+=(_,e)=>{e.Handled=true;Edit(item);};
                cell.PreviewMouseRightButtonDown+=(_,e)=>{e.Handled=true;results.SelectedItem=cell;Commands();};
                results.Items.Add(cell);
                if(selected?.Id==item.Id && selected.Start==item.Start)results.SelectedItem=cell;
            }
            if(results.SelectedIndex<0 && results.Items.Count>0)results.SelectedIndex=0;
            if(Current!=null)results.ScrollIntoView(results.SelectedItem);
            empty.Text=query!=""?"No matching events":"Your next 31 days are clear.\nPress Ctrl + N to add an event.";
            ((FrameworkElement)empty.Parent).Visibility=results.Items.Count==0?Visibility.Visible:Visibility.Collapsed;
            Message(view.events.Length>200?"First 200 events":query!=""?"All dates":"Next 31 days");
        }
        catch(OperationCanceledException){}
        catch(Exception){if(!token.IsCancellationRequested)Message("Calendar unavailable. Check time zones.",true);}
        finally{if(!token.IsCancellationRequested){loading=false;primary.IsEnabled=true;}}
    }
    void Keys(object sender,KeyEventArgs e)
    {
        if(shelf.Opened || busy || e.Key==Key.ImeProcessed)return;
        if(e.Key==Key.Escape){e.Handled=true;if(search.Text!="")search.Clear();else Close();return;}
        if(Keyboard.Modifiers==ModifierKeys.Control)
        {
            Action? action=e.Key switch{
                Key.K=>Commands,Key.T=>()=>month.Choose(DateTime.Today),Key.F=>()=>{search.Focus();search.SelectAll();},
                Key.N=>()=>Edit(null),Key.D when Current!=null=>()=>Edit(Current,true),_=>null};
            if(action!=null){e.Handled=true;if(!e.IsRepeat)action();}
            return;
        }
        if(Keyboard.Modifiers!=ModifierKeys.None || !search.IsKeyboardFocusWithin && !results.IsKeyboardFocusWithin)return;
        if(e.Key==Key.Enter){e.Handled=true;if(!e.IsRepeat && !loading)Edit(Current);}
        if(e.Key is Key.Down or Key.Up && results.Items.Count!=0)
        {
            e.Handled=true;
            results.SelectedIndex=Math.Clamp(results.SelectedIndex+(e.Key==Key.Down?1:-1),0,results.Items.Count-1);
            results.ScrollIntoView(results.SelectedItem);
        }
    }
    void Edit(Appointment? item,bool duplicate=false)
    {
        if(busy || loading && item!=null)return;
        try
        {
            var selected=item==null?null:app.Events.FirstOrDefault(x=>x.Id==item.Id);
            if(item!=null && selected==null){Refresh();return;}
            if(duplicate && item!=null)selected=item with{Id=Guid.NewGuid().ToString("N"),Title=item.Title+" copy",Origin=null,Repeat="None"};
            var editor=new EventEditor(month.Date,selected){Owner=this};
            if(editor.ShowDialog()!=true || editor.Result is not Appointment result)return;
            app.EditAgenda(app.Events.Where(x=>x.Id!=result.Id).Append(result));
            month.Choose(result.Start.LocalDateTime.Date);
        }
        catch(Exception ex){Message(ex.Message,true);}
    }
    void Commands()
    {
        if(busy || loading)return;
        var list=new List<ShelfAction>();
        if(Current is Appointment item)
        {
            list.Add(new(item.Repeat=="None"?"Edit event":"Edit series","\uE70F","Enter",()=>Edit(item)));
            if(Agenda.WebAddress(item.Link) && !app.Config.Offline)list.Add(new("Open meeting link…","\uE71B","",()=>Run(()=>Join(item))));
            list.Add(new("Duplicate event","\uE8C8","Ctrl D",()=>Edit(item,true)));
            list.Add(new("Copy event details","\uE8C8","",()=>Run(()=>app.ClipboardService.Copy(Lumen.Windows.Clip.FromText(item.Display+"\r\n"+item.Location+"\r\n"+item.Link+"\r\n"+item.Details)))));
        }
        list.Add(new("New event","\uE710","Ctrl N",()=>Edit(null),"Calendar"));
        list.Add(new("Go to today","\uE787","Ctrl T",()=>month.Choose(DateTime.Today),"Calendar"));
        list.Add(new("Import iCalendar…","\uE8B7","",()=>Run(Import),"File"));
        list.Add(new("Export iCalendar…","\uE74E","",()=>Run(Export),"File"));
        if(Current is Appointment remove)
            list.Add(new(remove.Repeat=="None"?"Delete event…":"Delete entire series…","\uE74D","",()=>Remove(remove),"Delete",true));
        shelf.Show(list);
    }
    bool Confirm(string message)=>MessageBox.Show(this,message,Title,MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)==MessageBoxResult.OK;
    void Remove(Appointment item)
    {
        if(!Confirm((item.Repeat=="None"?"Delete event":"Delete all occurrences of")+$" “{item.Title}”?"))return;
        app.EditAgenda(app.Events.Where(x=>x.Id!=item.Id));
    }
    async void Run(Func<Task> action)
    {
        if(busy)return;
        busy=true;
        try{await action();}
        catch(OperationCanceledException){}
        catch(Exception ex){if(IsVisible)Message(ex.Message,true);}
        finally{busy=false;}
    }
    async Task Join(Appointment item)
    {
        if(!app.Config.Offline && Agenda.WebAddress(item.Link) && Confirm("Open in your browser?\n\n"+item.Link))
            await Task.Run(()=>{using var p=Process.Start(new ProcessStartInfo(new Uri(item.Link).AbsoluteUri){UseShellExecute=true});});
    }
    async Task Import()
    {
        var picker=new Microsoft.Win32.OpenFileDialog{Filter="Calendar|*.ics"};
        if(picker.ShowDialog(this)!=true)return;
        var imports=await Task.Run(()=>{
            if(new FileInfo(picker.FileName).Length>4_000_000)throw new FormatException("Use an iCalendar file smaller than 4 MB.");
            var now=DateTimeOffset.Now;
            return Agenda.Import(File.ReadAllText(picker.FileName)).DistinctBy(x=>x.Id).Select(x=>x.Start<=now?x.Advance(now):x).ToArray();
        },lifetime.Token);
        if(!IsVisible)return;
        var ids=app.Events.Select(a=>a.Id).ToHashSet();
        var add=imports.Where(i=>!ids.Contains(i.Id)).ToArray();
        if(add.Length==0){Message("No new events in this file.");return;}
        var review=new ReviewWindow("Import calendar",string.Join("\r\n",add.Select(x=>x.Display)),false,"Add "+add.Length+" events",
            "Times are local. Existing IDs will be skipped. Meeting links open only by request."){Owner=this};
        if(review.ShowDialog()==true)app.EditAgenda(app.Events.Concat(add).DistinctBy(x=>x.Id));
    }
    async Task Export()
    {
        var picker=new Microsoft.Win32.SaveFileDialog{Filter="Calendar|*.ics",FileName="calendar.ics"};
        if(picker.ShowDialog(this)!=true)return;
        var snapshot=app.Events;
        await Task.Run(()=>File.WriteAllText(picker.FileName,Agenda.Export(snapshot)),lifetime.Token);
        Message("Calendar exported.");
    }
}
