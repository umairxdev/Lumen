using System.Text;
using Microsoft.Win32;

namespace Lumen;

public partial class NoteWindow
{
    static readonly (string Format,string Caption,string Glyph,string Shortcut)[] formats=[
        ("heading1","Heading 1","\uE8D2","Ctrl Alt 1"),("heading2","Heading 2","\uE8D2","Ctrl Alt 2"),
        ("heading3","Heading 3","\uE8D2","Ctrl Alt 3"),("plain","Paragraph","\uE8E9",""),
        ("task","Checklist","\uE73A","Ctrl Shift 9"),("bullet","Bullet list","\uE8FD","Ctrl Shift 8"),("number","Numbered list","\uE8FD","Ctrl Shift 7"),
        ("quote","Block quote","\uE8AA","Ctrl Shift B"),("fence","Code block","\uE943","Ctrl Alt C"),
        ("bold","Bold","\uE8DD","Ctrl B"),("italic","Italic","\uE8DB","Ctrl I"),("strike","Strikethrough","\uE8DC","Ctrl Shift S"),
        ("highlight","Highlight","\uE7E6",""),("link","Insert link","\uE71B","Ctrl L"),("code","Inline code","\uE943","Ctrl E")];
    IEnumerable<ShelfAction> Formatting()=>formats.Select(f=>new ShelfAction(f.Caption,f.Glyph,f.Shortcut,()=>Format(f.Format),"Format"));
    void Replace(NoteEdit edit)
    {
        if(trash || closing || loading)return;
        Editor.BeginChange();
        try
        {
            Editor.Select(edit.Start,edit.Removed);Editor.SelectedText=edit.Replacement;
            int index=Math.Min(Editor.Text.Length,edit.Start+edit.Select);
            Editor.Select(index,Math.Min(edit.Length,Editor.Text.Length-index));
        }
        finally{Editor.EndChange();}
    }
    void Format(string name)
    {
        if(trash || loading || deleting)return;
        if(preview)ShowPreview(false);
        Editor.Focus();
        Replace(NoteFormatting.Change(Editor.Text,Editor.SelectionStart,Editor.SelectionLength,name));
    }
    void InlineMenu(object sender,TextCompositionEventArgs e)
    {
        if(trash || preview || e.Text!="/" || Editor.SelectionLength>0 || shelf.Opened)return;
        int i=Editor.CaretIndex;
        if(i>0 && Editor.Text[i-1]!='\n')return;
        e.Handled=true;
        shelf.Show(Formatting().Append(new("Insert /","\uE70F","",()=>Replace(new(i,0,"/",1,0)),"Text")),top:true);
    }
    void Keys(object sender,KeyEventArgs e)
    {
        if(e.Handled || shelf.Opened || e.Key==Key.ImeProcessed || Scope.IsDropDownOpen)return;
        var key=e.Key==Key.System?e.SystemKey:e.Key;
        var mods=Keyboard.Modifiers;
        if(key==Key.Escape)
        {
            e.Handled=true;
            if(FindBar.IsVisible)FindVisible(false);
            else if(search.IsKeyboardFocused && search.Text.Length>0)search.Clear();
            else if(preview && !trash)ShowPreview(false);
            else Close();
            return;
        }
        if(key==Key.F3 && mods is ModifierKeys.None or ModifierKeys.Shift)
        {e.Handled=true;if(!FindBar.IsVisible)FindVisible(true);else Find(mods==ModifierKeys.Shift);return;}
        if(mods==ModifierKeys.Control)
        {
            Action? action=key switch{
                Key.K=>ShowCommands,Key.J=>Outline,Key.N=>()=>Safe(NewNote),Key.F=>()=>FindVisible(true),
                Key.H when !trash=>()=>FindVisible(true,true),Key.P=>FocusLibrary,
                Key.D=>()=>Safe(Duplicate),Key.S=>()=>Safe(Flush),Key.OemPeriod=>TogglePin,Key.OemComma=>Preferences,
                Key.Enter when Editor.IsKeyboardFocused=>()=>Format("toggle"),
                Key.B when Editor.IsKeyboardFocused=>()=>Format("bold"),Key.I when Editor.IsKeyboardFocused=>()=>Format("italic"),
                Key.E when Editor.IsKeyboardFocused=>()=>Format("code"),Key.L when Editor.IsKeyboardFocused=>()=>Format("link"),
                _=>null
            };
            if(action!=null){e.Handled=true;if(!e.IsRepeat)action();return;}
        }
        if(mods==(ModifierKeys.Control|ModifierKeys.Shift))
        {
            if(key==Key.F){e.Handled=true;FocusLibrary();return;}
            if(key is Key.OemOpenBrackets or Key.OemCloseBrackets && !trash)
            {e.Handled=true;FoldAll(key==Key.OemOpenBrackets);return;}
            if(key==Key.P){e.Handled=true;ShowPreview(!preview);return;}
            if(key==Key.N){e.Handled=true;app.ShowNote(Draft());return;}
            if(key==Key.Delete && !trash){e.Handled=true;Safe(()=>Trash(false));return;}
        }
        if(!Editor.IsKeyboardFocused || trash || preview)return;
        if(mods==ModifierKeys.Alt && key is Key.Up or Key.Down)
        {
            e.Handled=true;
            MoveListItem(key==Key.Up?-1:1);
            return;
        }
        string? op=(mods,key) switch
        {
            (ModifierKeys.Control|ModifierKeys.Shift,Key.D7)=>"number",
            (ModifierKeys.Control|ModifierKeys.Shift,Key.D8)=>"bullet",
            (ModifierKeys.Control|ModifierKeys.Shift,Key.D9)=>"task",
            (ModifierKeys.Control|ModifierKeys.Shift,Key.B)=>"quote",
            (ModifierKeys.Control|ModifierKeys.Shift,Key.S)=>"strike",
            (ModifierKeys.Control|ModifierKeys.Alt,Key.D1)=>"heading1",
            (ModifierKeys.Control|ModifierKeys.Alt,Key.D2)=>"heading2",
            (ModifierKeys.Control|ModifierKeys.Alt,Key.D3)=>"heading3",
            (ModifierKeys.Control|ModifierKeys.Alt,Key.C)=>"fence",
            _=>null
        };
        if(op!=null){e.Handled=true;Format(op);return;}
        if(key==Key.Enter && mods==ModifierKeys.None && Editor.SelectionLength==0 &&
            NoteFormatting.ContinueList(Editor.Text,Editor.CaretIndex) is NoteEdit change)
        {e.Handled=true;Replace(change);}
    }
    void MoveListItem(int direction)
    {
        if(trash || preview || loading || closing)return;
        if(NoteFormatting.MoveItem(Editor.Text,Editor.CaretIndex,direction) is not NoteEdit change)
        {Report("Choose a list item next to another item at the same level.");return;}
        Replace(change);Editor.Focus();
        int line=Editor.GetLineIndexFromCharacterIndex(Editor.CaretIndex);
        if(line>=0)Editor.ScrollToLine(line);
    }
    void OpenCommands(object sender,RoutedEventArgs e)=>ShowCommands();
    void ShowCommands()
    {
        if(shelf.Opened){shelf.Hide();return;}
        var list=new List<ShelfAction>();
        if(trash)
        {
            list.Add(new("Restore note","\uE777","",()=>Safe(()=>Trash(true))));
            list.Add(new("Delete permanently…","\uE74D","",()=>Safe(()=>Trash(false,true)),"Trash",true));
        }
        else
        {
            list.Add(new(preview?"Edit Markdown":"Preview Markdown",preview?"\uE70F":"\uE890","Ctrl Shift P",()=>ShowPreview(!preview)));
            list.Add(new("Format…","\uE8D2","/",()=>shelf.Show(Formatting())));
            if(!preview && NoteFormatting.MoveItem(Editor.Text,Editor.CaretIndex,-1)!=null)
                list.Add(new("Move list item up","\uE74A","Alt Up",()=>MoveListItem(-1)));
            if(!preview && NoteFormatting.MoveItem(Editor.Text,Editor.CaretIndex,1)!=null)
                list.Add(new("Move list item down","\uE74B","Alt Down",()=>MoveListItem(1)));
            list.Add(new(current.Pinned?"Unpin note":"Pin note","\uE718","Ctrl .",TogglePin));
        }
        if(Editor.Text.Trim()!="")
        {
            list.Add(new("Jump to heading or task","\uE8FD","Ctrl J",Outline));
            if(!trash && preview && sections.Any(s=>s.HasBody && s.Level<=3))
            {
                list.Add(new("Collapse or expand heading…","\uE8D2","",HeadingMenu,"Sections"));
                if(sections.Any(s=>s.HasBody && s.Level<=3 && !folded.Contains(s.Number)))
                    list.Add(new("Collapse all headings","\uE70E","Ctrl Shift [",()=>FoldAll(true),"Sections"));
                if(folded.Count>0)list.Add(new("Expand all headings","\uE70D","Ctrl Shift ]",()=>FoldAll(false),"Sections"));
            }
            if(!trash)list.Add(new("Summarize with AI…","\uE945","",()=>Safe(Summarize),"Writing"));
        }
        if(!trash)list.Add(new("Link to another note…","\uE71B","",()=>Safe(LinkNote),"Writing"));
        list.Add(new("Find in note","\uE721","Ctrl F",()=>FindVisible(true)));
        if(!trash)list.Add(new("Find and replace","\uE8AB","Ctrl H",()=>FindVisible(true,true)));
        list.Add(new("Search notes","\uE8A5","Ctrl Shift F",FocusLibrary));
        list.Add(new("New note","\uE710","Ctrl N",()=>Safe(NewNote),"Notes"));
        list.Add(new("New floating note","\uE8A7","Ctrl Shift N",()=>app.ShowNote(Draft()),"Notes"));
        list.Add(new("Duplicate note","\uE8C8","Ctrl D",()=>Safe(Duplicate),"Notes"));
        list.Add(new(Topmost?"Stop keeping on top":"Keep on top","\uE740","",()=>{Topmost=!Topmost;Report(Topmost?"Always on top":"Normal window");},"Window"));
        if(!trash && IsLibrary)list.Add(new("Move to floating window","\uE8A7","",()=>Safe(FloatNote),"Window"));
        if(!trash)list.Add(new("Version history…","\uE81C","",()=>Safe(History),"File"));
        list.Add(new("Import Markdown…","\uE8B7","",()=>Safe(Import),"File"));
        list.Add(new("Export Markdown…","\uE74E","",()=>Safe(Export),"File"));
        list.Add(new("Copy Markdown","\uE8C8","",()=>Safe(async ()=>{
            if(Editor.Text!="")await app.ClipboardService.Copy(Lumen.Windows.Clip.FromText(Editor.Text));
            Report("Copied Markdown.");
        }),"File"));
        list.Add(new("Notes settings","\uE713","Ctrl ,",Preferences,"Settings"));
        if(!trash)
        {
            list.Add(new("Move to Trash","\uE74D","Ctrl Shift Del",()=>Safe(()=>Trash(false)),"Delete",true));
            list.AddRange(Formatting());
        }
        shelf.Show(list);
    }
    void Preferences()
    {
        new Settings("notes"){Owner=this}.ShowDialog();frame.Refresh();
        Editor.FontSize=Placeholder.FontSize=Math.Clamp(app.Config.NoteSize,12,22);
        Editor.SpellCheck.IsEnabled=app.Config.NoteSpelling && !trash;
        if(preview)Compose();
    }
    bool Confirm(string prompt)=>MessageBox.Show(this,prompt,Title,MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)==MessageBoxResult.OK;
    async Task Trash(bool restore,bool permanent=false)
    {
        if(deleting || loading || closing || trash && !restore && !permanent)return;
        if(permanent && !Confirm("Permanently delete this note and its saved versions? This cannot be undone."))return;
        ++selectionId;lookup.Cancel();
        deleting=true;Workspace.IsEnabled=false;
        try
        {
            await Flush();string id=current.Id;
            if(!trash && current.Body.Length==0 && await Task.Run(()=>app.Book.Value.Get(id))==null)return;
            await Task.Run(()=>app.Book.Value.Trash(id,restore,permanent));
            current=Draft();
            if(IsLibrary)
            {
                SetDocument(current,false);
                deleting=false;await Reload(true);
                if(Results.Items.Count==0)FocusDocument();
            }
            else {approve=true;Close();}
            app.NotesChanged(this);
            Report(permanent?"Deleted permanently":restore?"Restored to All Notes":"Moved to Trash");
        }
        finally{deleting=false;Workspace.IsEnabled=true;}
    }
    async Task Duplicate()
    {
        string text=Editor.Text;
        var copy=await Task.Run(()=>app.Book.Value.Save(Guid.NewGuid().ToString("N"),text,false));
        if(!closing){app.ShowNote(copy);app.NotesChanged();}
    }
    async Task FloatNote()
    {
        var note=current;
        if(!await Switch(Draft(),false,++selectionId))return;
        selecting=true;Results.SelectedIndex=-1;selecting=false;
        app.ShowNote(note);await Reload();
    }
    async Task History()
    {
        await Flush();
        string id=current.Id;
        var rows=await Task.Run(()=>app.Book.Value.Revisions(id));
        if(closing || current.Id!=id)return;
        if(rows.Count==0){Report("No earlier versions yet.");return;}
        var history=new VersionWindow(rows){Owner=this};
        if(history.ShowDialog()!=true || history.Selected==null || !Confirm("Replace the current text with this version?"))return;
        ShowPreview(false);
        Replace(new(0,Editor.Text.Length,history.Selected.Body,0,0));await Flush();Report("Version restored.");
    }
    async Task Import()
    {
        var open=new OpenFileDialog{Filter="Markdown or text|*.md;*.markdown;*.txt",Multiselect=false};
        if(open.ShowDialog(this)!=true)return;
        byte[] bytes=await Task.Run(()=>MediaClient.Read(open.FileName,4194304,lifetime.Token));
        string value=new UTF8Encoding(false,true).GetString(bytes).TrimStart('\uFEFF');
        if(value.Trim()=="")throw new InvalidDataException("This file is empty.");
        var note=await Task.Run(()=>app.Book.Value.Save(Guid.NewGuid().ToString("N"),value,false));
        if(!closing){app.ShowNote(note);app.NotesChanged();}
    }
    async Task Export()
    {
        var label=new string(current.Title.Where(c=>!Path.GetInvalidFileNameChars().Contains(c)).Take(80).ToArray()).Trim();
        var dialog=new SaveFileDialog{FileName=(label==""?"Note":label)+".md",Filter="Markdown|*.md|Plain text|*.txt"};
        if(dialog.ShowDialog(this)==true){await File.WriteAllTextAsync(dialog.FileName,Editor.Text);Report("Exported.");}
    }
}

internal sealed class VersionWindow:ToolWindow
{
    public NoteRevision? Selected;
    public VersionWindow(List<NoteRevision> versions):base("Version history",543)
    {
        var list=Add(new ListBox{ItemsSource=versions,DisplayMemberPath=nameof(NoteRevision.Label),Height=145,Style=(Style)FindResource("QuietList")});
        Studio.Describe(list,"Earlier versions");
        var field=Field("Preview","",9);field.IsReadOnly=true;
        list.SelectionChanged+=(_,_)=>{Selected=list.SelectedItem as NoteRevision;field.Text=Selected?.Body??"";};
        list.SelectedIndex=0;
        Bar(Button("Cancel",Close),Button("Restore…",()=>DialogResult=true));Finish();
    }
}

internal sealed class NotesWindow:ToolWindow
{
    internal string? Chosen;
    public NotesWindow(string? exceptId=null):base("Choose a note",456)
    {
        Add(Studio.Search(out var search,"Search note text"));
        var list=Add(new ListBox{Height=246,Margin=new(0,9,0,0),DisplayMemberPath=nameof(Note.Title),Style=(Style)FindResource("QuietList")});
        Studio.Describe(list,"Available notes");
        int revision=0;
        async void Reload()
        {
            int step=++revision;string query=search.Text;list.IsEnabled=false;
            try
            {
                var rows=await Task.Run(()=>AppState.Book.Value.Search(query,Stop.Token),Stop.Token);
                if(step!=revision || Stop.IsCancellationRequested)return;
                rows.RemoveAll(x=>x.Id==exceptId);list.IsEnabled=true;
                list.ItemsSource=rows;if(rows.Count>0)list.SelectedIndex=0;
                Feedback.Text=rows.Count==0?"No matching notes.":"";
            }
            catch(OperationCanceledException){}
            catch(Exception){Feedback.Text="Could not open notes.";}
        }
        search.PreviewKeyDown+=(_,e)=>{
            if(!list.IsEnabled || list.Items.Count==0 || e.Key is not (Key.Up or Key.Down))return;
            list.SelectedIndex=Math.Clamp(list.SelectedIndex+(e.Key==Key.Up?-1:1),0,list.Items.Count-1);
            list.ScrollIntoView(list.SelectedItem);e.Handled=true;
        };
        void Pick(){if(list.IsEnabled && list.SelectedItem is Note item){Chosen=item.Id;DialogResult=true;}}
        list.MouseDoubleClick+=(_,_)=>Pick();
        var add=Button("Use note",Pick);add.IsDefault=true;
        Bar(Button("Cancel",Close),add);Finish();
        search.TextChanged+=(_,_)=>Reload();
        Loaded+=(_,_)=>{search.Focus();Reload();};
    }
}
