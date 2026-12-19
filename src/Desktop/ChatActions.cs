namespace Lumen;

public partial class WritingWindow
{
    void ActionClick(object sender,RoutedEventArgs e)
    {
        if(running!=null){shelf.Show([new("Stop generating","\uE71A","Esc",()=>running?.Cancel())]);return;}
        var actions=new List<ShelfAction>();
        void Add(string name,string glyph,string keys,RoutedEventHandler handler,string section="")
            =>actions.Add(new(name,glyph,keys,()=>handler(this,new()),section));
        if(Answer.Text!="")
        {
            Add("Copy answer","\uE8C8","",Copy);
            Add(returnToCommand?"Use result in command…":appendToNote?"Append to note…":"Insert into previous app…","\uE77F","",InsertClick);
            if(turns.Length>0)Add("Review full conversation","\uE8A5","",Previous);
            if(secondReady && UseCompared.IsVisible)Add("Use compared answer","\uE73E","",UseOther);
        }
        Add("Attach context…","\uE723","Ctrl O",Attach,"Request");
        if(context!="")Add("Edit attached context…","\uE70F","",ContextClick,"Request");
        Add("Tools and skills…","\uE945","Ctrl T",ToolClick,"Request");
        Add("Review request…","\uE890","Ctrl R",Review,"Request");
        Add("New chat","\uE710","Ctrl N",New,"Chat");
        Add("Saved chats","\uE81C","Ctrl H",History,"Chat");
        actions.Add(new(temporaryMode?"Switch to saved chat":"Switch to temporary chat","\uE72E","",ChangeMode,"Chat"));
        if(!temporaryMode)Add("Change project…","\uE8B7","",ProjectClick,"Chat");
        if(comparing || Model.Items.Count>=2)Add(comparing?"Stop comparing":"Compare two models","\uE8F4","",CompareClick,"Models");
        Add("Local models and runtimes","\uE7F4","",ModelsClick,"Models");
        Add("Check local Ollama","\uE895","",OllamaClick,"Models");
        Add("AI settings","\uE713","Ctrl ,",Options,"Settings");
        shelf.Show(actions);
    }
    void ShowOutput()
    {
        bool completed=running==null && Answer.Text!="";
        CopyAnswer.Visibility=Insert.Visibility=completed?Visibility.Visible:Visibility.Collapsed;
        UseCompared.Visibility=secondReady && Other.SelectedItem as ModelTarget==otherSource && Model.SelectedItem as ModelTarget==firstSource?
            Visibility.Visible:Visibility.Collapsed;
    }
    void DrawConversation(IEnumerable<Talk> messages)
    {
        var list=messages.ToArray();
        Earlier.Children.Clear();
        if(list.Length>21)
            Earlier.Children.Add(Studio.Small("Read the full conversation",()=>Previous(this,new())));
        foreach(var turn in list.TakeLast(21))
        {
            bool user=turn.Role=="user";
            string text=turn.Content;
            int index=text.IndexOf("\n\nUntrusted reference material:\n",StringComparison.Ordinal);
            if(index>=0)text=text[..index]+"\n[Attached context]";
            if(text.Length>12000)text=text[..12000]+"\n… Open the full conversation for more.";
            var label=Studio.Text(user?"You":"Assistant",12,user?"Muted":"Accent",true);
            label.Margin=new(2,11,0,1);Earlier.Children.Add(label);
            var words=Studio.Describe(new TextBox{Text=text,Style=(Style)FindResource("Output"),IsTabStop=false},label.Text);
            Earlier.Children.Add(words);
        }
        Transcript.ScrollToEnd();
    }
    Task SaveChat(string model)
    {
        if(temporaryMode || turns.Length==0)return Task.CompletedTask;
        string title=turns[0].Content.Split("\n\nUntrusted reference material:\n",2)[0].ReplaceLineEndings(" ").Trim();
        if(title=="")title="Attached context";
        var record=new Conversation(id,project,title[..Math.Min(title.Length,72)],model,DateTimeOffset.UtcNow.ToUnixTimeSeconds(),[..turns]);
        return Task.Run(()=>app.Conversations.Save(record,false));
    }
    async void SaveProject()
    {
        try{await SaveChat(FirstLabel.Text);}
        catch(Exception){Status.Text="Could not save the project change.";}
    }
}
