namespace Lumen;
public partial class Palette
{
    async Task ScheduleGallery()
    {
        if(app.Root==Brand.Home || !Path.GetFileName(app.Root).StartsWith("gallery",StringComparison.OrdinalIgnoreCase))return;
        var original=app.Events;
        DateTimeOffset At(int delta,double hour)=>new(DateTime.Today.AddDays(delta).AddHours(hour));
        string zone=TimeZoneInfo.Local.Id;
        Appointment[] data=[
            new("standup","Team sync",At(0,9.5),zone,"Weekly",5){Duration=15,Location="Studio 2"},
            new("prototype","Prototype review",At(0,11),zone){Duration=45,Location="Design team",Link="https://example.org/meet"},
            new("lunch","Lunch with Iris",At(0,13),zone){Duration=60,Location="Market Street"},
            new("design","Prepare design notes",At(0,15.5),zone,Type:"remind"),
            new("share","Share workshop agenda",At(1,10),zone,Type:"remind"),
            new("demo","Product demo",At(2,11),zone,"Weekly"){Duration=45,Location="Meeting room 1"},
            new("coffee","Coffee with Ben",At(3,10),zone)
        ];
        var calendar=new ScheduleWindow{Owner=this};
        try
        {
            var timer=new ClockWindow{Owner=this};
            try
            {
                timer.Show();await timer.VerifyGallery(app.Root);
            }
            finally{timer.Close();}
            app.Events=data;
            calendar.Show();await calendar.VerifyGallery(app.Root);
            var editor=new EventEditor(DateTime.Today,app.Events[1]){Owner=calendar};
            try
            {
                editor.Show();await DrawSurface(editor,"Calendar-Edit",app.Root);
                var item=editor.Read();
                if(item.Title!=app.Events[1].Title || item.Start!=app.Events[1].Start || item.Link!=app.Events[1].Link)throw new Exception("Calendar editor values changed on load.");
            }
            finally{editor.Close();}
        }
        finally{calendar.Close();app.Events=original;}
    }
}
public sealed partial class ScheduleWindow
{
    internal async Task VerifyGallery(string root)
    {
        async Task Ready()
        {
            for(int i=0;i<100 && loading;i++)await Task.Delay(25);
            if(loading || Current==null)throw new Exception("Calendar agenda unavailable.");
        }
        await Ready();
        if(Current?.Id!="standup" || results.Items.Count<7)throw new Exception("Calendar initial sort.");
        await Palette.DrawSurface(this,"Calendar",root);
        search.Text="studio";search.Text="prototype";
        await Ready();
        if(Current?.Id!="prototype" || results.Items.Count!=1)throw new Exception("Calendar filtering.");
        month.Choose(DateTime.Today.AddDays(1));
        await Ready();
        if(Current?.Id!="share")throw new Exception("Calendar next day.");
        month.Choose(DateTime.Today);await Ready();
        Commands();
        if(!shelf.Opened || shelf.ItemCount<6)throw new Exception("Calendar actions.");
        shelf.Hide();
        await File.WriteAllLinesAsync(Path.Combine(root,"calendar-checks.txt"),["PASS ordered agenda","PASS calendar search","PASS day navigation","PASS calendar actions"]);
    }
}

public sealed partial class ClockWindow
{
    internal async Task VerifyGallery(string root)
    {
        SelectMode("pomodoro");
        if(Draft()?.LengthSeconds!=1500 || value.Text!="25:00")throw new Exception("Pomodoro default");
        await Palette.DrawSurface(this,"Focus",root);
        SelectMode("timer");duration.Text="7m";Act();
        if(Item?.LengthSeconds!=420)throw new Exception("Timer start");
        Act();
        if(Item?.PausedSeconds is not >0 || Item.Due!=DateTimeOffset.MaxValue)throw new Exception("Pause timer");
        Compact();await Palette.DrawSurface(this,"Timer-Compact",root);
        Act();
        if(Item==null || Item.PausedSeconds!=null)throw new Exception("Timer resume");
        Stop();
        if(Item!=null)throw new Exception("Timer stop");
        Compact();
        SelectMode("watch");Act();Lap();Act();
        if(app.Laps.Count!=1 || app.Stopwatch.IsRunning)throw new Exception("Stopwatch lap");
        Stop();if(app.Laps.Count!=0 || app.Stopwatch.ElapsedTicks!=0)throw new Exception("Reset watch");
        await File.WriteAllLinesAsync(Path.Combine(root,"timer-checks.txt"),["PASS pomodoro duration","PASS timer start, pause, resume and stop","PASS stopwatch lap and reset"]);
    }
}
