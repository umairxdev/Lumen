using System.Globalization;

namespace Lumen;

internal sealed class SkillLibrary:ToolWindow
{
    readonly StackPanel items;
    public SkillLibrary():base("Saved skills",492)
    {
        Text("Combine tools with a writing prompt. Search for an enabled skill in the launcher or use Ctrl + T in AI Chat.");
        items=Add(new StackPanel());
        Bar(Button("New skill",()=>Edit(null)));
        Finish();Draw();
    }
    void Draw()
    {
        items.Children.Clear();
        var all=AppState.Assistant.Skills;
        if(all.Length==0)return;
        var group=Studio.Group(items,"Your skills");
        foreach(var skill in all.OrderBy(x=>x.Name))
        {
            var rule=AppState.Assistant.Schedule.SingleOrDefault(x=>x.SkillId==skill.Id);
            Studio.Link(group,skill.Name,"\uE71B",()=>Edit(skill),!skill.Enabled?"Off":rule!=null?"Daily · "+rule.At.ToString("HH:mm"):
                skill.Steps.Length==1?"1 step":skill.Steps.Length+" steps");
        }
    }
    void Edit(Skill? item)
    {
        if(new SkillEditor(item){Owner=this}.ShowDialog()==true)Draw();
    }
}

internal sealed class SkillEditor:ToolWindow
{
    readonly TextBox name,prompt,time;
    readonly CheckBox enabled,daily;
    readonly StackPanel plan;
    readonly FrameworkElement trigger;
    readonly List<ToolStep> steps=[];
    readonly string id;
    readonly AssistantTool[] tools;
    internal SkillEditor(Skill? skill=null):base(skill==null?"Create a skill":"Edit skill",516)
    {
        id=skill?.Id??Guid.NewGuid().ToString("N");
        var cfg=AppState.Assistant;
        tools=AppState.Permissions().Available;
        name=Field("Name",skill?.Name??"");
        if(skill!=null)steps.AddRange(skill.Steps);
        plan=Studio.Group(Form,"Steps","Each step runs in order. An error or a declined action stops the skill.");
        prompt=Field("Writing prompt",skill?.Instruction??"",3);
        var behavior=Studio.Group(Form,"Availability");
        enabled=Studio.Switch(skill?.Enabled??true);
        Studio.Row(behavior,"Show in the launcher",enabled);
        var rule=cfg.Schedule.SingleOrDefault(x=>x.SkillId==id);
        var box=new StackPanel{Orientation=Orientation.Horizontal};
        daily=Studio.Switch(rule!=null);
        time=Studio.Describe(new TextBox{Width=66,Padding=new(8,4,6,4),Text=rule?.At.ToString("HH:mm")??"09:00",Margin=new(0,0,12,0)},"Local time in HH:mm");
        box.Children.Add(time);box.Children.Add(Studio.Describe(daily,"Prepare a daily brief"));
        trigger=Studio.Row(behavior,"Daily brief",box,"While Lumen is running, prepare local results at this time. No model runs. Results disappear when you quit.");
        time.IsEnabled=rule!=null;
        daily.Checked+=(_,_)=>time.IsEnabled=true;daily.Unchecked+=(_,_)=>time.IsEnabled=false;
        var save=Make("Save skill",Save);save.IsDefault=true;
        if(skill==null)Bar(save);
        else Bar(save,Button("Cancel",Close),Make("Delete skill…",async ()=>{
            if(MessageBox.Show(this,"Delete “"+skill.Name+"” and its schedule?",Title,MessageBoxButton.YesNo,
                MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes)await Store(null,null);
        }));
        Finish();Draw();
        Loaded+=(_,_)=>name.Focus();
    }
    void Draw()
    {
        plan.Children.Clear();
        for(int i=0;i<steps.Count;i++)
        {
            int index=i;
            var step=steps[i];
            var tool=tools.FirstOrDefault(t=>t.Id==step.Tool);
            var tag=tool==null?"Missing":!AppState.Assistant.Allowed.Contains(tool.Id)?"Access off":
                step.Arguments.Count==0?"":step.Arguments.Values.First().ReplaceLineEndings(" ");
            if(tag.Length>22)tag=tag[..21]+"…";
            Studio.Link(plan,(i+1)+".  "+(tool?.Name??"Tool unavailable"),"\uE8FD",()=>StepActions(index),tag);
        }
        if(steps.Count<ToolPlan.MaxSteps)Studio.Link(plan,"Add step…","\uE710",()=>Shelf.Show(tools.Select(t=>
            new ShelfAction(t.Name,"\uE71B",AppState.Assistant.Allowed.Contains(t.Id)?"":"Off",()=>EditStep(t,-1))),top:true));
        bool allowed=steps.Count>0 && new Skill(id,"","",[..steps]).CanSchedule;
        trigger.Visibility=allowed?Visibility.Visible:Visibility.Collapsed;
        if(trigger.Parent is Panel rows && rows.Children.Count>1)
            rows.Children[rows.Children.Count-2].Visibility=trigger.Visibility;
        if(!allowed)daily.IsChecked=false;
    }
    void StepActions(int index)
    {
        var item=tools.FirstOrDefault(t=>t.Id==steps[index].Tool);
        var choices=new List<ShelfAction>();
        if(item!=null && item.Inputs.Length>0)choices.Add(new("Edit inputs","\uE70F","",()=>EditStep(item,index)));
        if(index>0)choices.Add(new("Move up","\uE74A","",()=>Move(index,-1)));
        if(index<steps.Count-1)choices.Add(new("Move down","\uE74B","",()=>Move(index,1)));
        choices.Add(new("Remove step","\uE74D","",()=>{steps.RemoveAt(index);Draw();},Destructive:true));
        Shelf.Show(choices,top:true);
    }
    void Move(int index,int offset)
    {
        (steps[index],steps[index+offset])=(steps[index+offset],steps[index]);
        Draw();
    }
    void EditStep(AssistantTool tool,int index)
    {
        ToolStep item=new(tool.Id,[]);
        if(tool.Inputs.Length>0)
        {
            var form=new ToolFields(tool,index<0?null:steps[index],true){Owner=this};
            if(form.ShowDialog()!=true || form.Step==null)return;
            item=form.Step;
        }
        if(index<0)steps.Add(item);else steps[index]=item;
        Draw();Feedback.Text="";
    }
    async Task Save()
    {
        var skill=new Skill(id,name.Text.Trim(),prompt.Text,[..steps],enabled.IsChecked==true);
        skill.Validate();
        var current=AppState.Assistant;
        if(current.Skills.Any(x=>x.Id!=id && x.Name.Equals(skill.Name,StringComparison.OrdinalIgnoreCase)))
            throw new FormatException("Use a unique name for this skill.");
        if(skill.Enabled && steps.Any(s=>!current.Allowed.Contains(s.Tool) || !tools.Any(t=>t.Id==s.Tool)))
            throw new InvalidOperationException("Grant access to each tool first, or turn off Show in the launcher.");
        DailySkill? rule=null;
        if(daily.IsChecked==true && skill.Enabled)
        {
            if(!skill.CanSchedule || !TimeOnly.TryParseExact(time.Text.Trim(),"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var at))
                throw new FormatException("Use 24-hour time, for example 09:00.");
            rule=new(id,at);
        }
        await Store(skill,rule);
    }
    async Task Store(Skill? skill,DailySkill? rule)
    {
        var current=AppState.Assistant;
        var list=current.Skills.Where(s=>s.Id!=id).ToList();
        var rules=current.Schedule.Where(x=>x.SkillId!=id).ToList();
        if(skill!=null)list.Add(skill);
        if(rule!=null)rules.Add(rule);
        await AppState.SaveAssistant(current with{Skills=[..list],Schedule=[..rules]});
        if(!Stop.IsCancellationRequested)DialogResult=true;
    }
}

internal sealed class ToolFields:ToolWindow
{
    internal ToolStep? Step;
    internal ToolFields(AssistantTool tool,ToolStep? previous=null,bool template=false,string initial=""):base(tool.Name,485)
    {
        Text(tool.Description);
        if(template)Text("Use {input} for your request or {previous} for the last result. Outputs are never expanded twice.");
        var fields=new Dictionary<string,Func<string>>();
        foreach(var arg in tool.Inputs)
        {
            string value=previous?.Arguments.GetValueOrDefault(arg.Name)??(tool.Inputs.Length==1 && arg.Type=="text" && initial!=""?initial:arg.Default);
            string label=arg.Label+(arg.Required?"":"  ·  optional");
            if(arg.Type is "flag" or "choice")
            {
                string[] options=arg.Type=="flag"?["false","true"]:arg.Options!;
                var combo=Choose(label,arg.Required?options:["",..options],value);
                fields[arg.Name]=()=>combo.SelectedItem?.ToString()??"";
            }
            else
            {
                var box=Field(label,value,arg.Type=="text" && (arg.Name=="text" || tool.Effect!=ToolEffect.Read)?4:1);
                if(fields.Count==0)Loaded+=(_,_)=>{box.Focus();box.SelectAll();};
                fields[arg.Name]=()=>box.Text;
            }
        }
        var use=Button(template?"Use step":"Continue",()=>{
            var values=fields.ToDictionary(x=>x.Key,x=>x.Value());
            foreach(var field in tool.Inputs)
            {
                var value=values[field.Name];
                if(!template || !value.Contains("{input}") && !value.Contains("{previous}"))field.Read(value);
            }
            Step=new(tool.Id,values);
            Step.Validate();
            DialogResult=true;
        });
        use.IsDefault=true;
        Bar(use);Finish();
    }
}
