using System.Windows.Threading;

namespace Lumen;

public partial class Palette
{
    readonly DispatcherTimer widgetTimer=new(DispatcherPriority.Background);
    int WidgetHeight=>Width>=490 && (app.Config.ClockWidget || app.Config.AgendaWidget)?64:0;
    void UpdateWidgets()
    {
        widgetTimer.Stop();
        if(WidgetHeight==0 || Input.Text.Length>0)
        {
            WidgetStrip.Visibility=Visibility.Collapsed;
            Widgets.Children.Clear();
            return;
        }
        WidgetStrip.Visibility=Visibility.Visible;
        if(!IsVisible){Widgets.Children.Clear();return;}
        var now=DateTimeOffset.Now;
        int count=0;
        void Add(string id,string glyph,string heading,string value)
        {
            if(Widgets.Children.Count<=count || ((Button)Widgets.Children[count]).Tag as string!=id)
            {
                while(Widgets.Children.Count>count)Widgets.Children.RemoveAt(count);
                var body=new DockPanel();
                var mark=Studio.Symbol(glyph,18,"Accent");mark.Margin=new(4,0,13,0);
                Studio.Dock(body,mark,Dock.Left);
                var words=new StackPanel();
                words.Children.Add(Studio.Text("",11.5,"Muted"));
                words.Children.Add(Studio.Text("",14,"Ink",true));
                body.Children.Add(words);
                var b=new Button{Tag=id,Style=(Style)FindResource("QuietButton"),Padding=new(10,2,10,2),Content=body};
                b.Click+=(_,_)=>Direct(Builtins.Catalog(app.Config.Offline,app.HasWinget).First(e=>e.Id==id));
                Widgets.Children.Add(b);
            }
            var button=(Button)Widgets.Children[count++];
            var stack=(StackPanel)((DockPanel)button.Content).Children[1];
            ((TextBlock)stack.Children[0]).Text=heading;
            ((TextBlock)stack.Children[1]).Text=value;
            Studio.Describe(button,heading+" "+value);
        }
        bool seconds=false;
        static string FormatSpan(double totalSeconds)
        {
            int n=(int)Math.Clamp(totalSeconds,0,int.MaxValue);
            return n>=86400?$"{n/86400}d {n%86400/3600:00}:{n%3600/60:00}:{n%60:00}":
                n>=3600?$"{n/3600:00}:{n%3600/60:00}:{n%60:00}":$"{n/60:00}:{n%60:00}";
        }
        if(app.Config.ClockWidget)
        {
            var running=app.Events.Where(e=>!e.Scheduled && !e.Done && e.Start>now && !e.PausedSeconds.HasValue).MinBy(e=>e.Start);
            var paused=running==null?app.Events.FirstOrDefault(e=>!e.Scheduled && !e.Done && e.PausedSeconds.HasValue):null;
            if(running!=null)
            {
                seconds=true;
                Add("clock","\uE916",running.Title,FormatSpan(Math.Ceiling((running.Start-now).TotalSeconds)));
            }
            else if(paused!=null)
            {
                Add("clock","\uE916",paused.Title+"  ·  Paused",FormatSpan(Math.Ceiling(paused.PausedSeconds!.Value)));
            }
            else if(app.Stopwatch.IsRunning || app.Stopwatch.Elapsed>TimeSpan.Zero)
            {
                seconds=app.Stopwatch.IsRunning;
                Add("clock","\uE916",app.Stopwatch.IsRunning?"Stopwatch":"Stopwatch  ·  Paused",FormatSpan(Math.Floor(app.Stopwatch.Elapsed.TotalSeconds)));
            }
            else Add("clock","\uE916",now.ToString("dddd, MMM d"),now.ToString("t"));
        }
        if(app.Config.AgendaWidget)
        {
            var current=app.Events.FirstOrDefault(e=>e.Scheduled && !e.Done && e.Start<=now && e.Start.AddSeconds(Math.Max(60,e.LengthSeconds))>now);
            var next=current??app.Events.Where(e=>e.Scheduled && !e.Done && e.Start>=now).MinBy(e=>e.Start);
            string when="Calendar";
            if(current!=null) when="Now  ·  ends "+current.Start.AddSeconds(Math.Max(60,current.LengthSeconds)).ToLocalTime().ToString("t");
            else if(next!=null)
            {
                var local=next.Start.ToLocalTime();
                var today=now.ToLocalTime().Date;
                when=local.Date==today?"Today  ·  "+local.ToString("t"):
                    local.Date==today.AddDays(1)?"Tomorrow  ·  "+local.ToString("t"):
                    (local.Date-today).Days<7?"Up next  ·  "+local.ToString("ddd, t"):
                    "Up next  ·  "+local.ToString("ddd, MMM d · t");
            }
            Add("calendar","\uE787",when,next?.Title??"No upcoming events");
        }
        while(Widgets.Children.Count>count)Widgets.Children.RemoveAt(count);
        widgetTimer.Interval=TimeSpan.FromMilliseconds((seconds?1000:60000-now.Second*1000)-now.Millisecond+10);
        widgetTimer.Start();
    }
}
