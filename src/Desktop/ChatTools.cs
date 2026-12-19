using System.Text;
using System.Windows.Threading;

namespace Lumen;

public partial class WritingWindow
{
    void ToolClick(object sender,RoutedEventArgs e)
    {
        if(running!=null)return;
        var policy=app.Permissions();
        if(!policy.Enabled){ShowChild(new ToolOptions());return;}
        List<ShelfAction> items=[];
        var permitted=policy.Available.Where(t=>policy.Allowed.Contains(t.Id)).ToArray();
        foreach(var tool in permitted)
            items.Add(new(tool.Name,tool.Id switch{
                "calculate"=>"\uE8EF","find-note"=>"\uE70B","find-file"=>"\uE8B7","agenda"=>"\uE787",
                "new-note"=>"\uE710",_=>"\uE756"},"",()=>UseTool(tool),"Tools"));
        foreach(var skill in app.Assistant.Skills.Where(s=>s.Enabled))
            items.Add(new(skill.Name,"\uE71B","",()=>StartSkill(skill),"Skills"));
        if(Model.SelectedItem is ModelTarget{Online:false} && permitted.Any(t=>t.Effect==ToolEffect.Read))
            items.Add(new("Suggest read-only steps…","\uE945","",SuggestSteps,"Skills"));
        items.Add(new("Manage saved skills","\uE8FD","",()=>ShowChild(new SkillLibrary()),"Settings"));
        items.Add(new("Tool permissions","\uE713","",()=>ShowChild(new ToolOptions()),"Settings"));
        shelf.Show(items);
    }
    void UseTool(AssistantTool tool)
    {
        ToolStep step=new(tool.Id,[]);
        if(tool.Inputs.Length>0)
        {
            var form=new ToolFields(tool,initial:tool.Id=="new-note"?Answer.Text:"");
            if(!ShowChild(form) || form.Step==null)return;
            step=form.Step;
        }
        RunSteps([step],ToolOrigin.Manual,Input.Text,tool.Id=="find-note"?"Summarize this note.":"");
    }
    internal void StartSkill(Skill skill)
    {
        if(running!=null || !app.Assistant.Skills.Any(x=>x==skill && x.Enabled) || !app.Permissions().Enabled)return;
        var request=Input.Text;
        if(skill.Steps.Any(s=>s.Arguments.Values.Any(x=>x.Contains("{input}",StringComparison.Ordinal))))
        {
            var field=new ReviewWindow("Input for "+skill.Name,request,true,"Continue","This text will replace {input} in the skill.");
            if(!ShowChild(field))return;
            request=field.Value;
        }
        RunSteps(skill.Steps,ToolOrigin.Interactive,request,skill.Instruction);
    }
    void Processing(CancellationTokenSource? value)
    {
        running=value;
        bool active=value!=null;
        Abort.Visibility=active?Visibility.Visible:Visibility.Collapsed;
        Send.Visibility=active?Visibility.Collapsed:Visibility.Visible;
        Selectors.IsEnabled=Composer.IsEnabled=Insert.IsEnabled=InputTools.IsEnabled=Comparison.IsEnabled=!active;
        if(active)Send.IsEnabled=false;
        else {ShowOutput();DestinationText();if(IsVisible)Input.Focus();}
    }
    async void SuggestSteps()
    {
        if(running!=null || Model.SelectedItem is not ModelTarget{Online:false} local)return;
        string text=Input.Text.Trim();
        if(text==""){Status.Text="Type a request first.";Input.Focus();return;}
        var confirm=new ReviewWindow("Suggest steps",text,false,"Ask local model",
            "Only this request goes to "+local.Name+". Attachments, previous turns, history and memory are excluded.");
        if(!ShowChild(confirm))return;
        using var job=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token,app.ToolStop.Token);
        var token=job.Token;
        job.CancelAfter(TimeSpan.FromMinutes(2));
        ToolStep[]? steps=null;
        try
        {
            Processing(job);
            Status.Text="Preparing a local suggestion…";
            var prompt=ToolPlan.SuggestionPrompt(app.Permissions());
            var response=await Task.Run(async ()=>{
                var output=new StringBuilder();
                Talk[] request=[new("system",prompt),new("user",text)];
                await foreach(var piece in LocalInference.Stream(app.Root,app.Models,local,request,true,false,token))
                {
                    output.Append(piece);
                    if(output.Length>32768)throw new InvalidDataException("Proposal too long.");
                }
                return output.ToString();
            },token);
            token.ThrowIfCancellationRequested();
            steps=ToolPlan.ParseSuggestion(response,app.Permissions());
        }
        catch(OperationCanceledException){Status.Text="Suggestion stopped.";}
        catch{Status.Text="No valid read-only plan. Choose a tool with Ctrl + T.";}
        finally{Processing(null);}
        if(steps!=null && !token.IsCancellationRequested)RunSteps(steps,ToolOrigin.Suggestion,text,"");
    }

    async void RunSteps(ToolStep[] steps,ToolOrigin source,string input,string instruction)
    {
        if(running!=null)return;
        using var work=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token,app.ToolStop.Token);
        var token=work.Token;
        int number=0;
        Task<bool> ReviewStep(ToolCall call,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var def=call.Definition;
            string action=def.Effect switch{ToolEffect.CreateNote=>"Save new note",
                ToolEffect.Server or ToolEffect.Extension=>"Run trusted code",_=>def.Id=="find-note"?"Choose note":"Run once"};
            string info=(source==ToolOrigin.Suggestion?"Suggested by a model. ":"")+
                (steps.Length>1?$"Step {++number} of {steps.Length}. ":"")+
                (def.Effect is ToolEffect.Server or ToolEffect.Extension?"This program can change files and access the network.":
                def.Effect==ToolEffect.Read?"Only reviewed results can be added to your request.":"Review the exact contents before saving.");
            var dialog=new ReviewWindow(def.Name,call.Preview,false,action,info);
            using var cancel=ct.Register(()=>Dispatcher.InvokeAsync(()=>{if(dialog.IsVisible)dialog.Close();}));
            return Task.FromResult(ShowChild(dialog));
        }
        try
        {
            if(steps.Length>1 || source==ToolOrigin.Suggestion)
            {
                var policy=app.Permissions();
                string plan=string.Join("\n\n",steps.Select((s,i)=>{
                    var tool=policy.Resolve(s.Tool,source);
                    return (i+1)+".  "+tool.Name+"\n"+tool.Description+"\n"+string.Join("\n",s.Arguments.Select(x=>x.Key+"   "+x.Value));
                }));
                if(!ShowChild(new ReviewWindow("Review steps",plan,false,"Continue","You approve each step separately. Nothing has run yet.")))return;
            }
            Processing(work);
            Status.Text="Preparing tool results…";
            var result=await ToolPlan.Run(steps,source,input,app.Permissions,ReviewStep,
                (call,ct)=>app.RunTool(this,call,ct),app.RecordTool,token);
            token.ThrowIfCancellationRequested();
            if(steps.Length==1 && steps[0].Tool=="new-note"){Status.Text="New note saved.";return;}
            var review=new ReviewWindow("Review tool results",result,true,"Add to request",
                "Edit or remove anything sensitive. These results are untrusted context. Adding them does not send the request.");
            if(ShowChild(review) && review.Value.Trim()!="")
            {
                token.ThrowIfCancellationRequested();
                context=(context==""?"":context+"\n\n")+review.Value;
                if(instruction!="" && (Input.Text.Trim()=="" || source==ToolOrigin.Interactive))
                    Input.Text=(Input.Text.Trim()==""?"":Input.Text.Trim()+"\n")+instruction;
                Input.CaretIndex=Input.Text.Length;
                Refresh();
                Status.Text="Context added. Review with Ctrl + R before sending.";
            }
            else Status.Text="Results discarded.";
        }
        catch(OperationCanceledException){Status.Text="Stopped. No further steps will run.";}
        catch(Exception ex)
        {
            string msg=ex is UnauthorizedAccessException or FormatException or TimeoutException or InvalidOperationException or InvalidDataException or IOException or NotSupportedException
                ? ex.Message : "Tool failed. Check permissions and inputs.";
            Status.Text=msg.Length>220?msg[..220]+"…":msg;
        }
        finally{Processing(null);}
    }
}

internal sealed class ToolNotePicker:ToolWindow
{
    readonly TextBox search;
    readonly ListBox list;
    CancellationTokenSource? lookup;
    int generation;
    internal Note? Chosen;
    internal ToolNotePicker(string query):base("Choose a note",524)
    {
        Add(Studio.Search(out search,"Search notes"));
        search.Text=query;
        list=Add(Studio.Describe(new ListBox{Style=(Style)FindResource("QuietList"),Margin=new(0,12,0,0),Height=174,
            DisplayMemberPath=nameof(Note.Title)},"Search results"));
        var preview=Add(Studio.Text("",13,"Muted"));
        preview.Margin=new(9,8,9,0);preview.LineHeight=19;preview.TextWrapping=TextWrapping.Wrap;
        preview.MaxHeight=80;
        list.SelectionChanged+=(_,_)=>{
            if(list.SelectedItem is not Note item){preview.Text="";return;}
            preview.Text=item.Body[..Math.Min(item.Body.Length,420)];
        };
        search.TextChanged+=(_,_)=>Refresh();
        search.PreviewKeyDown+=(_,e)=>{
            if(e.Key is not (Key.Up or Key.Down) || list.Items.Count==0)return;
            e.Handled=true;
            list.SelectedIndex=Math.Clamp(list.SelectedIndex+(e.Key==Key.Down?1:-1),0,list.Items.Count-1);
            if(list.SelectedItem!=null)list.ScrollIntoView(list.SelectedItem);
        };
        void Pick()
        {
            if(list.SelectedItem is not Note note || !list.IsEnabled)return;
            Chosen=note;DialogResult=true;
        }
        list.MouseDoubleClick+=(_,_)=>Pick();
        var next=Button("Review note",Pick);next.IsDefault=true;Bar(next);Finish();
        Loaded+=(_,_)=>{search.Focus();search.SelectAll();Refresh();};
    }
    async void Refresh()
    {
        var current=++generation;
        string query=search.Text.Trim();
        lookup?.Cancel();
        using var next=CancellationTokenSource.CreateLinkedTokenSource(Stop.Token);
        lookup=next;
        list.IsEnabled=false;
        try
        {
            var notes=await Task.Run(()=>AppState.Book.Value.Search(query,next.Token,60),next.Token);
            if(next.IsCancellationRequested || current!=generation)return;
            list.ItemsSource=notes;
            list.SelectedIndex=notes.Count==0?-1:0;
            Feedback.Text=notes.Count==0?"No notes found.":notes.Count==60?"Showing 60 matches. Narrow the search to see more.":"";
        }
        catch(OperationCanceledException){}
        catch{if(current==generation){list.ItemsSource=null;Feedback.Text="Could not search notes.";}}
        finally{if(current==generation){lookup=null;list.IsEnabled=true;}}
    }
}
