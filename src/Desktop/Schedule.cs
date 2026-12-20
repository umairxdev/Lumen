using System.Diagnostics;
using System.Globalization;
using System.Windows.Threading;

namespace Lumen;

public partial class App
{
    internal Appointment[] Events=[];
    internal event Action? AgendaChanged;
    internal readonly Stopwatch Stopwatch = new();
    Timer? alarm;
    FocusGuard? guard;
    internal string Distractions {get;private set;}="";
    internal void SaveDistractions(string value)
    {
        Distractions=value;
        Config=Config with { Distractions=value };
        Save();
    }
    internal bool Guarded=>guard!=null && !string.IsNullOrWhiteSpace(Distractions);
    internal List<TimeSpan> Laps {get;}=[];
    internal Appointment? ActiveFocus=>Events.FirstOrDefault(e=>!e.Done && e.Type is "focus" or "pomodoro");
    ClockWindow? clock;
    internal void EditAgenda(IEnumerable<Appointment> items)
    {
        Events=items.OrderBy(x=>x.Start).ToArray();
        var snapshot=Events;
        writes=writes.ContinueWith(_=>
        {
            try { Disk.Save(Path.Combine(Root,"calendar.json"),snapshot); }
            catch(Exception) { Dispatcher.InvokeAsync(()=>Notify("Calendar save failed.")); }
        },TaskScheduler.Default);
        Schedule();
        AgendaChanged?.Invoke();
    }
    internal void Schedule()
    {
        alarm?.Dispose();
        if (Exiting) return;
        var due=Events.Where(x=>!x.Done && !x.PausedSeconds.HasValue).MinBy(x=>x.Due);
        if (due!=null)
        {
            var ms=Math.Clamp((due.Due-DateTimeOffset.Now).TotalMilliseconds,10,int.MaxValue);
            alarm=new Timer(_=>Dispatcher.InvokeAsync(Deliver),null,(int)ms,Timeout.Infinite);
        }
        if(!Events.Any(e=>!e.Done && e.PausedSeconds==null && e.Type is "focus" or "pomodoro"))
        { guard?.Dispose(); guard=null; }
    }
    internal void Deliver()
    {
        if(Exiting)return;
        var now=DateTimeOffset.Now;
        var due=Events.Where(x=>!x.Done && x.Due<=now).ToArray();
        if(due.Length==0) {Schedule();return;}
        var next=Events.ToList();
        foreach(var item in due)
        {
            try { next[next.IndexOf(item)]=item.Advance(now); }
            catch(Exception) { next[next.IndexOf(item)]=item with { Done=true }; }
        }
        EditAgenda(next.Where(x=>!x.Done || x.Scheduled));
        Notify(string.Join(" · ",due.Take(4).Select(x=>x.Title)) + (due.Length>4?" …":""));
        System.Media.SystemSounds.Asterisk.Play();
    }
    internal void AddTimer(Appointment appointment,string distractions="")
    {
        if(appointment.Type is "focus" or "pomodoro")
        {
            var next=appointment.PausedSeconds==null && !string.IsNullOrWhiteSpace(distractions)?new FocusGuard(distractions,name=>
            {
                if(Exiting)return;
                ShowClock(appointment.Type,appointment.Id);
                clock?.Redirect(name);
            }):null;
            guard?.Dispose();guard=next;Distractions=distractions;
            EditAgenda(Events.Where(x=>x.Type is not ("focus" or "pomodoro")).Append(appointment));
        }
        else EditAgenda(Events.Where(e=>e.Id!=appointment.Id).Append(appointment));
    }
    internal void EndFocus()=>EditAgenda(Events.Where(x=>x.Type is not ("focus" or "pomodoro")));
    internal void ShowClock(string? mode=null,string? id=null)
    {
        if(clock==null)
        {
            clock=new ClockWindow();
            clock.Closed+=(_,_)=>clock=null;
            clock.Show();
        }
        if(mode!=null)clock.SelectMode(mode,id);
        clock.WindowState=WindowState.Normal;
        clock.Activate();
    }
}

