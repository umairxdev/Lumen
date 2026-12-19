namespace Lumen;

public partial class BindingEditor : Window
{
    readonly Entry entry;
    readonly TextBox alias=Studio.Describe(new TextBox{Width=211,Height=33,VerticalContentAlignment=VerticalAlignment.Center,
        Padding=new(8,5,8,5),MaxLength=64},"Search alias");
    readonly ShortcutField shortcut;
    internal ShortcutField Shortcut=>shortcut;
    internal string Problem=>Error.Text;
    internal string Alias {get=>alias.Text;set=>alias.Text=value;}
    public BindingEditor(Entry target)
    {
        InitializeComponent();
        Content=null;
        _=new StudioFrame(this,Body);
        Studio.Draggable(this,Header);
        entry=target;
        Title=entry.Title+" · Alias and shortcut";
        NameLabel.Text=entry.Title;
        Detail.Text=entry.Type switch
        {
            Kind.App when entry.Source=="package"=>"Windows application",
            Kind.App or Kind.File or Kind.Folder=>entry.Target,
            Kind.Symbol=>"Symbol",Kind.Link=>"Quicklink",Kind.Snippet=>"Snippet",_=>"Launcher command"
        };
        NameLabel.ToolTip=NameLabel.Text;Detail.ToolTip=Detail.Text;
        var binding=App.Current.Config.For(entry);
        alias.Text=binding.Alias;
        shortcut=new(binding.Shortcut);
        var group=Studio.Group(Fields);
        Studio.Row(group,"Search alias",alias,"","\uE721");
        Studio.Row(group,"Global shortcut",shortcut,"","\uE765");
        Help.Text=ShortcutDialog.Help(App.Current.Config.Hyper)+" Clear to remove.";
        alias.TextChanged+=(_,_)=>Check();
        shortcut.Changed+=()=>Check();
        Loaded+=(_,_)=>{alias.Focus();alias.SelectAll();Check();};
    }
    void Warn(string text)
    {
        Error.Text=text;
        Error.Visibility=text==""?Visibility.Collapsed:Visibility.Visible;
        Apply.IsEnabled=text=="";
    }
    bool Check()
    {
        var app=App.Current;
        Warn(BindingRules.Conflict(app.Config,entry.Id,alias.Text.Trim(),shortcut.Value,app.BindingTitle,app.Shortcut));
        return Apply.IsEnabled;
    }
    void Save(object sender,RoutedEventArgs e)
    {
        if(!Check())return;
        var app=App.Current;
        var original=app.Config;
        var old=original.For(entry);
        var updated=old with {Alias=alias.Text.Trim(),Shortcut=shortcut.Value};
        app.Config=original.Update(entry,updated);
        if(old.Shortcut!=updated.Shortcut && !app.Register(entry.Id))
        {
            app.Config=original;
            app.Register();
            Warn("Windows couldn’t register that shortcut. Try a different combination.");
            return;
        }
        app.Save();
        DialogResult=true;
    }
}
