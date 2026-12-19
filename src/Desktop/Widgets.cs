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
        if(app.Config.ClockWidget)
        {
            var active=app.Events.Where(e=>!e.Scheduled && !e.Done && e.Start>now && !e.PausedSeconds.HasValue).MinBy(e=>e.Start);
            seconds=active!=null;
            Add("clock","\uE916",active?.Title??now.ToString("dddd, MMM d"),
                active==null?now.ToString("t"):(active.Start-now).ToString(active.Start-now>=TimeSpan.FromDays(1)?@"d\d\ hh\:mm\:ss":@"hh\:mm\:ss"));
        }
        if(app.Config.AgendaWidget)
        {
            var next=app.Events.Where(e=>e.Scheduled && !e.Done && e.Start>=now).MinBy(e=>e.Start);
            Add("calendar","\uE787",next==null?"Calendar":"Up next  ·  "+next.Start.ToLocalTime().ToString("ddd")+", "+next.Start.ToLocalTime().ToString("t"),
                next?.Title??"No upcoming events");
        }
        while(Widgets.Children.Count>count)Widgets.Children.RemoveAt(count);
        widgetTimer.Interval=TimeSpan.FromMilliseconds((seconds?1000:60000-now.Second*1000)-now.Millisecond+10);
        widgetTimer.Start();
    }
}
