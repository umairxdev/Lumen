namespace Lumen;

internal sealed class AssistantOptions:ToolWindow
{
    internal ModelTarget[] Ollama=[];
    public AssistantOptions():base("AI settings",504)
    {
        var local=Studio.Group(Form,"On this PC");
        Studio.Link(local,"Local models","\uE7F4",()=>new ModelsWindow{Owner=this}.ShowDialog());
        Studio.Link(local,"Check local Ollama","\uE895",async ()=>{
            try
            {
                Feedback.Text="Checking 127.0.0.1…";
                Ollama=await ChatClient.OllamaModels(Stop.Token);
                Feedback.Text=Ollama.Length==0?"No local models found.":string.Join("   ·   ",Ollama.Select(x=>x.Name));
            }
            catch(Exception){Feedback.Text="Start Ollama locally and try again.";}
        });
        var options=Studio.Group(Form,"Writing");
        Studio.Link(options,"Personal context","\uE77B",()=>new MemoryWindow{Owner=this}.ShowDialog());
        Studio.Link(options,"Prompt library","\uE8D2",()=>new PromptLibrary{Owner=this}.ShowDialog());
        Studio.Link(options,"Tools and skills","\uE945",()=>new ToolOptions{Owner=this}.ShowDialog());
        var online=Studio.Group(Form,"Optional providers",AppState.Config.Offline?"Strict offline mode is on. Hosted models are hidden in chat.":"You review each online request. Providers may charge your account.");
        Studio.Link(online,"Hosted models","\uE753",()=>new ModelProviders{Owner=this}.ShowDialog());
        Finish();
    }
}
internal sealed class PromptLibrary:ToolWindow
{
    public PromptLibrary():base("Prompt library",520)
    {
        var list=Add(new ListBox{Height=152,DisplayMemberPath=nameof(Prompt.Name),Style=(Style)FindResource("QuietList")});
        Studio.Describe(list,"Prompts");
        var name=Field("Command name");var instruction=Field("Instructions","",5);
        Prompt? Current()=>list.SelectedItem as Prompt;
        void Refresh()
        {
            list.ItemsSource=Prompt.BuiltIn.Concat(AppState.Assistant.Presets).ToArray();list.SelectedIndex=-1;
            name.Clear();instruction.Clear();
        }
        Refresh();
        var save=Make("Save prompt",async ()=>{
            var settings=AppState.Assistant;
            var id=Current() is Prompt original && settings.Presets.Contains(original)?original.Id:"p"+Guid.NewGuid().ToString("N");
            var item=new Prompt(id,name.Text.Trim(),instruction.Text.Trim());
            if(!Manifest.Title(item.Name) || item.Instruction.Length is 0 or >32768 ||
                Prompt.BuiltIn.Concat(settings.Presets).Any(p=>p.Id!=id && string.Equals(p.Name,item.Name,StringComparison.OrdinalIgnoreCase)))
                throw new FormatException("Give the prompt a unique name and instructions.");
            await AppState.SaveAssistant(settings with {Presets=[..settings.Presets.Where(p=>p.Id!=id),item]});
            Refresh();Feedback.Text="Saved. Search by name in the launcher.";
        });
        list.SelectionChanged+=(_,_)=>{
            var p=Current();name.Text=p?.Name??"";instruction.Text=p?.Instruction??"";
            save.Content=p!=null && Prompt.BuiltIn.Contains(p)?"Save a copy":"Save prompt";
        };
        Bar(save,Button("New",()=>{list.SelectedIndex=-1;name.Clear();instruction.Clear();name.Focus();}),Make("Delete prompt…",async ()=>{
            var p=Current();var settings=AppState.Assistant;
            if(p==null || !settings.Presets.Contains(p)){Feedback.Text="Choose a custom prompt.";return;}
            if(MessageBox.Show(this,"Delete “"+p.Name+"”?",Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            await AppState.SaveAssistant(settings with {Presets=[..settings.Presets.Where(x=>x.Id!=p.Id)]});
            Refresh();
        }));
        Finish();
    }
}

internal sealed class ModelProviders:ToolWindow
{
    public ModelProviders():base("Hosted models",515)
    {
        var list=Add(new ListBox{Height=97,DisplayMemberPath=nameof(ModelTarget.Label),Style=(Style)FindResource("QuietList")});
        Studio.Describe(list,"Providers");
        var kind=Choose("Connection",["Hosted","Custom"]);
        var name=Field("Display name");var model=Field("Model ID");var url=Field("Full HTTPS chat completions URL");
        var key=Add(new PasswordBox{Padding=new(8,6,8,6),MaxLength=1200},"API key · leave empty to keep the key for this endpoint");
        key.SetResourceReference(BackgroundProperty,"Key");key.SetResourceReference(ForegroundProperty,"Ink");key.SetResourceReference(BorderBrushProperty,"Rule");
        Text("Models at the same URL share a Windows Credential Manager entry. Saving these details makes no request.");
        void Refresh()
        {
            list.ItemsSource=AppState.Assistant.Hosted;list.SelectedIndex=-1;
            name.Clear();model.Clear();url.Clear();key.Clear();
        }
        Refresh();
        list.SelectionChanged+=(_,_)=>{
            var row=list.SelectedItem as ModelTarget;
            kind.SelectedIndex=row?.Kind=="custom"?1:0;name.Text=row?.Name??"";model.Text=row?.Model??"";url.Text=row?.Address??"";key.Clear();
        };
        async Task Store(ModelTarget? item)
        {
            var old=list.SelectedItem as ModelTarget;
            var settings=AppState.Assistant;
            var remaining=settings.Hosted.Where(t=>t!=old).ToList();
            if(item!=null)
            {
                var uri=item.Endpoint(false,true);
                if(!Manifest.Title(item.Name) || remaining.Any(t=>string.Equals(t.Name,item.Name,StringComparison.OrdinalIgnoreCase)))throw new FormatException("Enter a unique display name.");
                if(key.Password.Length>0)
                {
                    string secret=key.Password;key.Clear();
                    await Task.Run(()=>Credentials.Set(uri,secret));
                }
                remaining.Add(item);
            }
            await AppState.SaveAssistant(settings with {Hosted=remaining.ToArray()});
            Refresh();
            if(old!=null && Uri.TryCreate(old.Address,UriKind.Absolute,out var previous) && !remaining.Any(x=>Uri.TryCreate(x.Address,UriKind.Absolute,out var u) && u==previous))
                await Task.Run(()=>Credentials.Set(previous,""));
            Feedback.Text=item==null?"Model removed.":"Model saved.";
        }
        var save=Make("Save model",()=>Store(new ModelTarget(kind.SelectedIndex==0?"hosted":"custom",name.Text.Trim(),model.Text.Trim(),url.Text.Trim())));
        Bar(save,Button("New",()=>{Refresh();name.Focus();}),Make("Remove model…",async ()=>{
            if(list.SelectedItem==null || MessageBox.Show(this,"Remove this model and its key if unused?",Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            await Store(null);
        }));
        Finish();
    }
}
