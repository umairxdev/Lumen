using System.Text;
using Microsoft.Win32;

namespace Lumen;

internal sealed class ReviewWindow:ToolWindow
{
    readonly TextBox text;
    internal string Value=>text.Text;
    public ReviewWindow(string title,string value,bool edit=false,string? accept=null,string? hint=null):base(title,594)
    {
        if(hint!=null)Text(hint);
        text=Field(edit?"Review and edit":"Content",value,12);
        text.IsReadOnly=!edit;
        if(edit || accept!=null)
            Bar(Button("Cancel",Close),Button(accept??"Use context",()=>DialogResult=true));
        else Bar(Button("Done",Close));
        Finish();
        Loaded+=(_,_)=>text.Focus();
    }
}

internal sealed class ProjectDialog:ToolWindow
{
    internal string Project {get;private set;}="";
    public ProjectDialog(string initial):base("Chat project",414)
    {
        var name=Field("Group this chat under",initial);
        name.MaxLength=80;
        var save=Button("Use project",()=>{
            if(!Manifest.Title(name.Text.Trim())){Feedback.Text="Enter a short name.";return;}
            Project=name.Text.Trim();DialogResult=true;
        });
        save.IsDefault=true;
        Bar(Button("Cancel",Close),save);
        Finish();
        Loaded+=(_,_)=>{name.Focus();name.SelectAll();};
    }
}

internal sealed class AttachmentWindow:ToolWindow
{
    internal string? Kind;
    internal string Value="";
    public AttachmentWindow(nint target):base("Attach context",410)
    {
        var data=Studio.Group(Form,"Text");
        void Accept(string kind,string value=""){if(!IsVisible)return;Kind=kind;Value=value;DialogResult=true;}
        async void Read(Func<Task<string>> action)
        {
            try
            {
                Form.IsEnabled=false;
                var value=await action();
                if(string.IsNullOrWhiteSpace(value)){Feedback.Text="No text selected.";return;}
                Accept("text",value);
            }
            catch(OperationCanceledException){}
            catch(Exception e){Feedback.Text=e.Message;}
            finally{Form.IsEnabled=true;}
        }
        Studio.Link(data,"Text file…","\uE8A5",()=>{
            var file=PickFile(this,"Text documents|*.txt;*.md;*.csv;*.json;*.xml;*.html;*.cs;*.js;*.py|All files|*.*");
            if(file!="")Read(async ()=>new UTF8Encoding(false,true).GetString(await MediaClient.Read(file,1048576,Stop.Token)));
        },"UTF-8");
        Studio.Link(data,"Clipboard text","\uE77F",()=>Read(AppState.ClipboardService.ReadText));
        Studio.Link(data,"Selected text","\uE8E9",()=>Read(()=>SelectionText.Read(this,target)));
        Studio.Link(data,"Choose note…","\uE70B",()=>{
            var notes=new NotesWindow{Owner=this};
            if(notes.ShowDialog()==true && notes.Chosen is { } id)Read(()=>Task.Run(()=>AppState.Book.Value.Get(id)?.Body??""));
        });
        var capture=Studio.Group(Form,"Read text on screen","One capture only. Review and edit the text before attaching it.");
        Studio.Link(capture,"Select a region","\uE7C9",()=>Accept("region"));
        Studio.Link(capture,"Entire screen","\uE7F4",()=>Accept("screen"));
        Finish();
    }
}

internal sealed class MemoryWindow:ToolWindow
{
    public MemoryWindow():base("Personal context",490)
    {
        var enable=Toggle("Include in saved chats",false);
        Text("Stored with Windows account encryption. Temporary chats never include these details.");
        var profile=Field("About you","",3);
        var notes=Field("Things to remember","",5);
        var save=Make("Save",async ()=>{
            var memory=new MemoryProfile(enable.IsChecked==true,profile.Text,notes.Text);
            await Task.Run(()=>AppState.Conversations.Remember(memory));
            if(IsVisible)Close();
        });
        Bar(Button("Cancel",Close),save,Make("Import notes…",async ()=>{
            var path=PickFile(this,"Text file|*.txt;*.md");
            if(path!="")notes.Text=new UTF8Encoding(false,true).GetString(await MediaClient.Read(path,1048576,Stop.Token));
        }),Make("Export as plain text…",async ()=>{
            var file=new SaveFileDialog{Filter="Plain text|*.txt",FileName="Personal context.txt"};
            if(file.ShowDialog(this)==true)await File.WriteAllTextAsync(file.FileName,profile.Text+"\n\n"+notes.Text);
        }),Make("Delete personal context…",async ()=>{
            if(MessageBox.Show(this,"Delete your saved profile and remembered details?",Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            await Task.Run(()=>AppState.Conversations.Remember(null));
            if(IsVisible)Close();
        }));
        Finish();
        Form.IsEnabled=false;
        Loaded+=async (_,_)=>{
            try
            {
                var value=await Task.Run(AppState.Conversations.Memory);
                enable.IsChecked=value.Enabled;profile.Text=value.Profile;notes.Text=value.Notes;Form.IsEnabled=true;
            }
            catch(Exception){Feedback.Text="Could not decrypt the saved profile.";}
        };
    }
}

internal sealed class ChatHistory:ToolWindow
{
    internal string? Selected;
    public ChatHistory():base("Saved chats",512)
    {
        var field=Add(Studio.Search(out var search,"Search projects and chats"));
        var list=Add(new ListBox {DisplayMemberPath=nameof(Conversation.Label),Height=272,Margin=new(0,9,0,0),Style=(Style)FindResource("QuietList")});
        Studio.Describe(list,"Saved chats");
        List<Conversation> chats=[];
        void Refresh()
        {
            list.ItemsSource=chats.Where(c=>c.Label.Contains(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray();
            if(list.Items.Count>0)list.SelectedIndex=0;
        }
        void Open(){if(list.SelectedItem is Conversation row){Selected=row.Id;DialogResult=true;}}
        var open=Button("Open",Open);open.IsDefault=true;
        Bar(open,Make("Export plain text…",async ()=>{
            if(list.SelectedItem is not Conversation row)return;
            var file=new SaveFileDialog{Filter="Plain text|*.txt",FileName="Chat.txt"};
            if(file.ShowDialog(this)==true)
            {
                var msg=await Task.Run(()=>AppState.Conversations.Open(row.Id));
                await File.WriteAllTextAsync(file.FileName,Messages.Display(msg.Messages));
            }
        }),Make("Delete chat…",async ()=>{
            if(list.SelectedItem is not Conversation row || MessageBox.Show(this,"Delete this saved chat?",Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            await Task.Run(()=>AppState.Conversations.Remove(row.Id));chats.Remove(row);Refresh();
        }));
        list.MouseDoubleClick+=(_,_)=>Open();
        search.TextChanged+=(_,_)=>Refresh();
        Loaded+=async (_,_)=>{
            search.Focus();
            try
            {
                var result=await Task.Run(()=>AppState.Conversations.List(Stop.Token));
                chats=result.Rows;Refresh();
                Feedback.Text=result.Failed>0?$"{result.Failed} chats could not be read.":chats.Count==0?"No saved conversations yet.":"";
            }
            catch(Exception){Feedback.Text="Couldn’t open saved chats.";}
        };
        Finish();
    }
}
