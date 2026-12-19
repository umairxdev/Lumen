namespace Lumen;

public sealed partial class WorkflowEditor:WorkspaceWindow
{
    readonly Library library;
    readonly bool offline;
    readonly Entry[] commands;
    readonly Dictionary<string,Entry> byId;
    readonly TextBox title=Studio.Describe(new TextBox{FontSize=16,Padding=new(0),MaxLength=120,
        Margin=new(6,0,12,0),Background=Brushes.Transparent,BorderThickness=new(0),VerticalAlignment=VerticalAlignment.Center},"Workflow name");
    readonly ListBox list=Studio.Describe(new ListBox{Style=(Style)Application.Current.FindResource("QuietList")},"Workflow steps");
    readonly StackPanel form=new(){Margin=new(19,16,19,20)};
    readonly StackPanel variables=new();
    readonly ScrollViewer inspector=new(){VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    readonly Button addStep;
    readonly CheckBox enabled;
    readonly CommandInputs inputs;
    readonly List<Step> steps;
    readonly string id;
    readonly Dictionary<string,TextBox> fields=[];
    int Current=>list.SelectedIndex-1;
    bool updating,dirty;
    internal int SelectedStep {get=>Current;set=>list.SelectedIndex=value+1;}
    internal Workflow Draft=>new(id,title.Text.Trim(),inputs.Values,steps.ToArray(),enabled.IsChecked==true);
    internal void Discard(){dirty=false;Close();}

    public WorkflowEditor(Workflow? source):base("Workflow",771,518)
    {
        library=AppState.Commands;
        offline=AppState.Config.Offline;
        commands=library.Catalog(offline).Where(x=>x.Id.StartsWith("addon:")).OrderBy(x=>x.Title).ToArray();
        byId=commands.ToDictionary(x=>x.Target);
        id=source?.Id??"w"+Guid.NewGuid().ToString("N");
        steps=source?.Steps.ToList()??[];
        enabled=Studio.Describe(Studio.Switch(source?.Enabled??true,_=>{dirty=true;Buttons();}),"Enable workflow in search");
        var toggle=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        var enableLabel=Studio.Text("Enabled",12,"Muted");enableLabel.Margin=new(0,0,9,0);
        toggle.Children.Add(enableLabel);toggle.Children.Add(enabled);Studio.Dock(Header,toggle,Dock.Right);
        var name=new Grid();
        var hint=Studio.Text("Name your workflow…",16,"Muted");hint.Margin=new(8,0,0,0);
        hint.IsHitTestVisible=false;
        name.Children.Add(hint);name.Children.Add(title);Header.Children.Add(name);
        title.Text=source?.Name??"";
        hint.Visibility=title.Text==""?Visibility.Visible:Visibility.Collapsed;
        title.TextChanged+=(_,_)=>{dirty=true;hint.Visibility=title.Text==""?Visibility.Visible:Visibility.Collapsed;};
        Work.ColumnDefinitions.Add(new(){Width=new(0.34,GridUnitType.Star),MinWidth=169,MaxWidth=303});
        Work.ColumnDefinitions.Add(new(){Width=new(0.66,GridUnitType.Star)});
        var rail=new DockPanel{Margin=new(9,9,9,8)};
        addStep=Studio.Route("Add step","\uE710",Choose);
        addStep.ToolTip="Add step (Ctrl + N)";
        Studio.Dock(rail,addStep,Dock.Bottom);
        rail.Children.Add(list);Work.Children.Add(rail);
        var edge=new Border{BorderThickness=new(1,0,0,0),Child=inspector};
        edge.SetResourceReference(Border.BorderBrushProperty,"GlassRule");
        edge.SetResourceReference(Border.BackgroundProperty,"Inset");
        Grid.SetColumn(edge,1);Work.Children.Add(edge);
        inputs=new(this,variables,source?.Inputs??[],"Workflow inputs",
            "Values you enter each time this workflow runs. Insert them in a step using the variable menu.");
        inputs.Changed+=()=>{dirty=true;Refresh(-1);};
        list.SelectionChanged+=(_,_)=>{if(!updating)Inspect();};
        PreviewKeyDown+=ActionShortcuts;
        Refresh(steps.Count>0?0:-1);
        Loaded+=(_,_)=>{if(source==null)title.Focus();else list.Focus();};
        Closing+=(_,e)=>{
            if(!e.Cancel && dirty && !AppState.Exiting && DialogResult!=true &&
               MessageBox.Show(this,"Discard unsaved workflow changes?",Title,MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)e.Cancel=true;
        };
    }
    void Refresh(int index)
    {
        updating=true;
        try
        {
            list.Items.Clear();
            ListBoxItem Item(string symbol,string text,string detail,bool icon)
            {
                var row=new DockPanel{Margin=new(1,3,1,3)};
                var marker=icon?Studio.Symbol(symbol,15,"Accent"):Studio.Text(symbol,12.5,"Accent",true);
                marker.TextAlignment=TextAlignment.Center;marker.Width=23;
                marker.Margin=new(0,0,7,0);Studio.Dock(row,marker,Dock.Left);
                var labels=new StackPanel();labels.Children.Add(Studio.Text(text,13,"Ink",true));
                var secondary=Studio.Text(detail,11.5,"Muted");secondary.Margin=new(0,2,0,0);labels.Children.Add(secondary);
                row.Children.Add(labels);
                return Studio.Describe(new ListBoxItem{Content=row,Padding=new(6,6,7,6),Cursor=Cursors.Hand,ToolTip=text+"  ·  "+detail},text+", "+detail);
            }
            int n=inputs.Values.Length;
            list.Items.Add(Item("\uE8C1","Workflow",n==0?"No inputs":n==1?"1 input":n+" inputs",true));
            for(int i=0;i<steps.Count;i++)
            {
                var step=steps[i];var entry=byId.GetValueOrDefault(step.Command);
                var row=Item((i+1).ToString(),entry?.Title??step.Command,entry?.Subtitle??"Unavailable",false);
                if(i==0)row.Margin=new(0,12,0,0);
                list.Items.Add(row);
            }
            list.SelectedIndex=Math.Clamp(index+1,0,steps.Count);
            list.ScrollIntoView(list.SelectedItem);
        }
        finally{updating=false;}
        Inspect();
    }
    void Inspect()
    {
        fields.Clear();
        inspector.ScrollToHome();
        form.Children.Clear();
        int i=Current;
        if(i<0)
        {
            inspector.Content=variables;
            variables.Margin=new(19,16,19,20);
        }
        else
        {
            inspector.Content=form;
            RenderStep(i);
        }
        Buttons();
    }
    void Buttons()
    {
        addStep.IsEnabled=commands.Length>0 && steps.Count<16;
        if(steps.Count==0)
        {
            Primary("Add step",commands.Length>0?Choose:null,"Ctrl  N");
            Notice(commands.Length>0?"Add a command to begin":"No available extension commands",commands.Length==0);
        }
        else
        {
            Primary(enabled.IsChecked==true?"Review and save":"Save disabled",Save,"Ctrl  Enter");
            Notice(steps.Count==1?"1 step":steps.Count+" steps");
        }
    }
    void Choose()=>ChooseCommand(-1);
    void ChooseCommand(int index)
    {
        if(Busy || commands.Length==0)return;
        Shelf.Show(commands.Select(entry=>new ShelfAction(entry.Title+"  ·  "+entry.Subtitle,"\uE756","",()=>SetCommand(index,entry.Target),"Command")));
    }
    internal void SetCommand(int index,string commandId)
    {
        if((index<0 && steps.Count>=16) || !byId.ContainsKey(commandId))return;
        var command=library.Resolve(commandId,offline).Command;
        var old=index>=0?steps[index]:null;
        bool hasPrevious=index<0?steps.Count>0:index>0;
        var args=new Dictionary<string,string>();
        foreach(var field in command.Inputs)
        {
            if(old?.Arguments.TryGetValue(field.Name,out var existing)==true)args[field.Name]=existing;
            else if(field.Default!="")args[field.Name]=field.Default;
            else if(field.Type=="text" && args.Count==0)
            {
                if(hasPrevious)args[field.Name]="{previous}";
                else if(inputs.Values.FirstOrDefault(x=>x.Type=="text") is Argument initial)args[field.Name]="{input:"+initial.Name+"}";
            }
        }
        var step=new Step(commandId,args,old?.When??"success",old?.ContinueOnError??false);
        if(index<0){index=steps.Count;steps.Add(step);}
        else steps[index]=step;
        dirty=true;Refresh(index);
    }
    internal void Move(int change)
    {
        int from=Current,to=from+change;
        if(from<0 || to<0 || to>=steps.Count)return;
        (steps[from],steps[to])=(steps[to],steps[from]);
        dirty=true;Refresh(to);
    }
    internal void Duplicate()
    {
        int i=Current;if(i<0 || steps.Count>=16)return;
        var step=steps[i];
        steps.Insert(i+1,step with {Arguments=new(step.Arguments)});
        dirty=true;Refresh(i+1);
    }
    internal void DeleteStep()
    {
        int i=Current;if(i<0)return;
        steps.RemoveAt(i);dirty=true;Refresh(Math.Min(i,steps.Count-1));
    }
    void RemoveStep()
    {
        if(MessageBox.Show(this,"Remove this step from the workflow?",Title,MessageBoxButton.OKCancel,
            MessageBoxImage.Question,MessageBoxResult.Cancel)==MessageBoxResult.OK)DeleteStep();
    }
    internal bool VariableView=>inspector.Content==variables;
    internal void ChangeInput(string key,string value)=>fields[key].Text=value;
    void SetVariable(){SelectedStep=-1;inputs.Add();}
    void EditTitle(){title.Focus();title.SelectAll();}
}
