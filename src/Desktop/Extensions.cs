using System.Text.Json;
using System.Text;
using System.Security.Cryptography;

namespace Lumen;

public partial class App
{
    internal Library Commands=new();
    internal CancellationTokenSource CommandStop=new();
    string CommandFile=>Path.Combine(Root,"commands.json");
    internal void LoadCommands(bool safe)
    {
        try
        {
            var saved=Disk.Load<Library>(CommandFile,allowBackup:false);
            if(saved==null && File.Exists(CommandFile+".bak")){safe=true;saved=Disk.Load<Library>(CommandFile+".bak",allowBackup:false);}
            if(saved==null && File.Exists(CommandFile))safe=true;
            Commands=saved??new();
            Commands.Validate();
            if(safe) Commands=Commands with {SafeMode=true};
        }
        catch(Exception) {Commands=new(){SafeMode=true};}
    }
    readonly SemaphoreSlim commandWrite=new(1,1);
    int safetyRevision;

    internal void CheckCommandSession(Library reviewed,bool offline)
    {
        if(Exiting || Commands.SafeMode || CommandStop.IsCancellationRequested)
            throw new InvalidOperationException("Safe mode is on. Commands are paused.");
        if(!ReferenceEquals(reviewed,Commands) || offline!=Config.Offline)
            throw new InvalidOperationException("Settings changed. Reopen this command before running it.");
    }
    void UseCommands(Library next)
    {
        var old=CommandStop;
        CommandStop=new();
        try{old.Cancel();}catch{}
        Commands=next;ResetToolSession();
    }
    async Task StoreCommands(Library next,int revision)
    {
        await Task.Run(()=>{next.Validate();Disk.Save(CommandFile,next);});
        if(Exiting)return;
        // A tray pause takes effect immediately, including while an install is finishing.
        if(revision!=safetyRevision && Commands.SafeMode)next=next with{SafeMode=true};
        UseCommands(next);Register();Palette.UpdateResults();
    }
    internal async Task SaveCommands(Library next)
    {
        if(!await commandWrite.WaitAsync(0))throw new InvalidOperationException("Another change is finishing. Try again.");
        try{await StoreCommands(next with{SafeMode=Commands.SafeMode},safetyRevision);}
        finally{commandWrite.Release();}
    }
    internal async Task SetCommandSafety(bool pause)
    {
        int revision=++safetyRevision;
        if(pause)
        {
            CommandStop.Cancel();
            Commands=Commands with{SafeMode=true};
            ResetToolSession();Register();Palette.UpdateResults();
        }
        await commandWrite.WaitAsync();
        try
        {
            if(revision==safetyRevision && !Exiting)
                await StoreCommands(Commands with{SafeMode=pause},revision);
        }
        finally{commandWrite.Release();}
    }
    internal async void DisableCommands()
    {
        try {await SetCommandSafety(true);Notify("Safe mode is on. Re-enable commands in Settings → Extensions.");}
        catch(Exception){Notify("Extensions paused for this session. The change could not be saved.");}
    }
}
public partial class Palette
{
    async Task RunExtension(Entry entry)
    {
        if(entry.Id is "run-command" or "extensions")
        {
            var manager=new ExtensionsWindow(entry.Id=="run-command");
            Own(manager);warmCatalog=null;
            if(actionTarget!=null)Back();else UpdateResults();
            if(manager.Chosen==null)return;
            entry=manager.Chosen;
        }
        var target=previous;
        var form=new CommandWindow(entry,target!=0);
        if(Own(form) && form.InsertText is string text)
        {
            Dismiss(false);
            await app.ClipboardService.Paste(Lumen.Windows.Clip.FromText(text),target);
        }
        else if(IsVisible) {if(actionTarget!=null)Back();else UpdateResults();}
    }
}

public class FormWindow(string name,double width=546):ToolWindow(name,width)
{
    protected Func<Dictionary<string,string>> Inputs(Argument[] args,Dictionary<string,string>? defaults=null)
    {
        var values=new Dictionary<string,Func<string>>();
        foreach(var field in args)
        {
            string label=field.Label+(field.Required?" *":"");
            var initial=defaults?.GetValueOrDefault(field.Name)??field.Default;
            if(field.Type=="choice")
            {
                var combo=Choose(label,field.Options!,initial);
                values[field.Name]=()=>(string)combo.SelectedItem;
            }
            else if(field.Type=="flag")
            {
                var flag=Toggle(label,initial.Equals("true",StringComparison.OrdinalIgnoreCase));
                values[field.Name]=()=>flag.IsChecked==true?"true":"false";
            }
            else
            {
                var edit=Field(label,initial);
                values[field.Name]=()=>edit.Text;
                if(field.Type=="file")Bar(Button("Choose file…",()=>{string file=PickFile(this,"File|*.*");if(file!="")edit.Text=file;}));
            }
        }
        return ()=>Manifest.Read(args,values.ToDictionary(x=>x.Key,x=>x.Value()));
    }
}
public sealed class CommandWindow:FormWindow
{
    public string? InsertText {get;private set;}
    CancellationTokenSource? current;
    internal static WritingWindow ForReview(string text)=>new(0,temporary:true,attachment:text,returnToCommand:true);
    public CommandWindow(Entry entry,bool canPaste=false):base(entry.Title,570)
    {
        var lib=AppState.Commands;
        bool offline=AppState.Config.Offline;
        Workflow? chain=entry.Id.StartsWith("chain:")?lib.Workflows.Single(x=>x.Id==entry.Target && x.Enabled):null;
        (Addon addon,AddonCommand command)? selected=chain==null?lib.Resolve(entry.Target,offline):null;
        var addon=selected?.addon;
        var command=selected?.command;
        Text(command!=null ? $"{addon!.Package.Name}  ·  {command.Runtime}  ·  {command.Timeout}s timeout":"Workflow  ·  "+chain!.Steps.Length+" steps");
        Text("Trusted code runs with your Windows account’s access. It can read local data and use the network. Verify the command and its inputs.");
        var read=Inputs(command?.Inputs??chain!.Inputs);
        var results=new ListBox{Height=124,DisplayMemberPath=nameof(ChoiceItem.Display),Visibility=Visibility.Collapsed};
        var output=new TextBox{MinLines=4,MaxLines=8,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,IsReadOnly=true};
        var actions=command?.Actions??["copy"];
        string value="";
        string Preview()
        {
            var input=read();
            if(chain!=null)return chain.Preview(lib,input,offline);
            return $"{addon!.Package.Id}/{command!.Id}   ·   {command.File}\nEnvironment: {(addon.InheritEnvironment?"inherited":"minimal")}\nArguments: "+JsonSerializer.Serialize(input);
        }
        var ask=Button("Ask AI…",()=>{
            if(current!=null || string.IsNullOrWhiteSpace(value))return;
            var review=new ReviewWindow("Review command result",value,true,"Open Quick AI",
                "Remove private data. This becomes editable context in a temporary chat. You decide when to send."){Owner=this};
            if(review.ShowDialog()!=true || string.IsNullOrWhiteSpace(review.Value))return;
            var chat=ForReview(review.Value);chat.Owner=this;chat.ShowDialog();
            if(chat.Insertion is string replacement)
            {
                results.SelectedIndex=-1;
                output.Text=value=replacement;
                Feedback.Text="Using reviewed AI result.";
            }
        });
        List<Button> buttons=[ask];
        void SyncOutput()
        {
            foreach(var button in buttons)button.IsEnabled=!string.IsNullOrWhiteSpace(value);
        }
        void Clear(){results.Visibility=Visibility.Collapsed;results.ItemsSource=null;value="";output.Clear();SyncOutput();}
        var stop=Button("Stop",()=>current?.Cancel());
        stop.Visibility=Visibility.Collapsed;
        var run=Make("Run",async ()=>
        {
            if(current!=null)return;
            var input=read();
            if(chain!=null)
            {
                string plan=chain.Preview(lib,input,offline);
                if(!new CommandReview(plan){Owner=this}.ShowDialog().GetValueOrDefault())return;
            }
            AppState.CheckCommandSession(lib,offline);
            Clear();
            using var guard=CancellationTokenSource.CreateLinkedTokenSource(Stop.Token,AppState.CommandStop.Token);
            current=guard;stop.Visibility=Visibility.Visible;
            Feedback.Text="Running…";
            try
            {
                Task<CommandResult> Invoke(Addon a,AddonCommand c,Dictionary<string,string> data,CancellationToken t)=>
                    CommandHost.Invoke(AppState.Root,a,c,data,offline,t);
                var result=chain!=null ? await chain.Execute(lib,input,offline,Invoke,guard.Token,new Progress<string>(s=>Feedback.Text=s+"…"))
                    : await Invoke(addon!,command!,input,guard.Token);
                guard.Token.ThrowIfCancellationRequested();
                output.Text=value=result.Text;
                if(result.Items is {Length:>0})
                {
                    results.Visibility=Visibility.Visible;
                    results.ItemsSource=result.Items;
                    results.SelectedIndex=0;
                }
                SyncOutput();Feedback.Text="Finished.";
            }
            finally{current=null;stop.Visibility=Visibility.Collapsed;}
        });
        run.IsDefault=true;
        MoreActions(Button("Dry run",()=>{if(current==null){Clear();output.Text=Preview();Feedback.Text="Preview only. Nothing ran.";}}));
        Add(results);
        Add(output,"Output");
        results.SelectionChanged+=(_,_)=>{if(results.SelectedItem is ChoiceItem chosen)output.Text=value=chosen.Value;};
        
        if(actions.Contains("copy"))buttons.Add(Make("Copy",async ()=>
        {
            if(value=="")throw new InvalidOperationException("Run the command first.");
            await AppState.ClipboardService.Copy(Lumen.Windows.Clip.FromText(value));Feedback.Text="Copied.";
        }));
        if(canPaste && actions.Contains("paste"))buttons.Add(Button("Paste to previous app",()=>
        {
            if(value=="")throw new InvalidOperationException("Run the command first.");
            InsertText=value;DialogResult=true;
        }));
        if(buttons.Count>2)MoreActions(buttons[2]);
        var footer=Add(new WrapPanel{Margin=new(0,14,0,0),HorizontalAlignment=HorizontalAlignment.Right});
        foreach(var button in buttons.Take(2).Reverse().Append(stop).Append(run))
        {
            button.FontSize=13;button.Margin=new(7,0,0,0);footer.Children.Add(button);
        }
        SyncOutput();
        results.SelectionChanged+=(_,_)=>SyncOutput();
        Finish();
    }
}
public sealed class CommandReview:ToolWindow
{
    public CommandReview(string plan):base("Review workflow",550)
    {
        Text("These trusted commands can act as your Windows user. The steps below run in order.");
        Field("Planned steps",plan,11).IsReadOnly=true;
        Bar(Button("Cancel",Close),Button("Run workflow",()=>DialogResult=true));Finish();
    }
}
