using System.Text.Json;
using Microsoft.Win32;
using Regex=System.Text.RegularExpressions.Regex;

namespace Lumen;

public partial class LibraryEditor:Window
{
    readonly App app=App.Current;
    readonly ActionShelf shelf;
    readonly TextBox search;
    readonly bool links;
    bool rendering,busy;
    Snippet original=null!;
    Snippet[] all=[];
    sealed record TemplateRow(Snippet Value)
    {
        public string Name=>Value.Name;
        public string Label=>string.Join("  ·  ",new[]{Value.Alias,Value.Folder}.Where(x=>x!="")) is {Length:>0} label?label:Value.Body.ReplaceLineEndings(" ");
    }
    string Singular=>links?"quicklink":"snippet";
    static Snippet Blank()=>new(Guid.NewGuid().ToString("N"),"","","","","");
    Snippet Current()=>new(original.Id,ItemName.Text.Trim(),Alias.Text.Trim(),Folder.Text.Trim(),Tags.Text.Trim(),Body.Text);
    static Link ToLink(Snippet t)=>new(t.Id,t.Name,t.Alias,t.Body);
    static Snippet FromLink(Link l)=>new(l.Id,l.Name,l.Alias,"","",l.Template);
    bool Dirty=>original!=null && original!=Current();
    internal LibraryEditor(bool links,string initial="",string name="")
    {
        InitializeComponent();this.links=links;
        var surface=Root;Content=null;
        _=new StudioFrame(this,surface,true);shelf=new(this,surface);
        Studio.Draggable(this,SidebarHeader);Studio.Draggable(this,Header);
        Title=Brand.Name+" · "+(SectionName.Text=links?"Quicklinks":"Snippets");
        SearchHost.Children.Add(Studio.Search(out search,"Search "+SectionName.Text.ToLowerInvariant()));
        CloseHost.Children.Add(Studio.Icon("\uE711","Close",Close,11));
        Plus.Children.Add(Studio.Icon("\uE710","New "+Singular+" (Ctrl+N)",New));
        if(links)
        {
            FolderRow.Height=TagRow.Height=new(0);
            Folder.Visibility=Tags.Visibility=Visibility.Collapsed;
            Body.AcceptsReturn=false;BodyLabel.Text="Destination";Height=456;
            AddField.Content="Insert query";Studio.Describe(Body,"Quicklink destination");
        }
        all=links?app.Config.Links.Select(FromLink).ToArray():app.Snippets;
        foreach(var field in new[]{ItemName,Alias,Folder,Tags,Body})field.TextChanged+=(_,_)=>{if(!rendering)Update();};
        List.SelectionChanged+=(_,_)=>{
            if(rendering || List.SelectedItem is not TemplateRow row || row.Value.Id==original.Id)return;
            if(!Discard()){Filter();return;}
            ShowItem(row.Value);
        };
        search.TextChanged+=(_,_)=>Filter();
        search.PreviewKeyDown+=(_,e)=>{
            if(e.Key is Key.Up or Key.Down && List.Items.Count>0)
            {
                e.Handled=true;List.SelectedIndex=Math.Clamp(List.SelectedIndex+(e.Key==Key.Down?1:-1),0,List.Items.Count-1);
                List.ScrollIntoView(List.SelectedItem);
            }
            else if(e.Key==Key.Enter && List.Items.Count>0){e.Handled=true;if(List.SelectedIndex<0)List.SelectedIndex=0;Body.Focus();}
        };
        PreviewKeyDown+=Keys;
        Closing+=(_,e)=>{if(!app.Exiting && (busy || !Discard()))e.Cancel=true;};
        if(initial!=""){ShowItem(Blank());ItemName.Text=name;Body.Text=initial;}
        else ShowItem(all.FirstOrDefault()??Blank());
        Loaded+=(_,_)=>{if(initial!="" || all.Length==0)ItemName.Focus();else search.Focus();};
    }
    void Update()
    {
        Save.IsEnabled=Dirty && !busy;
        Status.Text=Dirty?"Unsaved changes":all.Any(x=>x.Id==original.Id)?links?"Saved on this PC":"Encrypted on this PC":"";
        if(links)
        {
            var link=ToLink(Current());
            Hint.Text=link.Build(link.Alias+" sample query",false) is Entry entry ?
                (link.Web && app.Config.Offline?"Hidden in offline mode   ·   ":"")+entry.Target :
                "Use a local path, Windows Settings address or HTTPS URL. Add {query} and a keyword to search a website.";
        }
        else Hint.Text=Alias.Text.StartsWith('!') && app.Config.Expand?
            "Type "+Alias.Text+" and press Space in the launcher to insert this snippet.":"Type a keyword like !intro to find this snippet in the launcher.";
    }
    void ShowItem(Snippet item)
    {
        rendering=true;original=item;
        ItemName.Text=item.Name;Alias.Text=item.Alias;Tags.Text=item.Tags;Folder.Text=item.Folder;Body.Text=item.Body;
        foreach(var field in new[]{ItemName,Alias,Folder,Tags,Body}){field.IsUndoEnabled=false;field.IsUndoEnabled=true;}
        Heading.Text=all.Any(x=>x.Id==item.Id)?"Edit "+Singular:"New "+Singular;
        rendering=false;Update();Filter();
    }
    void Filter()
    {
        rendering=true;
        string q=search.Text.Trim();
        var rows=all.Where(x=>q=="" || x.Name.Contains(q,StringComparison.OrdinalIgnoreCase) || x.Alias.Contains(q,StringComparison.OrdinalIgnoreCase) ||
            x.Folder.Contains(q,StringComparison.OrdinalIgnoreCase) || x.Tags.Contains(q,StringComparison.OrdinalIgnoreCase) || x.Body.Contains(q,StringComparison.OrdinalIgnoreCase))
            .OrderBy(x=>x.Folder).ThenBy(x=>x.Name).Select(x=>new TemplateRow(x)).ToArray();
        List.ItemsSource=rows;List.SelectedItem=rows.FirstOrDefault(x=>x.Value.Id==original.Id);
        if(List.SelectedItem!=null)List.ScrollIntoView(List.SelectedItem);
        Empty.Text=rows.Length>0?"":q!=""?"No matching "+Singular+"s":"No saved "+Singular+"s";
        rendering=false;
    }
    bool Confirm(string question)=>MessageBox.Show(this,question,Title,MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)==MessageBoxResult.OK;
    bool Discard()=>!Dirty || Confirm("Discard your unsaved changes?");
    void New()
    {
        if(!Discard())return;
        search.Clear();ShowItem(Blank());ItemName.Focus();
    }
    void Keys(object sender,KeyEventArgs e)
    {
        if(e.Handled || busy || shelf.Opened || e.Key==Key.ImeProcessed)return;
        if(e.Key==Key.Escape){e.Handled=true;if(search.IsKeyboardFocused && search.Text!="")search.Clear();else Close();return;}
        if(Keyboard.Modifiers!=ModifierKeys.Control)return;
        Action? command=e.Key switch
        {
            Key.S=>()=>Commit(this,e),Key.K=>()=>Commands(this,e),Key.N=>New,Key.F=>()=>{search.Focus();search.SelectAll();},
            Key.P=>PreviewText,Key.D=>Duplicate,_=>null
        };
        if(command!=null){e.Handled=true;if(!e.IsRepeat)command();}
    }
    void Insert(object sender,RoutedEventArgs args)
    {
        if(links){InsertText("{query}");return;}
        shelf.Show(new[]{("Current date","{date}"),("Current time","{time}"),("Clipboard text","{clipboard}"),("Move cursor here","{cursor}"),("Ask for a value","{ask:Name}")}
            .Select(p=>new ShelfAction(p.Item1,"\uE710",p.Item2,()=>InsertText(p.Item2))));
    }
    void InsertText(string symbol)
    {
        Body.Focus();int start=Body.SelectionStart;Body.SelectedText=symbol;
        if(symbol=="{ask:Name}")Body.Select(start+5,4);else Body.Select(start+symbol.Length,0);
    }
    void PreviewText()
    {
        try{ShowPreview();}
        catch(Exception ex){Status.Text=ex.Message;Status.ToolTip=ex.Message;}
    }
    void ShowPreview()
    {
        var item=Current();
        if(links && !ToLink(item).Valid()){Status.Text="Check the name, keyword and destination.";return;}
        string text=links?ToLink(item).Build(item.Alias+" sample query",false)?.Target??item.Body:
            item.Expand(DateTime.Now,"[clipboard text]",Regex.Matches(item.Body,@"\{ask:([^{}]{1,128})\}")
                .Select(x=>x.Groups[1].Value).Distinct().ToDictionary(x=>x,x=>"["+x+"]")).Text;
        new ReviewWindow("Preview "+Singular,text,false,null,links?"Preview only. No address will open.":"Values in brackets are placeholders. The clipboard was not read."){Owner=this}.ShowDialog();
    }
    void Duplicate()
    {
        if(!Discard())return;
        var clone=original;ShowItem(Blank());
        ItemName.Text=clone.Name+" copy";Body.Text=clone.Body;Tags.Text=clone.Tags;Folder.Text=clone.Folder;Alias.Focus();
    }
    void Commands(object sender,RoutedEventArgs args)
    {
        var actions=new List<ShelfAction>{
            new("New "+Singular,"\uE710","Ctrl N",New),
            new("Preview","\uE890","Ctrl P",PreviewText),
            new("Duplicate","\uE8C8","Ctrl D",Duplicate),
            new("Import JSON…","\uE8B7","",()=>Run(Import),"File"),
            new("Export plain JSON…","\uE74E","",()=>Run(Export),"File")
        };
        if(links)actions.Add(new("Currency rates","\uE8EF","",()=>new CurrencyOptions{Owner=this}.ShowDialog(),"Settings"));
        else actions.Add(new(app.Config.Expand?"Turn off launcher expansion":"Enable launcher expansion","\uE765","",()=>{
            app.Config=app.Config with{Expand=!app.Config.Expand};app.Save();Update();
        },"Settings"));
        if(all.Any(x=>x.Id==original.Id))actions.Add(new("Delete "+Singular+"…","\uE74D","",()=>Run(Delete),"Delete",true));
        shelf.Show(actions);
    }
    async void Run(Func<Task> work)
    {
        if(busy)return;
        busy=true;ContentArea.IsEnabled=false;
        try{await work();}
        catch(Exception e){Status.Text=e.Message;Status.ToolTip=e.Message;}
        finally{busy=false;ContentArea.IsEnabled=true;Save.IsEnabled=Dirty;}
    }
    void Commit(object sender,RoutedEventArgs e)
    {
        if(!Dirty)return;
        var current=Current();
        Run(async ()=>{
            await Store([..all.Where(x=>x.Id!=current.Id),current]);
            search.Clear();ShowItem(current);
        });
    }
    async Task Delete()
    {
        if(!Confirm("Delete “"+original.Name+"”? This also discards unsaved changes."))return;
        await Store([..all.Where(x=>x.Id!=original.Id)]);
        ShowItem(all.FirstOrDefault()??Blank());
    }
    async Task Store(Snippet[] next)
    {
        if(next.Any(x=>x is null || !Guid.TryParseExact(x.Id,"N",out _) || string.IsNullOrWhiteSpace(x.Name) ||
            string.IsNullOrEmpty(x.Body) || x.Alias==null || x.Tags==null || x.Folder==null || x.Alias.Any(char.IsWhiteSpace) ||
            links && !ToLink(x).Valid()) || next.Where(x=>x.Alias!="").GroupBy(x=>x.Alias,StringComparer.OrdinalIgnoreCase).Any(g=>g.Count()>1))
            throw new InvalidDataException("Use a name, valid content and a unique keyword without spaces.");
        if(links){app.Config=app.Config with{Links=next.Select(ToLink).ToArray()};app.Save();}
        else
        {
            if(app.SnippetsLocked)throw new InvalidOperationException("Snippets could not be decrypted.");
            await Task.Run(()=>Snippet.Save(app.Root,next));app.Snippets=next;
        }
        all=next;app.Register();
    }
    async Task Import()
    {
        if(!Discard())return;
        var picker=new OpenFileDialog{Filter="JSON|*.json"};
        if(picker.ShowDialog(this)!=true)return;
        var items=await Task.Run(async ()=>{
            var bytes=await MediaClient.Read(picker.FileName,16000000,default);
            return links?JsonSerializer.Deserialize<Link[]>(bytes)?.Select(FromLink).ToArray():JsonSerializer.Deserialize<Snippet[]>(bytes);
        });
        if(items==null || items.Any(x=>x==null))throw new InvalidDataException("Invalid collection.");
        var next=all.Concat(items).DistinctBy(x=>x.Id).ToArray();
        if(!Confirm($"Add {next.Length-all.Length} {Singular}s? Existing IDs are skipped."))return;
        await Store(next);ShowItem(all.FirstOrDefault()??Blank());
    }
    async Task Export()
    {
        var file=new SaveFileDialog{Filter="Unencrypted JSON|*.json",FileName=SectionName.Text+".json"};
        if(file.ShowDialog(this)==true)await Task.Run(()=>{if(links)Disk.Save(file.FileName,all.Select(ToLink).ToArray(),false);else Disk.Save(file.FileName,all,false);});
    }
}
