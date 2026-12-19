namespace Lumen;

public partial class Palette
{
    async Task ChatGallery()
    {
        if(app.Root==Brand.Home || !Path.GetFileName(app.Root).StartsWith("gallery",StringComparison.OrdinalIgnoreCase))return;
        string? fixture=Environment.GetEnvironmentVariable("LUMEN_TEST_CHAT_PACKAGE");
        if(fixture==null)return;
        var previous=app.Models;
        var config=app.Config;
        var model=await Task.Run(async ()=>{
            var source=ModelStore.Options.Single(x=>x.Name.StartsWith("SmolLM",StringComparison.Ordinal));
            await using var data=File.OpenRead(Path.Combine(fixture,"smol.gguf"));
            return await ModelStore.Import(app.Root,source.Name,source.Kind,source.License,data,data.Length,source.Sha256,null,default);
        });
        string runtime=await Task.Run(async ()=>{
            await using var zip=File.OpenRead(Path.Combine(fixture,"llama.zip"));
            return await EnginePackages.Import(app.Root,EnginePackages.Llama,zip,null,default);
        });
        try
        {
            app.Config=config with{Offline=true};
            app.Models=previous with{Installed=[model],Llama=runtime,PreciseReplies=true};
            var window=CommandWindow.ForReview("Mars is known as the Red Planet.");
            window.Owner=this;window.Show();
            try{await window.VerifyGallery(app.Root);}
            finally{window.Close();await window.WaitForShutdown();}
        }
        finally
        {
            app.Config=config;app.Models=previous;
            await Task.Run(()=>{EnginePackages.Remove(app.Root,runtime,EnginePackages.Llama);ModelStore.Remove(app.Root,model);});
        }
    }
}
public partial class WritingWindow
{
    internal async Task WaitForShutdown()
    {
        for(int i=0;running!=null && i<240;i++)await Task.Delay(50);
        if(running!=null)throw new TimeoutException("Inference is still shutting down.");
    }
    internal async Task VerifyGallery(string root)
    {
        if(!app.Config.Offline || Model.SelectedItem is not ModelTarget {Kind:"gguf"})throw new Exception("Invalid chat fixture.");
        var checks=new List<string>();
        async Task SubmitFixture(string text)
        {
            int count=turns.Length;
            Input.Text=text;
            Submit(this,new());
            if(running==null || Abort.Visibility!=Visibility.Visible)throw new Exception("Chat did not enter streaming state.");
            for(int i=0;i<6000 && running!=null;i++)await Task.Delay(50);
            if(running!=null || Answer.Text.Length==0 || turns.Length!=count+2 || !CopyAnswer.IsVisible)
                throw new Exception("Chat response failed. "+Status.Text);
        }
        if(!temporaryMode || !returnToCommand || context!="Mars is known as the Red Planet." ||
           turns.Length!=0 || running!=null || !ContextChip.IsVisible)throw new Exception("Extension result sent before approval.");
        checks.Add("PASS reviewed command result opens as unsent temporary context");
        await Palette.DrawSurface(this,"AI-Extension",root);
        string temp=id;
        await SubmitFixture("Answer in a single word. Which planet is known as the Red Planet?");
        bool saved=await Task.Run(()=>app.Conversations.List(default).Rows.Any(c=>c.Id==temp));
        if(saved)throw new Exception("Temporary chat persisted.");
        checks.Add("PASS real local temporary completion without saved conversation");
        Start(false);
        await SubmitFixture("Suggest a short title for a design meeting. Output only the title.");
        await SubmitFixture("Make the title shorter.");
        var chat=await Task.Run(()=>app.Conversations.Open(id));
        if(chat.Messages.Length!=4 || Earlier.Children.Count!=6)throw new Exception("Chat history mismatch.");
        checks.Add("PASS two saved local turns and inline conversation");
        await Palette.DrawSurface(this,"AI-Chat",root);
        ActionClick(this,new());
        if(!shelf.Opened || shelf.ItemCount<8)throw new Exception("Chat actions.");
        await Palette.DrawSurface(this,"AI-Actions",root);shelf.Hide();
        checks.Add("PASS contextual chat actions");
        await CheckTools(root,checks,SubmitFixture);
        await File.WriteAllLinesAsync(Path.Combine(root,"chat-checks.txt"),checks);
    }
}
