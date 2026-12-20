namespace Lumen;

public partial class Palette
{
    string Label(Operation op, Entry item) => op switch
    {
        Operation.Open => "Open", Operation.CopyPath => "Copy path", Operation.CopyFile => "Copy file",
        Operation.Reveal => "Open file location", Operation.Elevate => "Run as administrator",
        Operation.Pin => app.Config.For(item).Pinned ? "Unpin" : "Pin",
        Operation.Edit => "Assign alias or hotkey", Operation.Execute => item.Id == "capture" ? "Save" : item.Type == Kind.Note || item.Id == "settings" ? "Open" : "Run",
        _ => op.ToString()
    };
    async void ClickPrimary(object sender,MouseButtonEventArgs e)
    {
        e.Handled=true;
        try { if(selected!=null && ready==generation)await Execute(selected); }
        catch(Exception ex) { app.Notify(ex.Message); }
    }
    void PickActions(object sender,MouseButtonEventArgs e)
    {
        e.Handled=true;
        if(sender is ListBoxItem{DataContext:ResultSlot row} && ready==generation)
        {Results.SelectedItem=row;manual=true;Actions();}
    }
    void Actions()
    {
        if(paletteActions?.Opened==true){paletteActions.Hide();return;}
        if(ready!=generation || selected is not Row target || target.Item.Actions.Length<2)return;
        if(paletteActions==null)
        {
            paletteActions=new(this,Body);
            paletteActions.Dismissed+=()=>{
                actionTarget=null;
                if(!app.Exiting && IsVisible)
                {
                    Fit(Results.Items.Count,Rows.Take(lines).Count(x=>x.Section!=""));
                    UpdateStatus();
                }
            };
        }
        search.Cancel();
        actionTarget=target;priorSelection=target.Item.Id;
        var operations=target.Item.Actions.Select((op,index)=>{
            var row=new Row(target.Match,false,Width,Label(op,target.Item),op);
            string hotkey=index==0?"Enter":op switch
            {
                Operation.Preview=>"F3",Operation.CopyPath=>"Ctrl C",Operation.Pin=>"Ctrl .",_=>""
            };
            return new ShelfAction(row.Title,row.Glyph,hotkey,async ()=>{
                if(selected?.Item.Id==target.Item.Id && ready==generation)await Execute(row);
            },op is Operation.Pin or Operation.Edit?"Organize":op is Operation.Elevate?"System":"Actions");
        }).ToList();
        if(Body.Height<365)Fit(Math.Min(lines,7));
        Status.Text=target.Item.Title;
        paletteActions.Show(operations);
    }
    string? priorSelection;
    void Back()
    {
        if(paletteActions?.Opened==true)paletteActions.Hide();
        restoreId=actionTarget?.Item.Id??selected?.Item.Id??priorSelection;
        actionTarget=null;priorSelection=null;warmCatalog=null;
        Input.Focus();
        UpdateResults();
    }
    internal async void Direct(Entry entry)
    {
        if (modal || app.Exiting) return;
        if (!IsVisible) previous = Native.GetForegroundWindow();
        try { await Execute(new Row(new(entry,0,[]),false,Width)); }
        catch(Exception ex) { app.Notify(ex.Message); }
    }
    void RecordUse(Entry entry)
    {
        if(app.Exiting)return;
        var config=app.Config.Success(entry, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        if(ReferenceEquals(config,app.Config))return;
        app.Config=config;
        app.Save();
    }
    async Task Execute(Row row)
    {
        if (executing || modal || app.Exiting || IsVisible && ready != generation) return;
        var entry = row.Item;
        var op = row.Op ?? entry.Actions[0];
        var setting = app.Config.For(entry);
        if (op is Operation.Execute or Operation.Paste or Operation.Copy && await PersonalAction(entry,op)) return;
        switch (op)
        {
            case Operation.Preview:
                Own(new PreviewWindow(entry.Target));
                return;
            case Operation.Pin:
                app.Config = app.Config.Update(entry,setting with { Pinned = !setting.Pinned });
                app.Save();
                Back();
                return;
            case Operation.Edit:
                modal = true;
                try { new BindingEditor(entry) { Owner = this, Topmost = true }.ShowDialog(); }
                finally { modal = false; Back(); Input.Focus(); }
                return;
            case Operation.Execute when entry.Id == "settings":
                if (actionTarget != null) Back();
                Settings();
                RecordUse(entry);
                return;
        }
        executing = true;
        Dismiss(false);
        try
        {
            if (entry.Source.StartsWith("browser:"))
            {
                if(!app.Config.Browser || app.Config.Offline && entry.Source!="browser:tab")
                    throw new InvalidOperationException("Opening a browser link is disabled in strict offline mode. Disable in Settings → Privacy.");
                await Companion.Query(entry.Source[8..],"",entry.Target,CancellationToken.None);
                return;
            }
            if (entry.Type is Kind.File or Kind.Folder && !await Task.Run(() => Apps.Local(entry.Target) && Path.Exists(entry.Target)))
            {
                app.Files.Rescan();
                throw new IOException("This item is no longer available.");
            }
            if (op == Operation.Copy)
            {
                await actions.Run(() => { Clipboard.SetText(entry.Target); return true; });
                RememberAnswer(entry);
            }
            else if (entry.Type == Kind.Link && op == Operation.Open)
            {
                if (entry.Source == "web" && app.Config.Offline) throw new IOException("Strict offline mode is on. Disable in Settings → Privacy.");
                await actions.Run(() =>
                {
                    if (entry.Source == "path" && (!Apps.Local(entry.Target) || !Path.Exists(entry.Target))) throw new IOException("Location unavailable.");
                    using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(entry.Target) { UseShellExecute = true });
                    return true;
                });
            }
            else if (op == Operation.CopyFile)
                await actions.Run(() => { Clipboard.SetFileDropList(new System.Collections.Specialized.StringCollection { entry.Target }); return true; });
            else if (op == Operation.CopyPath) await actions.Run(() => { Clipboard.SetText(Apps.Location(entry)); return true; });
            else await actions.Run(() => Apps.Launch(entry, op));
            if (op is Operation.Open or Operation.Execute or Operation.Elevate || entry.Type == Kind.Symbol)
                RecordUse(entry);
        }
        catch (Exception e) { app.Notify(e.Message); }
        finally { executing = false; }
    }
    internal static async Task WriteText(string text)
    {
        for (int i = 0;;i++)
        {
            try { Clipboard.SetText(text); return; }
            catch (System.Runtime.InteropServices.COMException) when (i < 4) { await Task.Delay(35); }
        }
    }
}
