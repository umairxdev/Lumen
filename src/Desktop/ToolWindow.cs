using System.Windows.Automation;

namespace Lumen;

/// <summary>Keyboard reachable forms live outside the search surface.</summary>
public class ToolWindow : Window
{
    protected readonly App AppState = App.Current;
    protected readonly StackPanel Form = new() { Margin = new(22,4,22,12) };
    private protected readonly ActionShelf Shelf;
    private protected readonly StudioFrame Frame;
    readonly List<Button> secondary=[];
    readonly Button more;
    bool finished;
    protected readonly TextBlock Feedback = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0,8,0,4) };
    protected readonly CancellationTokenSource Stop = new();
    protected ToolWindow(string title,double width = 540)
    {
        Title = Brand.Name + " · " + title;
        Width = width+28;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root=new Grid();
        var body=new DockPanel();root.Children.Add(body);
        Frame=new StudioFrame(this,root);
        Shelf=new(this,root);
        var titleBar=new DockPanel {Height=53,Background=Brushes.Transparent,Margin=new(22,0,13,0)};
        Studio.Draggable(this,titleBar);
        Studio.Dock(titleBar,Studio.Icon("\uE711","Close",Close,11),Dock.Right);
        more=Studio.Icon("\uE712","Actions (Ctrl+K)",OpenActions);
        more.Visibility=Visibility.Collapsed;
        Studio.Dock(titleBar,more,Dock.Right);
        var heading=Studio.Text(title,16,"Ink",true);
        AutomationProperties.SetHeadingLevel(heading,AutomationHeadingLevel.Level1);
        titleBar.Children.Add(heading);
        KeyboardNavigation.SetTabNavigation(root,KeyboardNavigationMode.Cycle);
        Studio.Dock(body,titleBar,Dock.Top);
        body.Children.Add(new ScrollViewer { Content = Form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled });
        Feedback.FontSize=12;
        Feedback.SetResourceReference(TextBlock.ForegroundProperty,"Accent");
        AutomationProperties.SetLiveSetting(Feedback,AutomationLiveSetting.Polite);
        Loaded += (_,_) => { if(!finished)Finish(); };
        Closed += (_,_) => Stop.Cancel();
        PreviewKeyDown += (_,e) =>
        {
            if(e.Handled || Shelf.Opened || Keyboard.FocusedElement is ComboBox { IsDropDownOpen:true })return;
            if(e.Key==Key.K && Keyboard.Modifiers==ModifierKeys.Control && secondary.Count>0){e.Handled=true;OpenActions();}
            else if(e.Key==Key.Escape){e.Handled=true; Close();}
        };
    }
    void OpenActions()
    {
        Shelf.Show(secondary.Where(b=>b.IsEnabled && b.Visibility==Visibility.Visible).Select(b=>
            new ShelfAction(b.Content?.ToString()??"Action","\uE76C","",()=>b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent,b)))),top:true);
    }
    protected T Add<T>(T control,string? label = null) where T:FrameworkElement
    {
        if (label != null)
        {
            Text(label);
            AutomationProperties.SetName(control,label);
        }
        Form.Children.Add(control);
        return control;
    }
    protected TextBlock Text(string value)
    {
        var text = Add(new TextBlock { Text=value,Margin=new(0,8,0,5),TextWrapping=TextWrapping.Wrap,FontSize=13 });
        text.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
        return text;
    }
    protected ComboBox Choose(string label,string[] options,string? initial=null)
    {
        var combo=Add(new ComboBox {ItemsSource=options,Padding=new(8,6,8,6),MaxDropDownHeight=260},label);
        combo.SelectedIndex=Math.Max(0,Array.IndexOf(options,initial));
        return combo;
    }
    protected static string PickFile(Window owner,string filter)
    {
        var picker=new Microsoft.Win32.OpenFileDialog { Filter=filter,CheckFileExists=true };
        return picker.ShowDialog(owner)==true?picker.FileName:"";
    }
    protected TextBox Field(string label,string initial = "",int lines = 1) =>
        Add(new TextBox { Text = initial, Padding = new(6), AcceptsReturn=lines>1, MinLines=lines, MaxLines=lines,
            TextWrapping = lines>1?TextWrapping.Wrap:TextWrapping.NoWrap, VerticalScrollBarVisibility=lines>1?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled },label);
    protected CheckBox Toggle(string title,bool value)
    {
        var box = Add(new CheckBox { Content=title, IsChecked=value,Margin=new(0,7,0,3) });
        box.SetResourceReference(CheckBox.ForegroundProperty,"Ink");
        return box;
    }
    protected Button Button(string label,Action action) => Make(label,() => { action(); return Task.CompletedTask; });
    protected Button Make(string label,Func<Task> action)
    {
        var b = new Button { Content=label,Padding=new(12,5,12,5),Margin=new(0,0,7,6) };
        b.Click += async (_,_) =>
        {
            b.IsEnabled=false;
            Feedback.SetResourceReference(TextBlock.ForegroundProperty,"Accent");
            try
            {
                Feedback.Text="";
                var task=action();
                if(!task.IsCompleted)Feedback.Text="Working…";
                await task;
                if(Feedback.Text=="Working…")Feedback.Text="";
            }
            catch (OperationCanceledException) { Feedback.Text="Cancelled."; }
            catch (Exception e)
            {
                Feedback.SetResourceReference(TextBlock.ForegroundProperty,"Alert");
                Feedback.Text=e.Message;
            }
            finally { b.IsEnabled=true; }
        };
        return b;
    }
    protected void MoreActions(params Button[] buttons)
    {
        secondary.AddRange(buttons);
        if(secondary.Count>0)more.Visibility=Visibility.Visible;
    }
    protected void Bar(params Button[] buttons)
    {
        var wrap = Add(new WrapPanel { Margin = new(0,12,0,1),HorizontalAlignment=HorizontalAlignment.Right });
        var visible=buttons.Where((b,i)=>buttons.Length<=4 || b.IsDefault || i==0 || b.Content?.ToString() is "Use theme" or "Save and enable" or "Run workflow" or "Stop" or "Cancel" or "Close" or "Back").ToArray();
        MoreActions(buttons.Except(visible).ToArray());
        foreach(var b in visible.OrderBy(b=>b.IsDefault?2:b.Content?.ToString() is "Cancel" or "Back"?0:1))
        {
            b.Margin=new(7,0,0,4);b.FontSize=13;b.Padding=new(13,5,13,5);
            wrap.Children.Add(b);
        }
    }
    protected static string[] Lines(string input) => input.Split(['\n','\r'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
    protected void Finish()
    {
        if(finished)return;
        finished=true;
        Add(Feedback);
        if(Feedback.Text.Length==0)Feedback.Visibility=Visibility.Collapsed;
        var watcher=System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty,typeof(TextBlock));
        void Changed(object? sender,EventArgs args)
        {
            Feedback.Visibility=Feedback.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
            if(Feedback.Visibility==Visibility.Visible && IsLoaded)Feedback.BringIntoView();
        }
        watcher.AddValueChanged(Feedback,Changed);
        Closed+=(_,_)=>watcher.RemoveValueChanged(Feedback,Changed);
    }
    protected void SetupState(string glyph,string heading,string detail,string action,Action open)
    {
        var block=Add(new StackPanel{Margin=new(12,16,12,23)});
        block.Children.Add(Studio.Symbol(glyph,28,"Accent"));
        var title=Studio.Text(heading,16,"Ink",true);
        title.Margin=new(0,12,0,6);title.TextAlignment=TextAlignment.Center;
        block.Children.Add(title);
        var hint=Studio.Text(detail,13,"Muted");hint.TextAlignment=TextAlignment.Center;
        hint.TextWrapping=TextWrapping.Wrap;hint.MaxWidth=338;hint.LineHeight=19;
        block.Children.Add(hint);
        var button=Button(action,open);
        button.HorizontalAlignment=HorizontalAlignment.Center;button.IsDefault=true;
        button.Margin=new(0,17,0,0);
        block.Children.Add(button);
        Loaded+=(_,_)=>button.Focus();
        Finish();
    }
}

public sealed class CurrencyOptions : ToolWindow
{
    public CurrencyOptions() : base("Currency rates",490)
    {
        var status = Text("");
        void ShowRates()
        {
            string offlineNote=AppState.Config.Offline?"  ·  Strict offline mode is on (Settings → Privacy)":"";
            if(AppState.Config.Rates is Rates r)
            {
                string stale=(DateTimeOffset.Now-r.Date).TotalDays>3?" · stale":"";
                status.Text=$"{r.Source} · {r.Date:yyyy-MM-dd}{stale} · {r.Values.Count} currencies{offlineNote}";
            }
            else status.Text="No currency rates imported."+offlineNote;
        }
        ShowRates();
        void Set(Rates? rates)
        {
            AppState.Config = AppState.Config with { Rates=rates };
            AppState.Save();
            ShowRates();
        }
        Text("For manual rates, use a CSV with YYYY-MM-DD on line one and CODE,rate on each following line. Include a common base at 1.");
        Bar(Make("Import CSV",async () =>
        {
            var file = new Microsoft.Win32.OpenFileDialog { Filter="Rates|*.csv;*.txt" };
            if (file.ShowDialog(this) == true)
            {
                var rates = await Task.Run(() => new FileInfo(file.FileName).Length<=1048576 ? Rates.Read(File.ReadAllText(file.FileName)) : throw new FormatException("File too large."));
                if (!Stop.IsCancellationRequested) Set(rates);
            }
        }), Make("Refresh from ECB · Online",async () =>
        {
            var rates = await Rates.Refresh(AppState.Config.Offline,Stop.Token);
            if (!Stop.IsCancellationRequested) Set(rates);
        }),Button("Clear rates",()=>Set(null)));
        Finish();
    }
}
