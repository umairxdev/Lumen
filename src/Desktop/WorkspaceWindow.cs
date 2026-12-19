using System.Windows.Automation;
using System.Windows.Controls.Primitives;

namespace Lumen;

// A consistent keyboard surface for tools with a working area, one primary
// action, and secondary actions that depend on the current selection.
public abstract class WorkspaceWindow:Window
{
    private protected readonly App AppState=App.Current;
    private protected readonly DockPanel Header=new(){Height=55,Margin=new(11,0,15,0),Background=Brushes.Transparent};
    private protected readonly Grid Work=new();
    private protected readonly ActionShelf Shelf;
    private protected readonly CancellationTokenSource Stop=new();
    private protected readonly TextBlock Status;
    private protected bool Busy {get;private set;}
    readonly Button main;
    readonly TextBlock primaryTitle,primaryHint;
    readonly DockPanel content=new();
    readonly string initial;
    Action? primary;
    bool committing;

    private protected WorkspaceWindow(string title,double width,double height)
    {
        Title=Brand.Name+" · "+title;
        Width=width+28;Height=height+28;MinWidth=532;MinHeight=360;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        ShowInTaskbar=false;
        var surface=new Grid();surface.Children.Add(content);
        _=new StudioFrame(this,surface,true);
        Shelf=new(this,surface);
        Studio.Draggable(this,Header);
        Studio.Dock(Header,Studio.Icon("\uE72B","Back (Esc)",Close,15),Dock.Left);
        Studio.Dock(content,Edge(Header,false),Dock.Top);
        var footer=new DockPanel{Margin=new(17,0,12,0),MinHeight=38};
        var (more,_,_)=ActionButton("Actions","Ctrl  K",()=>OpenActions());
        Studio.Dock(footer,more,Dock.Right);
        var separator=new Border{Width=1,Height=15,Margin=new(4,0,4,0)};
        separator.SetResourceReference(Border.BackgroundProperty,"Rule");
        Studio.Dock(footer,separator,Dock.Right);
        (main,primaryTitle,primaryHint)=ActionButton("","",()=>RunPrimary());
        main.Visibility=Visibility.Collapsed;
        Studio.Dock(footer,main,Dock.Right);
        initial=title;
        Status=Studio.Text(initial,12,"Muted");
        Status.Margin=new(0,0,7,0);
        AutomationProperties.SetLiveSetting(Status,AutomationLiveSetting.Polite);
        footer.Children.Add(Status);
        Studio.Dock(content,Edge(footer,true),Dock.Bottom);
        content.Children.Add(Work);
        PreviewKeyDown+=Keys;
        Closing+=(_,e)=>{if(committing && DialogResult!=true && !AppState.Exiting){e.Cancel=true;Notice("Finishing changes…");}};
        Closed+=(_,_)=>Stop.Cancel();
    }
    static Border Edge(UIElement child,bool top)
    {
        var border=new Border{BorderThickness=new(0,top?1:0,0,top?0:1),Child=child};
        border.SetResourceReference(Border.BorderBrushProperty,"GlassRule");
        return border;
    }
    static (Button,TextBlock,TextBlock) ActionButton(string name,string keys,Action click)
    {
        var flow=new StackPanel{Orientation=Orientation.Horizontal};
        var text=Studio.Text(name,12,"Ink");var label=Studio.Text(keys,11,"Muted");
        var cap=new Border{Child=label,Margin=new(7,0,0,0),Padding=new(5,1,5,2),CornerRadius=new(4)};
        cap.SetResourceReference(Border.BackgroundProperty,"Key");
        flow.Children.Add(text);flow.Children.Add(cap);
        var button=Studio.Describe(new Button{Content=flow,Padding=new(7,4,7,4),VerticalAlignment=VerticalAlignment.Center,
            Style=(Style)Application.Current.FindResource("QuietButton")},name+" "+keys);
        button.Click+=(_,_)=>click();
        return (button,text,label);
    }
    private protected void Primary(string label,Action? action,string shortcut="Enter")
    {
        primary=action;primaryTitle.Text=label;primaryHint.Text=shortcut;
        main.Visibility=action!=null?Visibility.Visible:Visibility.Collapsed;
        Studio.Describe(main,label+" "+shortcut);
    }
    private protected void RunPrimary()
    {
        if(!Busy && !Shelf.Opened)primary?.Invoke();
    }
    private protected void Notice(string? message=null,bool error=false)
    {
        Status.Text=message??initial;
        Status.ToolTip=Status.Text;
        Status.SetResourceReference(TextBlock.ForegroundProperty,error?"Alert":"Muted");
    }
    private protected abstract IEnumerable<ShelfAction> Actions();
    private protected void OpenActions()
    {
        if(!Busy)Shelf.Show(Actions());
    }
    private protected void ActionShortcuts(object sender,KeyEventArgs e)
    {
        if(e.Handled || Busy || Shelf.Opened || e.Key==Key.ImeProcessed || Keyboard.FocusedElement is ComboBox{IsDropDownOpen:true})return;
        var key=e.Key==Key.System?e.SystemKey:e.Key;
        var modifiers=Keyboard.Modifiers;
        if(modifiers==ModifierKeys.None && (key<Key.F1 || key>Key.F24))return;
        var match=Actions().FirstOrDefault(a=>ActionShelf.Shortcut(a.Keys,key,modifiers));
        if(match==null)return;
        e.Handled=true;
        if(!e.IsRepeat)match.Invoke();
    }
    private protected virtual bool Escape()=>false;
    void Keys(object sender,KeyEventArgs e)
    {
        if(e.Handled || e.Key==Key.ImeProcessed || Shelf.Opened || Keyboard.FocusedElement is ComboBox{IsDropDownOpen:true})return;
        if(e.Key==Key.Escape)
        {
            e.Handled=true;
            if(!Escape())Close();
        }
        if(e.Key==Key.K && Keyboard.Modifiers==ModifierKeys.Control)
        {
            e.Handled=true;OpenActions();
        }
    }
    private protected async void Perform(Func<CancellationToken,Task> work,bool write=false,string? label=null)
    {
        if(Busy)return;
        Busy=true;committing=write;
        try
        {
            if(label!=null)Notice(label);
            await work(Stop.Token);
        }
        catch(OperationCanceledException){if(!Stop.IsCancellationRequested)Notice("Cancelled.");}
        catch(Exception e){if(!Stop.IsCancellationRequested)Notice(e.Message,true);}
        finally{Busy=false;committing=false;}
    }
    private protected bool ShowChild(Window next)
    {
        next.Owner=this;
        return next.ShowDialog()==true;
    }
    private protected static TextBlock Paragraph(string content,double size=12,string color="Muted")
    {
        var text=Studio.Text(content,size,color);
        text.TextWrapping=TextWrapping.Wrap;
        text.TextTrimming=TextTrimming.None;
        text.LineHeight=size+5;
        return text;
    }
}
