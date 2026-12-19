namespace Lumen;

// One input editor for both local scripts and workflows.
internal sealed class CommandInputs
{
    readonly Window owner;
    readonly StackPanel group;
    readonly List<Argument> fields;
    public Argument[] Values=>fields.ToArray();
    public event Action? Changed;
    public CommandInputs(Window owner,Panel form,IEnumerable<Argument> initial,string title,string help)
    {
        this.owner=owner;
        fields=initial.ToList();
        group=Studio.Group(form,title,help);
        Refresh();
    }
    void Refresh()
    {
        group.Children.Clear();
        for(int i=0;i<fields.Count;i++)
        {
            int j=i;
            var field=fields[i];
            Studio.Link(group,field.Label,"\uE8C1",()=>Edit(j),field.Type+(field.Required?"  ·  Required":""));
        }
        if(fields.Count<16)Studio.Link(group,"Add input…","\uE710",Add);
    }
    public void Add()=>Edit(-1);
    internal void Set(int index,Argument? value)
    {
        var list=Values.ToList();
        if(index<0 && value!=null)list.Add(value);
        else if(index>=0)
        {
            if(value==null)list.RemoveAt(index);else list[index]=value;
        }
        Manifest.Fields([..list]);
        fields.Clear();fields.AddRange(list);
        Refresh();Changed?.Invoke();
    }
    void Edit(int i)
    {
        if(i<0 && fields.Count>=16)return;
        var editor=new CommandInputWindow(i>=0?fields[i]:null,fields.Where((_,n)=>n!=i).Select(x=>x.Name).ToArray()){Owner=owner};
        if(editor.ShowDialog()==true)Set(i,editor.Value);
    }
}

internal sealed class CommandInputWindow:ToolWindow
{
    readonly TextBox key,label,initial,options;
    readonly CheckBox required;
    readonly ComboBox type;
    readonly string[] taken;
    public Argument? Value {get;private set;}
    public CommandInputWindow(Argument? source,string[] others):base(source==null?"New input":"Edit input",470)
    {
        taken=others;
        var details=Studio.Group(Form);
        label=new(){Text=source?.Label??"",Width=231,MaxLength=120};
        Studio.Row(details,"Label",label,"Shown when you run the command.");
        key=new(){Text=source?.Name??"",Width=231,MaxLength=64};
        Studio.Row(details,"Variable",key,"A unique name such as count.");
        type=Studio.Options(["text","integer","flag","choice","file"],source?.Type??"text",_=>{},155);
        Studio.Row(details,"Type",type);
        required=Studio.Switch(source?.Required??true);
        Studio.Row(details,"Required",required);
        var values=Studio.Group(Form,"Values");
        options=new(){AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Width=231,MinLines=3,MaxLines=5,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Text=string.Join(Environment.NewLine,source?.Options??[])};
        var optionRow=Studio.Row(values,"Choices",options,"One option per line.");
        initial=new(){Text=source?.Default??"",Width=231,MaxLength=4096};
        Studio.Row(values,"Default value",initial,"Optional");
        void Render()=>values.Children[1].Visibility=optionRow.Visibility=(string)type.SelectedItem=="choice"?Visibility.Visible:Visibility.Collapsed;
        type.SelectionChanged+=(_,_)=>Render();Render();
        var save=Button(source==null?"Add input":"Done",()=>{
            Value=Build();
            DialogResult=true;
        });
        save.IsDefault=true;
        var footer=Add(new DockPanel{Margin=new(0,15,0,0),LastChildFill=false});
        save.Margin=new(8,0,0,0);
        Studio.Dock(footer,save,Dock.Right);
        var cancel=Button("Cancel",Close);cancel.Margin=new(0);
        Studio.Dock(footer,cancel,Dock.Right);
        if(source!=null)
        {
            var remove=Button("Remove input",()=>{Value=null;DialogResult=true;});
            remove.Style=(Style)Application.Current.FindResource("QuietButton");
            remove.SetResourceReference(ForegroundProperty,"Alert");
            remove.Margin=new(0);
            Studio.Dock(footer,remove,Dock.Left);
        }
        Finish();
        Loaded+=(_,_)=>label.Focus();
    }
    internal Argument Build()
    {
        string id=key.Text.Trim(),title=label.Text.Trim();
        if(!Manifest.Title(title))throw new FormatException("Enter a label to show when running the command.");
        if(!Manifest.Key(id))throw new FormatException("Start the variable with a letter. Use letters A–Z, numbers, _ or -.");
        if(taken.Contains(id,StringComparer.OrdinalIgnoreCase))throw new FormatException("That variable is already in use.");
        var kind=(string)type.SelectedItem;
        string[]? choices=kind=="choice"?Lines(options.Text):null;
        if(choices!=null && (choices.Length is 0 or >64 || choices.Distinct().Count()!=choices.Length))
            throw new FormatException("Provide between 1 and 64 distinct choices.");
        var field=new Argument(id,title,kind,initial.Text,required.IsChecked==true,choices);
        field.Validate();
        return field;
    }
}
