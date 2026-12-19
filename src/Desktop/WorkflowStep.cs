namespace Lumen;

public sealed partial class WorkflowEditor
{
    void RenderStep(int i)
    {
        var step=steps[i];
        var commandGroup=Studio.Group(form);
        if(!byId.TryGetValue(step.Command,out var entry))
        {
            var label=Paragraph("This command is unavailable. Check safe mode or enable its extension to edit the inputs.",13,"Alert");
            label.Margin=new(0,12,0,12);commandGroup.Children.Add(label);
            if(commands.Length>0)Studio.Link(commandGroup,"Replace command","\uE8AB",()=>ChooseCommand(i));
            return;
        }
        var command=library.Resolve(step.Command,offline).Command;
        Studio.Link(commandGroup,entry.Title,"\uE756",()=>ChooseCommand(i),entry.Subtitle);
        string condition=step.When switch{"always"=>"Always","failure"=>"After failure",_=>"After success"};
        var rule=Studio.Options(["After success","After failure","Always"],condition,value=>{
            steps[i]=steps[i] with {When=value switch{"Always"=>"always","After failure"=>"failure",_=>"success"}};
            dirty=true;
        },146);
        Studio.Row(commandGroup,"Run",rule);
        var fallback=Studio.Switch(step.ContinueOnError,value=>{steps[i]=steps[i] with{ContinueOnError=value};dirty=true;});
        Studio.Row(commandGroup,"Continue on error",fallback);
        if(command.Inputs.Length==0)
        {
            var caption=Paragraph("This command takes no inputs.");
            caption.Margin=new(3,16,0,0);form.Children.Add(caption);return;
        }
        var args=Studio.Group(form,"Command inputs","Enter a value or insert a variable. Changes stay in this draft until you save.");
        foreach(var field in command.Inputs)
        {
            string key=field.Name;
            var caption=Studio.Text(field.Label,13.5);
            var head=new DockPanel{Margin=new(0,8,0,0)};
            var type=Studio.Text(field.Type+(field.Required?"  ·  Required":""),11.5,"Muted");
            type.Margin=new(6,0,0,0);Studio.Dock(head,type,Dock.Right);
            head.Children.Add(caption);
            var box=Studio.Describe(new TextBox{Text=step.Arguments.GetValueOrDefault(key,field.Default),AcceptsReturn=field.Type=="text",
                TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxLines=5,MinLines=1,MaxLength=16384},field.Label);
            fields[key]=box;
            box.TextChanged+=(_,_)=>
            {
                var values=new Dictionary<string,string>(steps[i].Arguments){[key]=box.Text};
                steps[i]=steps[i] with {Arguments=values};
                dirty=true;
            };
            var line=new DockPanel{LastChildFill=true,Margin=new(0,6,0,12)};
            var insert=Studio.Icon("\uE943","Insert value for "+field.Label+" (Ctrl + I)",()=>InsertValue(i,field,box));
            insert.Margin=new(5,0,0,0);Studio.Dock(line,insert,Dock.Right);line.Children.Add(box);
            box.PreviewKeyDown+=(_,e)=>{
                if(e.Key==Key.I && Keyboard.Modifiers==ModifierKeys.Control)
                {e.Handled=true;InsertValue(i,field,box);}
            };
            if(args.Children.Count>0)Studio.Rule(args);
            args.Children.Add(head);args.Children.Add(line);
        }
    }
    void InsertValue(int i,Argument field,TextBox box)
    {
        void Paste(string value)
        {
            box.Focus();
            if(field.Type!="text")box.SelectAll();
            box.SelectedText=value;
            box.CaretIndex=box.SelectionStart+box.SelectionLength;
        }
        void Replace(string value){box.SelectAll();Paste(value);}
        var actions=new List<ShelfAction>();
        if(i>0)actions.Add(new("Previous output","\uE845","",()=>Paste("{previous}"),"Step"));
        foreach(var variable in inputs.Values)
            actions.Add(new(variable.Label+"  ·  "+variable.Type,"\uE8C1","",()=>Paste("{input:"+variable.Name+"}"),"Workflow input"));
        if(inputs.Values.Length<16)actions.Add(new("Create workflow input…","\uE710","",()=>{
            var before=inputs.Values;
            inputs.Add();
            if(inputs.Values.Length==before.Length)return;
            SelectedStep=i;
            var target=fields[field.Name];
            target.Focus();if(field.Type!="text")target.SelectAll();else target.CaretIndex=target.Text.Length;
            target.SelectedText="{input:"+inputs.Values[^1].Name+"}";
        },"Workflow input"));
        if(field.Type is "choice" or "flag")
            foreach(var value in field.Options??["true","false"])
                actions.Add(new(value,"\uE73E","",()=>Replace(value),"Values"));
        if(field.Default!="")actions.Add(new("Use default","\uE7A7","",()=>Replace(field.Default),"Values"));
        actions.Add(new("Clear field","\uE894","",()=>Replace(""),"Values"));
        Shelf.Show(actions);
    }
    internal string Plan()=>Draft.Describe(library,offline);
    void Preview()=>Perform(_=>{
        var window=new WorkflowReview(Plan());
        ShowChild(window);
        return Task.CompletedTask;
    });
    void Save()=>Perform(async token=>
    {
        var flow=Draft;
        flow.Validate();
        if(flow.Enabled)
        {
            if(flow.Steps[0].When=="failure")throw new FormatException("The first step needs to run on success or always.");
            if(!ShowChild(new WorkflowReview(Plan(),true)))return;
        }
        token.ThrowIfCancellationRequested();
        if(!ReferenceEquals(library,AppState.Commands) || offline!=AppState.Config.Offline)
            throw new InvalidOperationException("The extension settings changed. Reopen the editor to review them.");
        Work.IsEnabled=Header.IsEnabled=false;
        try
        {
            await AppState.SaveCommands(library with{Workflows=[..library.Workflows.Where(x=>x.Id!=id),flow]});
            if(!token.IsCancellationRequested){dirty=false;DialogResult=true;}
        }
        finally{Work.IsEnabled=Header.IsEnabled=true;}
    },true);
    private protected override IEnumerable<ShelfAction> Actions()
    {
        if(steps.Count>0)
        {
            yield return new("Save workflow","\uE74E","Ctrl + Enter",Save);
            yield return new("Preview steps","\uE890","Ctrl + P",Preview);
        }
        if(commands.Length>0 && steps.Count<16)yield return new("Add step…","\uE710","Ctrl + N",Choose,"Steps");
        if(Current>=0)
        {
            if(commands.Length>0)yield return new("Change command…","\uE8AB","",()=>ChooseCommand(Current),"Steps");
            if(Current>0)yield return new("Move step up","\uE74A","Alt + Up",()=>Move(-1),"Steps");
            if(Current<steps.Count-1)yield return new("Move step down","\uE74B","Alt + Down",()=>Move(1),"Steps");
            if(steps.Count<16)yield return new("Duplicate step","\uE8C8","Ctrl + D",Duplicate,"Steps");
            yield return new("Remove step…","\uE74D","Ctrl + Shift + Del",RemoveStep,"Steps",true);
        }
        yield return new("Rename workflow","\uE8AC","F2",EditTitle,"Workflow");
        yield return new("Workflow inputs","\uE8C1","Ctrl + 1",()=>SelectedStep=-1,"Workflow");
        if(inputs.Values.Length<16)yield return new("New input…","\uE710","Ctrl + Shift + N",SetVariable,"Workflow");
        for(int i=0;i<steps.Count;i++)
        {
            int index=i;
            var name=byId.GetValueOrDefault(steps[i].Command)?.Title??steps[i].Command;
            yield return new($"{i+1}. {name}","\uE756",i<8?$"Ctrl + {i+2}":"",()=>SelectedStep=index,"Jump to step");
        }
    }
}

internal sealed class WorkflowReview:ToolWindow
{
    public WorkflowReview(string plan,bool enabling=false):base(enabling?"Review and enable":"Preview workflow",542)
    {
        Text(enabling?"These commands will become available in the launcher. Saving does not execute them.":"Preview only. Bracketed values are supplied when you run the workflow.");
        foreach(var block in plan.Split("\n\n"))
        {
            var words=block.Split('\n');
            var group=Studio.Group(Form,words[0]);
            foreach(var text in words.Skip(1).Where(x=>x!=""))
            {
                if(group.Children.Count>0)Studio.Rule(group);
                var info=Studio.Text(text,13,group.Children.Count==0?"Muted":"Ink");
                info.Margin=new(1,9,1,9);info.TextWrapping=TextWrapping.Wrap;info.TextTrimming=TextTrimming.None;
                group.Children.Add(info);
            }
        }
        if(enabling)Bar(Button("Back",Close),Button("Save and enable",()=>DialogResult=true));
        else Bar(Button("Back",Close));
        Finish();
    }
}
