using System.Windows.Automation;
using System.Collections.ObjectModel;
using System.Windows.Threading;
using System.Windows.Documents;
using System.Text;
using Microsoft.Win32;

namespace Lumen;

public partial class App
{
    internal Lazy<Notebook> Book=null!;
    readonly List<NoteWindow> floating=[];
    internal bool ActivateNote(string id,NoteWindow? except=null)
    {
        var existing=floating.FirstOrDefault(n=>n!=except && n.NoteId==id);
        if(existing==null)return false;
        existing.WindowState=WindowState.Normal;
        existing.Activate();existing.FocusDocument();return true;
    }
    internal void ShowNote(Note? note=null,bool library=false)
    {
        if(note!=null && ActivateNote(note.Id))return;
        if(library && floating.FirstOrDefault(n=>n.IsLibrary) is NoteWindow previous)
        {previous.WindowState=WindowState.Normal;previous.Activate();previous.FocusLibrary();return;}
        var window=new NoteWindow(note,library);
        if(!library && floating.Count>0)
        {
            var work=SystemParameters.WorkArea;
            window.WindowStartupLocation=WindowStartupLocation.Manual;
            window.Left=work.Left+Math.Clamp((work.Width-window.Width)/2+28*(floating.Count%6),0,Math.Max(0,work.Width-window.Width));
            window.Top=work.Top+Math.Clamp((work.Height-window.Height)/2+28*(floating.Count%6),0,Math.Max(0,work.Height-window.Height));
        }
        floating.Add(window);window.Closed+=(_,_)=>floating.Remove(window);window.Show();window.Activate();
    }
    internal async Task FlushNotes()
    {
        foreach(var note in floating.ToArray())await note.Flush();
    }
    internal void NotesChanged(NoteWindow? except=null)
    {
        foreach(var window in floating.Where(x=>x!=except).ToArray())window.ExternalChange();
    }
}

public partial class NoteWindow:Window
{
    readonly App app=App.Current;
    readonly StudioFrame frame;
    readonly ActionShelf shelf;
    readonly TextBox search;
    readonly Button pin,previewButton,toggle,newButton;
    readonly DispatcherTimer autosave=new(){Interval=TimeSpan.FromMilliseconds(450)};
    readonly DispatcherTimer refresh=new(){Interval=TimeSpan.FromMilliseconds(90)};
    readonly CancellationTokenSource lifetime=new();
    CancellationTokenSource lookup=new();
    readonly ObservableCollection<Note> shown=[];
    readonly SemaphoreSlim transitions=new(1);
    bool creating,searchPending;
    Note current;
    Task saving=Task.CompletedTask;
    bool dirty,updating,closing,approve,selecting,loading,preview,deleting,trash;
    int revision,limit=100;
    internal string NoteId=>current.Id;
    internal bool IsLibrary=>Library.Visibility==Visibility.Visible;
    NoteScope Filter=>(NoteScope)Math.Max(0,Scope.SelectedIndex);
    static Note Draft()=>new(Guid.NewGuid().ToString("N"),"",false,DateTimeOffset.Now.ToUnixTimeSeconds());
    public NoteWindow(Note? note=null,bool library=false)
    {
        current=note??Draft();
        InitializeComponent();
        PreviewMouseLeftButtonDown+=(_,_)=>movingLine=null;
        Title=Brand.Name+" Notes";
        var body=Host;Content=null;frame=new(this,body,true);shelf=new(this,body);
        if(!library){Width=525;Height=442;}
        Topmost=!library && app.Config.NoteTop;
        SearchHost.Children.Add(Studio.Search(out search,"Search notes"));
        NewButton.Children.Add(Studio.Icon("\uE710","New note (Ctrl+N)",()=>Safe(NewNote)));
        Scope.ItemsSource=new[]{"All Notes","Pinned","Open Tasks","Trash"};Scope.SelectedIndex=0;
        Results.ItemsSource=shown;
        Scope.SelectionChanged+=(_,_)=>RequestFilter(true);
        search.TextChanged+=(_,_)=>RequestFilter(false);
        search.PreviewKeyDown+=(_,e)=>{
            if(searchPending && e.Key is Key.Down or Key.Up or Key.Enter){e.Handled=true;return;}
            if(e.Key is Key.Down or Key.Up && Results.Items.Count>0)
            {
                e.Handled=true;
                Results.SelectedIndex=Math.Clamp(Results.SelectedIndex+(e.Key==Key.Up?-1:1),0,Results.Items.Count-1);
                Results.ScrollIntoView(Results.SelectedItem);
            }
            if(e.Key==Key.Enter)
            {
                e.Handled=true;
                if(Results.SelectedIndex<0 && Results.Items.Count>0)Results.SelectedIndex=0;
                if(Results.SelectedItem!=null)FocusDocument();
            }
        };
        Results.MouseDoubleClick+=(_,_)=>FocusDocument();
        Results.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;FocusDocument();}};
        Studio.Draggable(this,Toolbar);Studio.Draggable(this,LibraryHeader);
        toggle=Studio.Icon("\uE700","Toggle note list (Ctrl+Shift+F)",()=>ShowLibrary(!IsLibrary));
        newButton=Studio.Icon("\uE710","New note (Ctrl+N)",()=>Safe(NewNote));
        LeftTools.Children.Add(toggle);LeftTools.Children.Add(newButton);
        pin=Studio.Icon("\uE718","Pin note (Ctrl+.)",TogglePin);
        previewButton=Studio.Icon("\uE890","Preview (Ctrl+Shift+P)",()=>ShowPreview(!preview));
        RightTools.Children.Add(pin);RightTools.Children.Add(previewButton);
        RightTools.Children.Add(Studio.Icon("\uE711","Close",Close,11));
        BuildFind();
        ShowLibrary(library);
        Preview.IsDocumentEnabled=true;
        Editor.TextChanged+=(_,_)=>{if(!updating){Changed();if(FindBar.IsVisible)QueryNote(false);}};
        Editor.PreviewTextInput+=InlineMenu;
        autosave.Tick+=(_,_)=>Safe(Flush);
        refresh.Tick+=(_,_)=>{refresh.Stop();Safe(()=>Reload());};
        PreviewKeyDown+=Keys;
        Closing+=OnClosing;
        Closed+=(_,_)=>{closing=true;lifetime.Cancel();lookup.Cancel();autosave.Stop();refresh.Stop();};
        SizeChanged+=(_,_)=>Fit();
        SetDocument(current,false);
        Loaded+=(_,_)=>{
            if(library){FocusLibrary();Safe(()=>Reload(note==null));}
            else FocusDocument();
        };
    }
    void RequestFilter(bool immediately)
    {
        if(creating || closing)return;
        // Invalidate the outstanding document read before scheduling a different list.
        // A completed selection from All Notes must never enter the Trash view.
        ++selectionId;lookup.Cancel();refresh.Stop();searchPending=true;limit=100;
        if(immediately)Safe(()=>Reload(true));else refresh.Start();
    }
    void ShowLibrary(bool visible)
    {
        Library.Visibility=visible?Visibility.Visible:Visibility.Collapsed;
        LibraryWidth.Width=new(visible?244:0);
        var pane=new System.Windows.Shapes.Path{Data=Geometry.Parse("M3,1 L15,1 Q17,1 17,3 L17,12 Q17,14 15,14 L3,14 Q1,14 1,12 L1,3 Q1,1 3,1 M6,1 L6,14"),
            StrokeThickness=1.25,Width=16,Height=14,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        pane.SetResourceReference(System.Windows.Shapes.Path.StrokeProperty,visible?"Ink":"Muted");toggle.Content=pane;
        newButton.Visibility=visible?Visibility.Collapsed:Visibility.Visible;
        Paper.CornerRadius=visible?new(0,15,15,0):new(15);
        if(!IsLoaded)return;
        if(visible){if(Width<720)Width=Math.Min(MaxWidth,842);FocusLibrary();Safe(()=>Reload());}
        else FocusDocument();
    }
    void Fit()
    {
        if(IsLibrary && ActualWidth<656 && ActualWidth>0)
        {
            LibraryWidth.Width=new(Math.Clamp(ActualWidth*.36,140,225));
            Count.Visibility=Visibility.Collapsed;
        }
        else
        {
            LibraryWidth.Width=new(IsLibrary?244:0);
            Count.Visibility=ActualWidth<460?Visibility.Collapsed:Visibility.Visible;
        }
    }
    internal void FocusLibrary()
    {
        if(!IsLibrary)ShowLibrary(true);
        search.Focus();search.SelectAll();
    }
    internal void FocusDocument()
    {
        if(preview)Preview.Focus();else Editor.Focus();
    }
    internal void ExternalChange(){if(IsLibrary)Safe(()=>Reload());}
    async void Safe(Func<Task> action)
    {
        try{await action();}
        catch(OperationCanceledException){}
        catch(Exception e){if(!closing)Report(e.Message,true);}
    }
    void Report(string message,bool error=false)
    {
        Status.Text=message;Status.ToolTip=message;Status.SetResourceReference(TextBlock.ForegroundProperty,error?"Alert":"Muted");
    }
    void Changed()
    {
        if(trash || updating)return;
        dirty=true;revision++;
        Placeholder.Visibility=Editor.Text==""?Visibility.Visible:Visibility.Collapsed;
        current=current with {Body=Editor.Text};
        NoteTitle.Text=current.Title;
        Report("Editing…");
        autosave.Stop();autosave.Start();
    }
    void UpdateStats()
    {
        string body=Editor.Text;
        int words=0;bool boundary=true;
        foreach(char c in body)
        {
            if(char.IsWhiteSpace(c))boundary=true;
            else if(boundary){boundary=false;words++;}
        }
        Count.Text=words==0?"":words==1?"1 word":$"{words:N0} words";
        Count.ToolTip=$"{body.Length:N0} characters";
    }
    public async Task Flush()
    {
        autosave.Stop();
        if(!dirty){await saving;await viewSave;return;}
        if(folded.Count>0)ReadHeadings(Editor.Text.Split('\n',5001).Take(5000).ToArray());
        int stamp=revision;
        var note=current with {Folds=FoldState()};
        dirty=false;
        UpdateStats();
        var task=saving.ContinueWith(_=>app.Book.Value.Save(note.Id,note.Body,note.Pinned,note.Folds),TaskScheduler.Default);
        saving=task;
        try
        {
            var saved=await task;
            if(closing || stamp!=revision || current.Id!=note.Id)return;
            current=saved with {Folds=FoldState()};Report("Saved on this PC");
            if(IsLibrary && !loading && !deleting && !searchPending)Safe(()=>Reload());
            app.NotesChanged(this);
        }
        catch
        {
            if(stamp==revision)dirty=true;
            Report("Save failed. Keep this window open or export a copy.",true);
            throw;
        }
    }
    async void OnClosing(object? sender,System.ComponentModel.CancelEventArgs args)
    {
        if(approve || app.Exiting)return;
        if(!dirty && saving.IsCompletedSuccessfully && viewSave.IsCompleted && !loading)return;
        args.Cancel=true;
        if(deleting || loading)return;
        loading=true;Workspace.IsEnabled=false;
        try{await Flush();await Task.Yield();approve=true;Close();}
        catch{Report("Save failed. Export a copy before closing.",true);}
        finally{loading=false;Workspace.IsEnabled=true;}
    }
    void SetDocument(Note note,bool removed)
    {
        HideFind();
        find.Clear();replacement.Clear();
        updating=true;trash=removed;current=note;revision++;dirty=false;
        RestoreFolds(removed?"":note.Folds);
        Editor.IsUndoEnabled=false;Editor.Text=note.Body;Editor.IsReadOnly=trash;Editor.IsUndoEnabled=true;
        Editor.FontSize=Placeholder.FontSize=Math.Clamp(app.Config.NoteSize,12,22);
        Editor.SpellCheck.IsEnabled=app.Config.NoteSpelling && !trash;
        Editor.CaretIndex=Editor.Text.Length;Editor.ScrollToHome();
        NoteTitle.Text=note.Title;RefreshPin();UpdateStats();
        bool blankDay=note.Id.StartsWith("daily-",StringComparison.Ordinal) && note.Body.StartsWith("# ") && !note.Body.Trim().Contains('\n');
        ShowPreview(removed || app.Config.NotePreview && note.Body.Trim()!="" && !blankDay,false);
        Report(removed?"In Trash":note.Body.Length==0?"New note":"Saved on this PC");
        updating=false;
    }
    void RefreshPin()
    {
        var icon=Studio.Symbol("\uE718",14,current.Pinned?"Accent":"Muted");
        pin.Content=icon;
        var hint=current.Pinned?"Unpin note (Ctrl+.)":"Pin note (Ctrl+.)";
        AutomationProperties.SetName(pin,hint);pin.ToolTip=hint;pin.Visibility=trash?Visibility.Collapsed:Visibility.Visible;
    }
    void TogglePin()
    {
        if(trash)return;
        current=current with{Pinned=!current.Pinned};RefreshPin();Changed();Safe(Flush);
    }
    async Task NewNote()
    {
        if(!IsLibrary){app.ShowNote(Draft());return;}
        if(!await Switch(Draft(),false,++selectionId))return;
        selecting=true;Results.SelectedIndex=-1;selecting=false;
        creating=true;Scope.SelectedIndex=0;search.Clear();creating=false;
        refresh.Stop();searchPending=false;limit=100;FocusDocument();
        await Reload();
    }
    async Task<bool> Switch(Note note,bool removed,long step)
    {
        await transitions.WaitAsync(lifetime.Token);
        try
        {
            if(step!=selectionId || closing || deleting || loading)return false;
            loading=true;Editor.IsReadOnly=true;
            try
            {
                await Flush();
                if(closing || step!=selectionId)return false;
                if(app.ActivateNote(note.Id,this))return false;
                SetDocument(note,removed);
                return true;
            }
            finally{loading=false;Editor.IsReadOnly=trash;}
        }
        finally{transitions.Release();}
    }
    void LoadMore(object sender,RoutedEventArgs e){limit+=100;Safe(()=>Reload());}
    async Task Reload(bool selectFirst=false)
    {
        if(!IsLibrary || closing)return;
        if(selectFirst)++selectionId;
        lookup.Cancel();lookup.Dispose();lookup=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var token=lookup.Token;
        string query=search.Text;var scope=Filter;int count=limit;
        bool scopeRequested=selectFirst || searchPending && !refresh.IsEnabled;
        int version=revision;
        var rows=await Task.Run(()=>app.Book.Value.Search(query,token,count+1,scope:scope),token);
        if(token.IsCancellationRequested || query!=search.Text || scope!=Filter)return;
        if(searchPending && !scopeRequested)return;
        searchPending=false;
        if(scopeRequested)selectionId++;
        string? target=!scopeRequested && Results.SelectedItem is Note pending && pending.Id!=current.Id?pending.Id:current.Id;
        selecting=true;
        var match=rows.Take(count).FirstOrDefault(x=>x.Id==target);
        MoreNotes.Visibility=rows.Count>count?Visibility.Visible:Visibility.Collapsed;
        NoMatch.Text=query.Length>0?"No matching notes":scope==NoteScope.Trash?"Trash is empty":scope==NoteScope.Tasks?"No open tasks":scope==NoteScope.Pinned?"No pinned notes":"Create your first note";
        NoMatch.Visibility=rows.Count==0?Visibility.Visible:Visibility.Collapsed;
        // Update only changed cards during autosave, preserving scroll position and focus.
        int visible=Math.Min(count,rows.Count);
        while(shown.Count>visible)shown.RemoveAt(shown.Count-1);
        for(int i=0;i<visible;i++)
        {
            if(i==shown.Count)shown.Add(rows[i]);
            else if(shown[i]!=rows[i])shown[i]=rows[i];
        }
        Results.SelectedItem=match;
        selecting=false;
        if(scopeRequested && match==null && version==revision)
        {
            if(rows.Count>0)Results.SelectedIndex=0;
            else if(scope==NoteScope.Trash || trash || query.Length==0 && scope!=NoteScope.All)
                await Switch(Draft(),false,++selectionId);
        }
    }
    long selectionId;
    async void SelectNote(object sender,SelectionChangedEventArgs e)
    {
        if(selecting || searchPending || Results.SelectedItem is not Note item || closing || deleting)return;
        long step=++selectionId;
        if(current.Id==item.Id && trash==(Filter==NoteScope.Trash))return;
        try
        {
            if(app.ActivateNote(item.Id,this))
            {
                selecting=true;Results.SelectedItem=Results.Items.Cast<Note>().FirstOrDefault(x=>x.Id==current.Id);selecting=false;
                return;
            }
            bool removed=Filter==NoteScope.Trash;
            var note=await Task.Run(()=>app.Book.Value.Get(item.Id,includeTrash:removed));
            if(step!=selectionId || closing || removed!=(Filter==NoteScope.Trash) || note==null || Results.SelectedItem is not Note picked || picked.Id!=item.Id)return;
            if(await Switch(note,removed,step) && !closing)Results.ScrollIntoView(item);
            else if(step==selectionId && !closing)
            {
                selecting=true;Results.SelectedItem=shown.FirstOrDefault(x=>x.Id==current.Id);selecting=false;
            }
        }
        catch(OperationCanceledException){}
        catch(Exception)
        {
            selecting=true;Results.SelectedItem=shown.FirstOrDefault(x=>x.Id==current.Id);selecting=false;
            Report("Couldn’t switch notes. Save or export your changes first.",true);
        }
    }
}
