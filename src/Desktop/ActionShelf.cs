using System.Windows.Automation;
using System.Windows.Controls.Primitives;

namespace Lumen;

internal record ShelfAction(string Label,string Icon,string Keys,Action Invoke,string Group="",bool Destructive=false);

/// <summary>One searchable panel for secondary actions. It stays inside its owning window.</summary>
internal sealed class ActionShelf
{
    static readonly Brush Backdrop=Freeze(new SolidColorBrush(Color.FromArgb(30,0,0,0)));
    static T Freeze<T>(T value) where T:Freezable { if(value.CanFreeze)value.Freeze(); return value; }
    readonly Grid layer=new(){ Background=Backdrop, Visibility=Visibility.Collapsed };
    readonly Grid host;
    readonly Border panel;
    readonly TextBox filter;
    readonly ListBox list;
    readonly TextBlock empty;
    readonly Window owner;
    ShelfAction[] items=[];
    IInputElement? last;
    public event Action? Dismissed;
    public bool Choosing {get; private set;}
    internal string FilterText {get=>filter.Text;set=>filter.Text=value;}
    internal static bool Shortcut(string keys,Key key,ModifierKeys mods)
    {
        if(mods==ModifierKeys.None && (key<Key.F1 || key>Key.F24))return false;
        if((mods&ModifierKeys.Windows)!=0)return false;
        string symbol=key switch
        {
            Key.OemComma=>",",Key.OemPeriod=>".",Key.OemOpenBrackets=>"[",Key.OemCloseBrackets=>"]",Key.Delete=>"Del",Key.Return=>"Enter",
            >=Key.D0 and <=Key.D9=>(key-Key.D0).ToString(),
            _=>key.ToString()
        };
        string chord=(mods.HasFlag(ModifierKeys.Control)?"Ctrl":"")+(mods.HasFlag(ModifierKeys.Shift)?"Shift":"")+
            (mods.HasFlag(ModifierKeys.Alt)?"Alt":"")+symbol;
        return keys.Replace(" ","").Replace("+","").Equals(chord,StringComparison.OrdinalIgnoreCase);
    }
    public int ItemCount=>list.Items.Count;
    public bool Opened=>layer.Visibility==Visibility.Visible;
    public ActionShelf(Window owner,Grid root)
    {
        this.owner=owner;
        host=root;
        var body=new DockPanel();
        panel=new Border{HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Width=303,
            Margin=new(12,12,12,42),CornerRadius=new(13),BorderThickness=new(1),Padding=new(6),Child=body,MaxHeight=382};
        panel.SetResourceReference(Border.BackgroundProperty,"Panel");
        panel.SetResourceReference(Border.BorderBrushProperty,"GlassEdge");
        var search=Studio.Search(out filter,"Search actions",13,false);
        Studio.Dock(body,search,Dock.Top);
        var line=new Border{Height=1,Margin=new(5,2,5,4)};
        line.SetResourceReference(Border.BackgroundProperty,"GlassRule");Studio.Dock(body,line,Dock.Top);
        list=Studio.Describe(new ListBox{Style=(Style)Application.Current.FindResource("QuietList"),IsTabStop=false},"Actions");
        empty=Studio.Text("No matching actions",13,"Muted");empty.Margin=new(10,8,10,14);
        var region=new Grid();region.Children.Add(list);region.Children.Add(empty);body.Children.Add(region);
        filter.TextChanged+=(_,_)=>Filter();
        layer.Children.Add(panel);Panel.SetZIndex(layer,100);
        root.Children.Add(layer);
        layer.MouseLeftButtonDown+=(_,e)=>{if(!panel.IsMouseOver){e.Handled=true;Hide();}};
        owner.PreviewKeyDown+=(_,e)=>
        {
            if(!Opened || e.Handled)return;
            Key key=e.Key==Key.System?e.SystemKey:e.Key;
            var modifiers=Keyboard.Modifiers;
            if(key==Key.ImeProcessed || filter.SelectionLength>0 && modifiers==ModifierKeys.Control && key is Key.C or Key.X or Key.V or Key.A)return;
            if(items.FirstOrDefault(a=>Shortcut(a.Keys,key,modifiers)) is ShelfAction action)
            {
                e.Handled=true;
                if(!e.IsRepeat)Perform(action);
                return;
            }
            if(modifiers!=ModifierKeys.None && key is not (Key.K or Key.Tab or Key.Escape))return;
            int step=e.Key switch{Key.Up=>-1,Key.Down=>1,Key.PageUp=>-5,Key.PageDown=>5,_=>0};
            if(step!=0)
            {
                if(list.Items.Count>0)
                {
                    list.SelectedIndex=Math.Clamp(list.SelectedIndex+step,0,list.Items.Count-1);
                    list.ScrollIntoView(list.SelectedItem);
                }
                e.Handled=true;
            }
            else if(e.Key==Key.Escape || e.Key==Key.K && Keyboard.Modifiers==ModifierKeys.Control){Hide();e.Handled=true;}
            else if(e.Key==Key.Enter){e.Handled=true;if(!e.IsRepeat && list.SelectedItem is ListBoxItem row)Pick(row);}
            else if(e.Key==Key.Tab){e.Handled=true;filter.Focus();}
        };
        owner.Deactivated+=(_,_)=>{if(Opened)Hide(false);};
    }
    public void Show(IEnumerable<ShelfAction> actions,string query="",bool top=false)
    {
        if(Opened){Hide();return;}
        last=Keyboard.FocusedElement;
        items=actions.ToArray();
        panel.VerticalAlignment=top?VerticalAlignment.Top:VerticalAlignment.Bottom;
        panel.Margin=top?new(8,45,10,9):new(8,9,10,42);
        double available=host.ActualHeight>0?host.ActualHeight:owner.ActualHeight;
        panel.MaxHeight=Math.Max(125,Math.Min(available-88,408));
        layer.Visibility=Visibility.Visible;
        if(filter.Text!=query)filter.Text=query;else Filter();
        filter.Focus();Keyboard.Focus(filter);filter.SelectAll();
    }
    public void Hide(bool restore=true)
    {
        if(!Opened)return;
        layer.Visibility=Visibility.Collapsed;
        items=[];
        list.Items.Clear();
        if(restore && last is UIElement { IsVisible:true } target)target.Focus();
        last=null;
        Dismissed?.Invoke();
    }
    void Pick(ListBoxItem row)=>Perform((ShelfAction)row.Tag);
    void Perform(ShelfAction action)
    {
        if(!Opened)return;
        Choosing=true;
        try{Hide();action.Invoke();}
        finally{Choosing=false;}
    }
    void Filter()
    {
        list.Items.Clear();
        string? group=null;
        foreach(var action in items.Where(a=>filter.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries)
            .All(word=>(a.Group+" "+a.Label+" "+a.Keys).Contains(word,StringComparison.OrdinalIgnoreCase))))
        {
            var content=new DockPanel();
            if(action.Keys!="")Studio.Dock(content,Studio.Text(action.Keys.Replace(" + "," "),11.5,"Muted"),Dock.Right);
            var icon=Studio.Symbol(action.Icon,14,action.Destructive?"Alert":"Muted");
            icon.Width=17;icon.Margin=new(0,0,10,0);Studio.Dock(content,icon,Dock.Left);
            var name=Studio.Text(action.Label,13,action.Destructive?"Alert":"Ink");name.Margin=new(0,0,8,0);content.Children.Add(name);
            var row=Studio.Describe(new ListBoxItem{Content=content,Tag=action,Cursor=Cursors.Hand,
                Margin=new(0,group!=null && group!=action.Group?6:0,0,0)},action.Label);
            AutomationProperties.SetAcceleratorKey(row,action.Keys);
            group=action.Group;
            row.PreviewMouseLeftButtonUp+=(_,e)=>{e.Handled=true;Pick(row);};
            list.Items.Add(row);
        }
        empty.Visibility=list.Items.Count>0?Visibility.Collapsed:Visibility.Visible;
        if(list.Items.Count>0){list.SelectedIndex=0;list.ScrollIntoView(list.SelectedItem);}
    }
}
