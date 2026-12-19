using System.Globalization;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;

namespace Lumen;

internal sealed class MonthPicker:StackPanel
{
    readonly TextBlock heading;
    readonly UniformGrid days=new(){Columns=7,Rows=6};
    HashSet<DateTime> busy=[];
    readonly Button[] cells=new Button[42];
    readonly Border[] circles=new Border[42],marks=new Border[42];
    readonly TextBlock[] labels=new TextBlock[42];
    readonly DayOfWeek first=CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
    public DateTime Date {get;private set;}
    public event Action? Selected;
    public DateTime First
    {
        get
        {
            var one=new DateTime(Date.Year,Date.Month,1);
            return one.AddDays(-(((int)one.DayOfWeek-(int)first+7)%7));
        }
    }
    public MonthPicker(DateTime date)
    {
        Date=date.Date;
        var bar=new DockPanel{Height=48};
        Studio.Dock(bar,Studio.Icon("\uE76C","Next month",()=>MoveMonth(1),10),Dock.Right);
        Studio.Dock(bar,Studio.Icon("\uE76B","Previous month",()=>MoveMonth(-1),10),Dock.Right);
        heading=Studio.Text("",16,"Ink",true);heading.Margin=new(6,0,0,0);bar.Children.Add(heading);Children.Add(bar);
        var weekdays=new UniformGrid{Columns=7,Rows=1,Height=28};
        for(int i=0;i<7;i++)
        {
            var label=Studio.Text(CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedDayNames[((int)first+i)%7],11,"Muted",true);
            label.HorizontalAlignment=HorizontalAlignment.Center;
            weekdays.Children.Add(label);
        }
        Children.Add(weekdays);
        Children.Add(days);
        for(int i=0;i<cells.Length;i++)
        {
            var grid=new Grid();
            labels[i]=Studio.Text("",13);
            labels[i].HorizontalAlignment=HorizontalAlignment.Center;
            circles[i]=new Border{CornerRadius=new(13),Width=26,Height=26,BorderThickness=new(1),Child=labels[i],VerticalAlignment=VerticalAlignment.Top};
            marks[i]=new Border{CornerRadius=new(2),Height=4,Width=4,VerticalAlignment=VerticalAlignment.Bottom};
            marks[i].SetResourceReference(Border.BackgroundProperty,"Accent");
            grid.Children.Add(circles[i]);grid.Children.Add(marks[i]);
            grid.Height=31;
            cells[i]=new Button{Content=grid,Style=(Style)Application.Current.FindResource("QuietButton"),Padding=new(0),Height=36};
            int index=i;
            cells[i].Click+=(_,_)=>Choose(First.AddDays(index),true);
            cells[i].PreviewKeyDown+=(_,e)=>{
                int step=e.Key switch{Key.Left=>-1,Key.Right=>1,Key.Up=>-7,Key.Down=>7,_=>0};
                if(step!=0){e.Handled=true;Choose(Date.AddDays(step),true);}
                if(e.Key==Key.PageUp || e.Key==Key.PageDown){e.Handled=true;MoveMonth(e.Key==Key.PageUp?-1:1,true);}
                if(e.Key==Key.Home){e.Handled=true;Choose(DateTime.Today,true);}
            };
            days.Children.Add(cells[i]);
        }
        Paint();
    }
    public void Mark(HashSet<DateTime> dates){busy=dates;Paint();}
    void MoveMonth(int offset,bool focus=false)
    {
        if(Date.Year is 2 or 9998 && (offset<0 && Date.Month==1 || offset>0 && Date.Month==12))return;
        Choose(Date.AddMonths(offset),focus);
    }
    public void Choose(DateTime day,bool focus=false)
    {
        if(day.Year is <2 or >9998)return;
        Date=day.Date;Paint();
        if(focus)cells[(Date-First).Days].Focus();
        Selected?.Invoke();
    }
    void Paint()
    {
        heading.Text=Date.ToString("MMMM yyyy");
        DateTime start=First;
        for(int i=0;i<42;i++)
        {
            DateTime day=start.AddDays(i);
            bool selected=Date==day,today=day==DateTime.Today,marked=busy.Contains(day);
            labels[i].Text=day.Day.ToString();
            labels[i].SetResourceReference(TextBlock.ForegroundProperty,selected?"OnAccent":today?"Accent":day.Month==Date.Month?"Ink":"Muted");
            labels[i].FontWeight=selected || today?FontWeights.SemiBold:FontWeights.Normal;
            cells[i].IsTabStop=selected;
            cells[i].Opacity=day.Month!=Date.Month && !SystemParameters.HighContrast?.48:1;
            AutomationProperties.SetItemStatus(cells[i],selected?"Selected":"");
            Studio.Describe(cells[i],day.ToString("D")+(marked?", has events":""));
            if(selected)circles[i].SetResourceReference(Border.BackgroundProperty,"Accent");
            else circles[i].Background=Brushes.Transparent;
            if(today)circles[i].SetResourceReference(Border.BorderBrushProperty,"Accent");
            else circles[i].BorderBrush=Brushes.Transparent;
            marks[i].Visibility=marked?Visibility.Visible:Visibility.Collapsed;
        }
    }
}

internal sealed class DayDialog:ToolWindow
{
    internal DateTime Date=>picker.Date;
    readonly MonthPicker picker;
    public DayDialog(DateTime day):base("Choose a date",320)
    {
        picker=Add(new MonthPicker(day));
        var select=Button("Choose date",()=>DialogResult=true);select.IsDefault=true;
        Bar(Button("Today",()=>picker.Choose(DateTime.Today,true)),select);
        Loaded+=(_,_)=>picker.Choose(day,true);
    }
}
