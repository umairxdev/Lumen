using System.Globalization;

namespace Lumen;

internal sealed class EventEditor:ToolWindow
{
    readonly TextBox name,time,duration,location,link,details;
    readonly ComboBox repeat,reminder,zone;
    readonly Button date;
    readonly Appointment? existing;
    readonly int[] warnings;
    readonly CheckBox reminderOnly;
    DateTime day;
    internal Appointment? Result {get;private set;}
    public EventEditor(DateTime day,Appointment? appointment=null):base(appointment==null?"New event":appointment.Repeat=="None"?"Edit event":"Edit series",476)
    {
        existing=appointment;
        var id=appointment?.Zone??TimeZoneInfo.Local.Id;
        var tz=TimeZoneInfo.FindSystemTimeZoneById(id);
        var basis=appointment?.Origin??appointment?.Start;
        DateTime local=basis.HasValue?TimeZoneInfo.ConvertTime(basis.Value,tz).DateTime:
            day.Date==DateTime.Today?DateTime.Today.AddMinutes(Math.Ceiling((DateTime.Now.TimeOfDay.TotalMinutes+10)/15)*15):day.Date.AddHours(9);
        this.day=local.Date;
        var title=new DockPanel{Margin=new(1,0,0,14)};
        reminderOnly=Studio.Switch(appointment?.Type=="remind",_=>Options());
        Studio.Describe(reminderOnly,"Reminder only");
        var label=Studio.Text("Reminder only",12,"Muted");label.Margin=new(12,0,10,0);
        Studio.Dock(title,reminderOnly,Dock.Right);Studio.Dock(title,label,Dock.Right);
        name=Studio.Describe(new TextBox{Text=appointment?.Title??"",MaxLength=512,FontSize=16,FontWeight=FontWeights.SemiBold,Padding=new(8,5,8,5)},"Title");
        var stack=new Grid();
        var placeholder=Studio.Text("Title",16,"Muted");placeholder.IsHitTestVisible=false;placeholder.Margin=new(12,0,0,0);
        void Prompt()=>placeholder.Visibility=name.Text==""?Visibility.Visible:Visibility.Collapsed;
        name.TextChanged+=(_,_)=>Prompt();Prompt();
        stack.Children.Add(name);stack.Children.Add(placeholder);title.Children.Add(stack);Add(title);
        var calendar=Studio.Group(Form);
        date=Studio.Small(this.day.ToString("ddd, d MMM yyyy"),ChooseDate);
        Studio.Row(calendar,"Date",date,"","\uE787");
        var times=new StackPanel{Orientation=Orientation.Horizontal};
        time=Box(local.ToString("HH:mm",CultureInfo.InvariantCulture),76,5);
        duration=Box((appointment?.Duration??30).ToString(),57,5);
        Studio.Describe(time,"Start time in 24-hour format");Studio.Describe(duration,"Duration in minutes");
        var forText=Studio.Text("for",12.5,"Muted");forText.Margin=new(9,0,9,0);
        times.Children.Add(time);times.Children.Add(forText);times.Children.Add(duration);times.Children.Add(Studio.Text("  min",12.5,"Muted"));
        Studio.Row(calendar,"Start",times,"","\uE823");
        zone=Studio.Options([tz.Id],tz.Id,_=>{},231);
        zone.MaxDropDownHeight=238;
        Studio.Row(calendar,"Time zone",zone,"","\uE774");
        repeat=Studio.Options(["None","Daily","Weekly","Monthly"],appointment?.Repeat??"None",_=>{},158);
        Studio.Row(calendar,"Repeat",repeat,"","\uE8EE");
        int early=appointment?.Early??0;
        warnings=new[]{0,5,10,15,30,60,120,1440,early}.Distinct().OrderBy(x=>x).ToArray();
        static string Lead(int m)=>m switch{0=>"At start",60=>"1 hour before",120=>"2 hours before",1440=>"1 day before",_=>m+" min before"};
        reminder=Studio.Options(warnings.Select(Lead).ToArray(),Lead(early),_=>{},158);
        Studio.Row(calendar,"Notify me",reminder,"","\uEA8F");
        var fields=Studio.Group(Form,"Details");
        location=Box(appointment?.Location??"",259,512);
        link=Box(appointment?.Link??"",259,2048);
        Studio.Row(fields,"Location",location,"","\uE707");
        Studio.Row(fields,"Meeting link",link,"","\uE71B");
        details=Box(appointment?.Details??"",259,64000);
        details.AcceptsReturn=true;details.TextWrapping=TextWrapping.Wrap;details.MinLines=2;details.MaxLines=4;
        details.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;details.Margin=new(0,8,0,8);
        Studio.Row(fields,"Notes",details,"","\uE70B");
        var save=Button(appointment==null?"Create":"Save changes",Save);save.IsDefault=true;
        Bar(Button("Cancel",Close),save);Finish();
        Options();
        Loaded+=async (_,_)=>{
            name.Focus();name.SelectAll();
            try
            {
                var zones=await Task.Run(()=>TimeZoneInfo.GetSystemTimeZones().Select(z=>z.Id).Append(tz.Id).Distinct().ToArray(),Stop.Token);
                if(Stop.IsCancellationRequested)return;
                zone.ItemsSource=zones;zone.SelectedItem=tz.Id;
            }
            catch(OperationCanceledException){}
            catch(Exception){Feedback.Text="Other time zones could not be loaded.";}
        };
    }
    static TextBox Box(string text,double width,int length)=>new(){Text=text,Width=width,MaxLength=length,Padding=new(8,4,8,4),FontSize=13,MinHeight=29};
    void Options()
    {
        duration.IsEnabled=reminderOnly.IsChecked!=true;
        duration.Opacity=duration.IsEnabled?1:.5;
        Feedback.Text=existing?.Repeat is "Daily" or "Weekly" or "Monthly"?"Changes apply to the entire series.":"Reminders appear while "+Brand.Name+" is running.";
    }
    void ChooseDate()
    {
        var chooser=new DayDialog(day){Owner=this};
        if(chooser.ShowDialog()==true){day=chooser.Date;date.Content=day.ToString("ddd, d MMM yyyy");}
    }
    internal Appointment Read()
    {
        if(string.IsNullOrWhiteSpace(name.Text))throw new FormatException("Add a title.");
        if(!TimeOnly.TryParseExact(time.Text.Trim(),["H:mm","HH:mm"],CultureInfo.InvariantCulture,DateTimeStyles.None,out var hour))
            throw new FormatException("Use a 24-hour start time, such as 09:30 or 14:00.");
        if(!int.TryParse(duration.Text,out int minutes) || minutes is <1 or >10080)throw new FormatException("Duration must be between 1 minute and 7 days.");
        if(link.Text.Trim()!="" && !Agenda.WebAddress(link.Text.Trim()))throw new FormatException("Enter an HTTP or HTTPS meeting link.");
        var local=DateTime.SpecifyKind(day.Date+hour.ToTimeSpan(),DateTimeKind.Unspecified);
        var selected=TimeZoneInfo.FindSystemTimeZoneById((string)zone.SelectedItem);
        if(selected.IsInvalidTime(local) || selected.IsAmbiguousTime(local))throw new FormatException("This time falls in a daylight saving transition. Choose another time.");
        var start=new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local,selected));
        return new Appointment(existing?.Id??Guid.NewGuid().ToString("N"),name.Text.Trim(),start,selected.Id,(string)repeat.SelectedItem,
            warnings[reminder.SelectedIndex],reminderOnly.IsChecked==true?"remind":"Event")
        {
            Location=location.Text.Trim(),Details=details.Text.Trim(),Link=link.Text.Trim(),Duration=minutes
        };
    }
    void Save()
    {
        var item=Read();
        var now=DateTimeOffset.Now;
        if(item.Start<now && item.Repeat=="None" && MessageBox.Show(this,"This event is in the past. Save it without a notification?",Title,
            MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        if(item.Start<=now)item=item.Advance(now);
        Result=item;DialogResult=true;
    }
}
