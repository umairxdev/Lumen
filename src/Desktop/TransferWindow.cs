using Lumen.Windows;
using Microsoft.Win32;

namespace Lumen;

internal enum TransferMode { Backup, Import, Share, Recovery, Folder }

internal sealed class TransferWindow:ToolWindow
{
    readonly TransferMode mode;
    readonly PasswordBox password=new(){MaxLength=1024},confirm=new(){MaxLength=1024};
    readonly Button submit;
    readonly TextBlock location=Studio.Text("",12,"Muted");
    readonly StackPanel secrets=new();
    readonly ListBox items=new(){Height=240};
    string path="";
    ShareChoice[] choices=[];
    bool committing;
    internal bool Warning;
    internal string Message="";
    sealed record RecoveryFile(string File,string Label,bool Partial);
    public sealed record ShareChoice(ExchangeItem Item,string Title,string Group)
    {
        public bool Include {get;set;}
    }

    internal TransferWindow(TransferMode mode):base(mode switch{
        TransferMode.Backup=>"Create encrypted backup",TransferMode.Import=>"Import data",
        TransferMode.Share=>"Create a community pack",TransferMode.Folder=>"Sync with a folder",_=>"Recovery copies"},524)
    {
        this.mode=mode;
        items.Style=(Style)FindResource("QuietList");
        location.TextWrapping=TextWrapping.Wrap;location.Margin=new(3,6,3,7);
        var desc=mode switch{
            TransferMode.Backup=>"Save your settings, themes, aliases, notes, snippets, links, layouts, prompts, dictation styles and workflows. Store the passphrase separately. It can’t be reset.",
            TransferMode.Import=>"Review changes before saving. Existing content stays available in recovery copies.",
            TransferMode.Folder=>"Choose a dedicated local folder. Enter the same passphrase on each device. Sync runs only when you approve it.",
            TransferMode.Recovery=>"Recovery copies are protected by this Windows account. Preview a previous profile or recover conflicting values.",
            _=>"Anyone with the file can read the selected items. Review text, links and workflow arguments for private information before sharing."};
        Text(desc);
        if(mode is TransferMode.Import or TransferMode.Folder)
        {
            var browse=Studio.Group(Form);
            Studio.Link(browse,mode==TransferMode.Folder?"Choose folder…":"Choose backup or pack…","\uE8B7",Pick);
            Add(location);
        }
        if(mode is TransferMode.Share or TransferMode.Recovery)
        {
            if(mode==TransferMode.Share)
            {
                var box=Studio.Search(out var search,"Filter by name or category");
                box.Margin=new(0,8,0,6);Add(box);
                search.TextChanged+=(_,_)=>Filter(search.Text);
                items.ItemTemplate=(DataTemplate)FindResource("ShareChoice");
                items.PreviewKeyDown+=(_,e)=>{
                    if(e.Key!=Key.Space || items.SelectedItem is not ShareChoice choice || Keyboard.FocusedElement is CheckBox)return;
                    e.Handled=true;choice.Include=!choice.Include;items.Items.Refresh();
                };
            }
            else items.DisplayMemberPath=nameof(RecoveryFile.Label);
            Add(Studio.Describe(items,mode==TransferMode.Share?"Items to share":"Local recovery copies"));
        }
        if(mode is TransferMode.Backup or TransferMode.Folder or TransferMode.Import)
        {
            secrets.Margin=new(0,12,0,0);
            var secure=Studio.Group(secrets,"Protection");
            password.Width=confirm.Width=240;password.Padding=confirm.Padding=new(9,6,9,6);
            Studio.Row(secure,"Passphrase",password);
            if(mode!=TransferMode.Import)Studio.Row(secure,"Confirm passphrase",confirm);
            if(mode==TransferMode.Import)secrets.Visibility=Visibility.Collapsed;
            Add(secrets);
        }
        submit=Make(mode switch{TransferMode.Backup=>"Save backup…",TransferMode.Share=>"Review pack…",
            TransferMode.Folder=>"Review sync…",_=>"Preview changes…"},Run);
        submit.IsDefault=true;
        Bar(Button("Cancel",Close),submit);
        Finish();
        Loaded+=(_,_)=>LoadOptions();
        Closing+=(_,e)=>{if(committing){e.Cancel=true;Feedback.Text="Finishing changes…";}};
        Closed+=(_,_)=>{password.Clear();confirm.Clear();};
    }
    async void LoadOptions()
    {
        submit.IsEnabled=false;
        try
        {
            if(mode==TransferMode.Recovery)
            {
                var copies=await Task.Run(()=>{
                    var root=ProfileFiles.BackupFolder(AppState.Root);
                    if(!Directory.Exists(root))return Array.Empty<RecoveryFile>();
                    return new DirectoryInfo(root).EnumerateFiles("*.lumenlocal").OrderByDescending(x=>x.LastWriteTimeUtc).Select(file=>{
                        bool partial=file.Name.EndsWith("-conflicts.lumenlocal",StringComparison.Ordinal);
                        return new RecoveryFile(file.FullName,file.LastWriteTime.ToString("g")+"    ·    "+
                            (partial?"Conflicting items":"Before transfer")+"    ·    "+Math.Ceiling(file.Length/1024d).ToString("N0")+" KB",partial);
                    }).ToArray();
                },Stop.Token);
                items.ItemsSource=copies;
                if(copies.Length==0){Feedback.Text="No local recovery copies yet.";return;}
                items.SelectedIndex=0;
            }
            if(mode==TransferMode.Share)
            {
                var data=await AppState.ReadProfile(Stop.Token);
                choices=await Task.Run(()=>data.Export().Items.Where(x=>ProfileData.Shareable.Contains(x.Kind) &&
                    (x.Kind!="link" || x.Get<Link>().Web || x.Get<Link>().Template.StartsWith("ms-settings:")))
                    .Select(x=>new ShareChoice(x,ProfileData.Label(x),ProfileData.Title(x.Kind))).OrderBy(x=>x.Group).ThenBy(x=>x.Title).ToArray(),Stop.Token);
                Filter("");
            }
            if(mode==TransferMode.Folder)
            {
                var recent=await Task.Run(()=>ProfileFiles.LastFolder(AppState.Root),Stop.Token);
                if(path=="")location.Text=path=recent;
            }
            if(mode==TransferMode.Backup)password.Focus();
            submit.IsEnabled=true;
        }
        catch(OperationCanceledException){}
        catch(Exception e){Feedback.Text=e.Message;if(mode==TransferMode.Folder)submit.IsEnabled=true;}
    }
    void Filter(string query)=>items.ItemsSource=choices.Where(x=>(x.Title+" "+x.Group).Contains(query.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray();

    void Pick()
    {
        Feedback.Text="";
        if(mode==TransferMode.Folder)
        {
            var picker=new OpenFolderDialog{Title="Choose a local sync folder"};
            if(picker.ShowDialog(this)!=true)return;
            path=picker.FolderName;
        }
        else
        {
            var picker=new OpenFileDialog{Filter="Lumen backup or community pack|*.lumenbackup;*.lumenpack"};
            if(picker.ShowDialog(this)!=true)return;
            path=picker.FileName;
            secrets.Visibility=path.EndsWith(".lumenbackup",StringComparison.OrdinalIgnoreCase)?Visibility.Visible:Visibility.Collapsed;
        }
        location.Text=path;
        if(secrets.Visibility==Visibility.Visible)password.Focus();
    }
    async Task Run()
    {
        string secret=password.Password;
        string chosen=path;
        var token=Stop.Token;
        if(mode is TransferMode.Backup or TransferMode.Folder)
        {
            if(secret.Length<12 || string.IsNullOrWhiteSpace(secret))throw new FormatException("Use at least 12 characters for your passphrase.");
            if(secret!=confirm.Password)throw new FormatException("The two passphrases don’t match.");
        }
        if(mode is TransferMode.Import or TransferMode.Folder && chosen=="")throw new FormatException("Choose a location first.");
        if(mode==TransferMode.Share)
        {
            var selected=choices.Where(x=>x.Include).Select(x=>x.Item).ToArray();
            if(selected.Length==0)throw new FormatException("Select at least one item.");
            var pack=new ExchangeDocument(1,"pack","",selected);
            ProfileData.Validate(pack);
            var preview=new TransferPreview(Sync.Diff(new(1,"backup","",[]),pack,[]),mode){Owner=this};
            if(preview.ShowDialog()!=true)return;
            await Export(pack,null);return;
        }
        Feedback.Text="Reading current profile…";
        var current=await AppState.ReadProfile(token);
        var before=await Task.Run(current.Export,token);
        token.ThrowIfCancellationRequested();
        if(mode==TransferMode.Backup){await Export(before,secret);return;}
        var local=items.SelectedItem as RecoveryFile;
        FolderExchange? folder=null;
        Feedback.Text=mode==TransferMode.Folder?"Checking device snapshots…":"Checking archive…";
        ExchangePlan changes=await Task.Run(()=>{
            if(mode==TransferMode.Folder)
            {
                folder=FolderExchange.Prepare(AppState.Root,before,chosen,secret,token);
                return folder.Plan;
            }
            if(mode==TransferMode.Recovery && local==null)throw new InvalidOperationException("Choose a recovery copy.");
            var doc=local!=null?ProfileFiles.Restore(local.File):ExchangeDocument.Decode(Archive.Read(chosen),secret);
            ProfileData.Validate(doc);
            return local is {Partial:false}?Sync.Diff(before,doc,[]):Sync.Import(before,doc,ProfileData.Copy);
        },token);
        await Task.Run(()=>current.Apply(changes),token);
        token.ThrowIfCancellationRequested();
        if(changes.Changes.Length==0 && mode!=TransferMode.Folder){Feedback.Text="Your profile already contains these items.";return;}
        var dialog=new TransferPreview(changes,mode){Owner=this};
        Feedback.Text="";
        if(dialog.ShowDialog()!=true)return;
        committing=true;
        try
        {
            Feedback.Text="Saving changes and recovery data…";
            var result=await AppState.ApplyProfile(current,changes,folder);
            Warning=result.DeliveryWarning!=null;
            Message=result.DeliveryWarning??(mode==TransferMode.Folder?"Folder synced. ":"Import complete. ")+
                (changes.Changes.Length==0?"No local changes.":changes.Changes.Length+" local changes saved.");
        }
        finally{committing=false;}
        DialogResult=true;
    }
    async Task Export(ExchangeDocument doc,string? secret)
    {
        bool share=doc.Purpose=="pack";
        var picker=new SaveFileDialog{Filter=share?"Readable community pack|*.lumenpack":"Encrypted Lumen backup|*.lumenbackup",
            FileName=share?"Community pack":"Lumen "+DateTime.Now.ToString("yyyy-MM-dd")};
        if(picker.ShowDialog(this)!=true)return;
        string output=picker.FileName;
        if(!output.EndsWith(share?".lumenpack":".lumenbackup",StringComparison.OrdinalIgnoreCase))
            throw new FormatException("Keep the selected file format.");
        Feedback.Text=share?"Preparing selected items…":"Encrypting…";
        var token=Stop.Token;
        await Task.Run(()=>{
            if(!Apps.Local(output))throw new IOException("Save this archive to a local drive.");
            var bytes=doc.Encode(secret);
            token.ThrowIfCancellationRequested();
            Archive.AtomicWrite(output,bytes);
        },token);
        if(!token.IsCancellationRequested){Message=share?"Community pack saved.":"Encrypted backup saved.";DialogResult=true;}
    }
}
