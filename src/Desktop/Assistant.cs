using System.Text;
using System.Windows.Threading;

namespace Lumen;

public partial class App
{
    internal AssistantSettings Assistant=new();
    internal Conversations Conversations=null!;
    internal void LoadAssistant()
    {
        Conversations=new(Root);
        LoadServers();
        var saved=Disk.Load<AssistantSettings>(Path.Combine(Root,"assistant.json"),allowBackup:false);
        if(saved?.Presets==null || saved.Hosted==null || saved.Allowed==null || saved.Presets.Any(p=>p==null ||
            !Manifest.Key(p.Id) || !Manifest.Title(p.Name) || string.IsNullOrWhiteSpace(p.Instruction)) ||
            saved.Hosted.Any(t=>t==null || !t.Online || !Manifest.Title(t.Name)))return;
        try{saved.CheckTools();Assistant=saved;}
        catch(Exception){Assistant=saved with{Tools=false,Allowed=[],Skills=[],Schedule=[]};}
    }
    internal async Task SaveAssistant(AssistantSettings settings)
    {
        settings.CheckTools();
        await assistantWrite.WaitAsync();
        try
        {
            await Task.Run(()=>Disk.Save(Path.Combine(Root,"assistant.json"),settings));
            if(Exiting)return;
            Assistant=settings;
            ResetToolSession();
            Register();
            Palette.UpdateResults();
        }
        finally{assistantWrite.Release();}
    }
    internal IEnumerable<Entry> WritingCommands()
    {
        foreach(var p in Assistant.Presets)
            yield return new("write:"+p.Id,Kind.Command,p.Name,p.Id,p.Id=="quick"?"Temporary chat":"AI prompt");
    }
}
public partial class Palette
{
    async Task OpenWriting(Entry entry)
    {
        if(entry.Id=="ai-tools"){Own(new ToolOptions());warmCatalog=null;UpdateResults();return;}
        if(entry.Id=="skill-results"){Own(new ReviewWindow("Daily skill results",app.DailyResults()));return;}
        if(entry.Id=="ai-settings"){Own(new AssistantOptions());warmCatalog=null;UpdateResults();return;}
        var target=previous;
        bool returnToSearch=IsVisible;
        if(returnToSearch && actionTarget!=null)Back();
        var editor=new WritingWindow(target,entry.Id=="ai-prompt"?"quick":entry.Target,entry.Id!="chat",entry.Id=="ai-prompt"?entry.Target:"");
        if(entry.Id.StartsWith("skill:") && app.Assistant.Skills.SingleOrDefault(s=>s.Id==entry.Target && s.Enabled) is Skill skill)
            editor.Loaded+=(_,_)=>editor.StartSkill(skill);
        modal=true;
        try
        {
            if(returnToSearch)Hide();
            editor.ShowDialog();
        }
        finally{modal=false;}
        if(app.Exiting)return;
        warmCatalog=null;
        if(editor.Insertion!=null)
        {
            Dismiss(false);
            await app.ClipboardService.Paste(Lumen.Windows.Clip.FromText(editor.Insertion),target);
        }
        else if(returnToSearch)
        {
            Position();Show();Activate();Input.Focus();UpdateResults();glass?.Show();
        }
        else if(Native.IsWindow(target))Native.SetForegroundWindow(target);
    }
}

public partial class WritingWindow:Window
{
    readonly App app=App.Current;
    readonly nint target;
    readonly CancellationTokenSource lifetime=new();
    readonly StudioFrame frame;
    readonly ActionShelf shelf;
    bool temporaryMode,secondReady;
    bool setupBusy;
    ModelTarget? otherSource,firstSource;
    CancellationTokenSource? running;
    ModelTarget[] ollama=[];
    Talk[] turns=[];
    string project="Personal",id=Guid.NewGuid().ToString("N"),context="";
    bool comparing;
    readonly bool appendToNote,returnToCommand;
    internal string? Insertion {get;private set;}
    internal WritingWindow(nint target,string preset="quick",bool temporary=true,string initial="",string attachment="",bool appendToNote=false,bool returnToCommand=false)
    {
        this.target=target;this.appendToNote=appendToNote;
        context=attachment;
        InitializeComponent();
        this.returnToCommand=returnToCommand;
        if(returnToCommand)Insert.Content="Use result…";
        else if(appendToNote)Insert.Content="Append…";
        var host=Host;Content=null;frame=new(this,host,true);shelf=new(this,host);
        Studio.Draggable(this,Toolbar);
        Title=Brand.Name+" · Writing";
        temporaryMode=temporary;
        Input.Text=initial;
        Input.TextChanged+=(_,_)=>Placeholder.Visibility=string.IsNullOrEmpty(Input.Text)?Visibility.Visible:Visibility.Collapsed;
        Placeholder.Visibility=initial==""?Visibility.Visible:Visibility.Collapsed;
        LoadPresets(preset);
        Model.SelectionChanged+=(_,_)=>{DestinationText();ShowOutput();};
        Other.SelectionChanged+=(_,_)=>ShowOutput();
        Reload();
        Loaded+=(_,_)=>{Input.Focus();Input.CaretIndex=Input.Text.Length;};
        SizeChanged+=(_,_)=>Selectors.MaxWidth=Math.Clamp(ActualWidth-350,144,355);
        Closed+=(_,_)=>{lifetime.Cancel();running?.Cancel();};
        Answer.TextChanged+=(_,_)=>ShowOutput();
        Refresh();
    }
    void LoadPresets(string id)
    {
        var items=Lumen.Core.Prompt.BuiltIn.Concat(app.Assistant.Presets).ToArray();
        Preset.ItemsSource=items;
        Preset.SelectedItem=items.FirstOrDefault(p=>p.Id==id)??items[0];
    }
    void Refresh()
    {
        Heading.Text=temporaryMode?"Quick AI":"AI Chat";
        Status.Text=temporaryMode?"Temporary · no saved chat or profile":"History encrypted on this PC";
        ShowOutput();
        ContextChip.Visibility=string.IsNullOrEmpty(context)?Visibility.Collapsed:Visibility.Visible;
        ContextChip.Content="Context · "+context.Length.ToString("N0");
        Project.Content=project;
        Project.Visibility=temporaryMode?Visibility.Collapsed:Visibility.Visible;
        DestinationText();
    }
    void Reload()
    {
        var existing=Model.SelectedItem as ModelTarget;
        var local=app.Models.Installed.Where(m=>m.Kind=="GGUF").Select(m=>new ModelTarget("gguf",m.Name,m.Id));
        var models=local.Concat(ollama).Concat(app.Config.Offline?[]:app.Assistant.Hosted).ToArray();
        Model.ItemsSource=models;Other.ItemsSource=models;
        Selectors.Visibility=models.Length>0?Visibility.Visible:Visibility.Collapsed;
        if(comparing && models.Length<2)CompareClick(this,new());
        Model.SelectedItem=existing!=null && models.Contains(existing)?existing:models.FirstOrDefault(m=>!m.Online);
        Other.SelectedItem=models.FirstOrDefault(m=>!m.Online && m!=Model.SelectedItem as ModelTarget);
        DestinationText();Refresh();
    }
    void DestinationText()
    {
        var model=Model.SelectedItem as ModelTarget;
        ChooseModel.Visibility=model==null?Visibility.Visible:Visibility.Collapsed;
        Destination.Text=model switch
        {
            null=>"No model selected",
            {Kind:"gguf"}=>app.Models.PreciseReplies?"On this PC  ·  Precise":"On this PC  ·  llama.cpp",
            {Kind:"ollama"}=>"On this PC  ·  Ollama on 127.0.0.1",
            _=>"Online  ·  May incur charges  ·  "+model.Address
        };
        var missingRuntime=model?.Kind=="gguf" && string.IsNullOrWhiteSpace(app.Models.Llama);
        bool needs=model==null || missingRuntime;
        Send.IsEnabled=!needs && running==null;
        Setup.Visibility=Answer.Text=="" && turns.Length==0 && running==null && !comparing?Visibility.Visible:Visibility.Collapsed;
        Transcript.Visibility=Setup.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
        SetupTitle.Text=model==null?"Connect a model":missingRuntime?"Set up llama.cpp":returnToCommand && context!=""?"Work with this result":temporaryMode?"Quick AI":"Start a conversation";
        SetupHint.Text=model==null?Model.Items.Count==0?"Run AI on this PC with a local model or connect to Ollama.":"Choose a model above. Online requests ask for approval.":
            missingRuntime?"This model needs the local llama.cpp runtime.":model.Online?"Review the destination before sending. Your provider may charge for usage.":"Your model runs on this PC. Press Ctrl + Enter to send.";
        if(!needs && returnToCommand && context!="")
            SetupHint.Text="Your command result is attached. Ask a question or choose a writing preset. Ctrl + R previews the request.";
        SetupButton.Visibility=needs?Visibility.Visible:Visibility.Collapsed;
        OllamaButton.Visibility=model==null?Visibility.Visible:Visibility.Collapsed;
    }
    void Back(object sender,RoutedEventArgs e)=>Close();
    void Keys(object sender,KeyEventArgs e)
    {
        if(shelf.Opened || e.Handled || e.Key==Key.ImeProcessed || Model.IsDropDownOpen || Other.IsDropDownOpen || Preset.IsDropDownOpen)return;
        if(Keyboard.Modifiers==ModifierKeys.Control)
        {
            RoutedEventHandler? action=e.Key switch{
                Key.K=>ActionClick,Key.T=>ToolClick,Key.H=>History,Key.N=>New,Key.O=>Attach,Key.R=>Review,Key.OemComma=>Options,
                Key.Enter=>Submit,_=>null};
            if(action!=null)
            {
                e.Handled=true;
                if(!e.IsRepeat && (running==null || e.Key==Key.K))action(this,new());
                return;
            }
        }
        if(e.Key==Key.Escape)
        {
            e.Handled=true;
            if(running!=null)running.Cancel();else Close();
        }
    }
    bool ShowChild(Window child){child.Owner=this;return child.ShowDialog()==true;}
    void ModelsClick(object sender,RoutedEventArgs e)
    {
        if(running!=null)return;
        ShowChild(new ModelsWindow());Reload();
    }
    void Options(object sender,RoutedEventArgs e)
    {
        if(running!=null)return;
        var dialog=new AssistantOptions();
        ShowChild(dialog);
        LoadPresets((Preset.SelectedItem as Lumen.Core.Prompt)?.Id??"quick");
        if(dialog.Ollama.Length!=0)ollama=dialog.Ollama;
        Reload();
    }
    async void OllamaClick(object sender,RoutedEventArgs e)
    {
        if(running!=null || setupBusy)return;
        setupBusy=true;OllamaButton.IsEnabled=false;
        try
        {
            Status.Text="Checking local Ollama…";
            ollama=await ChatClient.OllamaModels(lifetime.Token);
            if(lifetime.IsCancellationRequested)return;
            Reload();
            Status.Text=ollama.Length==0?"No installed local Ollama models.":"Loaded local model names.";
        }
        catch(Exception){Status.Text="Start Ollama on this PC and try again.";}
        finally{setupBusy=false;OllamaButton.IsEnabled=true;}
    }
    void CompareClick(object sender,RoutedEventArgs e)
    {
        if(running!=null)return;
        comparing=!comparing;
        Comparison.Visibility=comparing?Visibility.Visible:Visibility.Collapsed;
        OtherPane.Visibility=Comparison.Visibility;
        DestinationText();
        ComparisonColumn.Width=comparing?new(1,GridUnitType.Star):new(0);
    }
    bool swapping;
    async void UseOther(object sender,RoutedEventArgs e)
    {
        if(swapping || running!=null || OtherAnswer.Text=="" || !secondReady || Other.SelectedItem as ModelTarget!=otherSource || Model.SelectedItem as ModelTarget!=firstSource)return;
        swapping=true;UseCompared.IsEnabled=false;
        try
        {
            (Answer.Text,OtherAnswer.Text)=(OtherAnswer.Text,Answer.Text);
            (FirstLabel.Text,OtherLabel.Text)=(OtherLabel.Text,FirstLabel.Text);
            (firstSource,otherSource)=(otherSource,firstSource);
            Model.SelectedItem=firstSource;Other.SelectedItem=otherSource;
            if(turns.Length>0)turns[^1]=new("assistant",Answer.Text);
            await SaveChat(FirstLabel.Text);Status.Text="Using the compared answer for the next turn.";
        }
        catch(Exception){Status.Text="Couldn’t save the compared answer.";}
        finally{swapping=false;UseCompared.IsEnabled=true;}
    }
    void CancelRun(object sender,RoutedEventArgs e)=>running?.Cancel();
    void ProjectClick(object sender,RoutedEventArgs e)
    {
        if(running!=null)return;
        var dialog=new ProjectDialog(project);
        if(ShowChild(dialog)){project=dialog.Project;Refresh();if(turns.Length>0)SaveProject();}
    }
    void Previous(object sender,RoutedEventArgs e)=>ShowChild(new ReviewWindow("Conversation",Messages.Display(turns)));
    async void History(object sender,RoutedEventArgs e)
    {
        if(running!=null)return;
        if((Input.Text.Length>0 || context!="" || turns.Length>0 && temporaryMode) && !Confirm("Leave the current draft and open a saved chat?"))return;
        var history=new ChatHistory();
        if(!ShowChild(history) || history.Selected==null)return;
        try
        {
            var selected=await Task.Run(()=>app.Conversations.Open(history.Selected));
            if(lifetime.IsCancellationRequested)return;
            Start(false);
            turns=selected.Messages;id=selected.Id;project=selected.Project;
            Answer.Text=turns.LastOrDefault()?.Content??"";FirstLabel.Text=selected.Model;
            DrawConversation(turns.SkipLast(1));
            Refresh();
        }
        catch(Exception){Status.Text="Couldn’t open the saved chat.";}
    }
    void Start(bool temporary)
    {
        id=Guid.NewGuid().ToString("N");turns=[];context="";
        temporaryMode=temporary;
        secondReady=false;Earlier.Children.Clear();UseCompared.Visibility=Visibility.Collapsed;
        Input.Clear();Answer.Clear();OtherAnswer.Clear();FirstLabel.Text=OtherLabel.Text="";
        Refresh();Input.Focus();
    }
    void New(object sender,RoutedEventArgs e)
    {
        if(running!=null)return;
        if((Input.Text!="" || context!="" || turns.Length>0 && temporaryMode) && !Confirm("Start a new chat and discard the unsaved text?"))return;
        Start(temporaryMode);
    }
    bool Confirm(string s)=>MessageBox.Show(this,s,Title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    void ChangeMode()
    {
        if(turns.Length==0){temporaryMode=!temporaryMode;Refresh();return;}
        if(!Confirm("Start a fresh chat in this mode? Unsaved temporary text will be discarded."))return;
        Start(!temporaryMode);
    }
    void ContextClick(object sender,RoutedEventArgs e)
    {
        var edit=new ReviewWindow("Context",context,true);
        if(ShowChild(edit)){context=edit.Value;Refresh();}
    }
    async void Attach(object sender,RoutedEventArgs e)
    {
        if(running!=null)return;
        var picker=new AttachmentWindow(target);
        if(!ShowChild(picker) || picker.Kind==null)return;
        try
        {
            string text;
            if(picker.Kind is "region" or "screen")
            {
                try
                {
                    Opacity=0;frame.Suspend();
                    var image=await CaptureWindow.Grab(picker.Kind,target);
                    if(image==null)return;
                    text=Encoding.UTF8.GetString(await Task.Run(()=>MediaClient.Run("ocr",image,lifetime.Token)));
                }
                finally{Opacity=1;frame.Resume();Activate();}
            }
            else text=picker.Value;
            if(string.IsNullOrWhiteSpace(text)){Status.Text="No text was found.";return;}
            var review=new ReviewWindow("Review context",context==""?text:context+"\n\n"+text,true);
            if(ShowChild(review)){context=review.Value;Refresh();}
        }
        catch(Exception ex){Status.Text=ex.Message;}
    }
    async Task<Talk[]> Prepare()
    {
        bool temporary=temporaryMode;
        var preset=(Lumen.Core.Prompt)Preset.SelectedItem;
        string text=Input.Text;
        var memory=temporary?new MemoryProfile():await Task.Run(app.Conversations.Memory);
        return Messages.Prepare(preset,text,context,turns,memory,temporary);
    }
    async void Review(object sender,RoutedEventArgs e)
    {
        try {ShowChild(new ReviewWindow("Request preview",Messages.Display(await Prepare())));}
        catch(Exception ex){Status.Text=ex.Message;}
    }
    async void Copy(object sender,RoutedEventArgs e)
    {
        if(Answer.Text=="")return;
        try {await app.ClipboardService.Copy(Lumen.Windows.Clip.FromText(Answer.Text));Status.Text="Copied.";}
        catch(Exception){Status.Text="Clipboard unavailable.";}
    }
    void InsertClick(object sender,RoutedEventArgs e)
    {
        if(Answer.Text=="" || running!=null)return;
        var review=returnToCommand?new ReviewWindow("Use AI result",Answer.Text,true,"Use result","Return the reviewed text to the command output. This does not run the command again."):
              appendToNote?new ReviewWindow("Append to note",Answer.Text,true,"Append","The original note will stay intact. Review this text before adding it."):
            new ReviewWindow("Insert into previous app",Answer.Text,true,"Insert","This changes the clipboard and can replace selected text. Verify the receiving app.");
        if(ShowChild(review) && review.Value!=""){Insertion=review.Value;Close();}
    }
    async Task<string> Generate(ModelTarget selected,Talk[] request,TextBox display,bool approved,CancellationToken token)
    {
        var answer=new StringBuilder();
        var queue=new System.Collections.Concurrent.ConcurrentQueue<string>();
        void Flush()
        {
            var chunk=new StringBuilder();
            while(queue.TryDequeue(out var piece))chunk.Append(piece);
            if(chunk.Length>0){bool follow=Transcript.ScrollableHeight-Transcript.VerticalOffset<42;
                display.AppendText(chunk.ToString());if(follow)Transcript.ScrollToEnd();}
        }
        var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(40)};
        timer.Tick+=(_,_)=>Flush();timer.Start();
        try
        {
            Status.Text="Running "+selected.Name+"…";
            await Task.Run(async ()=>
            {
                await foreach(var piece in LocalInference.Stream(app.Root,app.Models,selected,request,app.Config.Offline,approved,token))
                {
                    token.ThrowIfCancellationRequested();
                    queue.Enqueue(piece);answer.Append(piece);
                }
            },token);
            token.ThrowIfCancellationRequested();
            return answer.ToString();
        }
        finally{timer.Stop();Flush();}
    }
    async void Submit(object sender,RoutedEventArgs e)
    {
        if(running!=null)return;
        if(setupBusy)return;
        if(Model.SelectedItem is not ModelTarget chosen){Status.Text="Choose a model first.";return;}
        if(chosen.Kind=="gguf" && app.Models.Llama==""){ModelsClick(this,new());return;}
        ModelTarget? second=comparing ? Other.SelectedItem as ModelTarget : null;
        if(comparing && (second==null || second==chosen)){Status.Text="Compare two different models.";return;}
        using var work=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token,app.CommandStop.Token);
        running=work;
        Abort.Visibility=Visibility.Visible;
        Send.Visibility=Visibility.Collapsed;
        Send.IsEnabled=Selectors.IsEnabled=Composer.IsEnabled=Insert.IsEnabled=InputTools.IsEnabled=Comparison.IsEnabled=false;
        try
        {
            var request=await Prepare();
            work.Token.ThrowIfCancellationRequested();
            var approvals=new HashSet<ModelTarget>();
            foreach(var m in new[]{chosen,second}.OfType<ModelTarget>().Where(m=>m.Online))
            {
                if(app.Config.Offline)throw new InvalidOperationException("Strict offline mode is on.");
                if(!ShowChild(new ReviewWindow("Approve hosted request",Messages.Display(request),false,"Send once",
                    m.Name+"   ·   "+m.Model+"\n"+m.Address+"\nThe provider will receive the request below and may charge your account.")))return;
                approvals.Add(m);
            }
            Setup.Visibility=Visibility.Collapsed;Transcript.Visibility=Visibility.Visible;
            secondReady=false;UseCompared.Visibility=Visibility.Collapsed;firstSource=chosen;otherSource=second;
            Answer.Clear();OtherAnswer.Clear();OtherLabel.Text="";
            DrawConversation([..turns,request[^1]]);
            FirstLabel.Text=chosen.Label;
            string value=await Generate(chosen,request,Answer,approvals.Contains(chosen),work.Token);
            turns=[..turns,request[^1],new("assistant",value)];
            await SaveChat(chosen.Label);
            Input.Clear();context="";Refresh();
            if(second!=null)
            {
                OtherLabel.Text=second.Label;
                await Generate(second,request,OtherAnswer,approvals.Contains(second),work.Token);
                secondReady=true;
                ShowOutput();
            }
            Status.Text=temporaryMode?"Finished  ·  Temporary chat":"Saved on this PC";
        }
        catch(OperationCanceledException){Status.Text=work.IsCancellationRequested?"Stopped.":"The request timed out.";}
        catch(Exception ex){Status.Text=work.IsCancellationRequested?"Stopped.":ex.Message;}
        finally
        {
            running=null;Abort.Visibility=Visibility.Collapsed;
            Send.Visibility=Visibility.Visible;
            Selectors.IsEnabled=Composer.IsEnabled=Insert.IsEnabled=InputTools.IsEnabled=Comparison.IsEnabled=true;
            ShowOutput();DestinationText();
            if(IsVisible)Input.Focus();
        }
    }
}
