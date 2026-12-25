using System.Windows.Automation;
using ClipboardItem = Lumen.Windows.Clip;

namespace Lumen;

public partial class ClipWindow
{
    const int PreviewMax=32_768;
    ClipboardItem? variantSource,variantValue;
    ClipVariant[] variants=[];
    CancellationTokenSource? variantJob;
    bool filteringVariants;
    string historySearch="";
    int historyCaret,historySelection;
    bool InVariants=>variantSource!=null;
    bool VariantPastes=>canPaste && !app.Clips.PrimaryCopy;
    bool EditingCopy=>!VariantOutput.IsReadOnly;
    bool CanEditCopy=>variantValue is {Formatted:false,Files:null,Text.Length:<=PreviewMax};
    ClipVariant? Variant=>(VariantList.SelectedItem as ListBoxItem)?.Tag as ClipVariant;

    void EnterVariants(ClipboardItem source,ClipVariant[] choices)
    {
        historySearch=SearchBox.Text;historyCaret=SearchBox.SelectionStart;historySelection=SearchBox.SelectionLength;
        variantSource=source;variants=choices;
        previewing.Cancel();
        TypeButton.Visibility=Pause.Visibility=FilterStrip.Visibility=Browser.Visibility=Visibility.Collapsed;
        VariantPanel.Visibility=VariantBadge.Visibility=Visibility.Visible;
        VariantBadge.Text=VariantPastes?"Paste as":"Copy as";
        Prompt.Text="Find a format or transformation…";
        Studio.Describe(SearchBox,Prompt.Text);
        Status.Text="Transform a copy";
        if(SearchBox.Text=="")FilterVariants();else SearchBox.Clear();
        SearchBox.Focus();
    }
    void ExitVariants()
    {
        if(!InVariants || running)return;
        VariantList.IsEnabled=SearchBox.IsEnabled=true;VariantOutput.IsUndoEnabled=false;
        ResetVariantJob();
        VariantPanel.Visibility=VariantBadge.Visibility=Visibility.Collapsed;
        TypeButton.Visibility=Pause.Visibility=Browser.Visibility=Visibility.Visible;
        variantValue=null;variants=[];
        VariantList.Items.Clear();
        VariantOutput.IsReadOnly=true;VariantOutput.Clear();
        Prompt.Text="Search clipboard history…";
        Studio.Describe(SearchBox,"Search clipboard history");
        SearchBox.Text=historySearch;SearchBox.Select(historyCaret,historySelection);
        variantSource=null;
        RefreshState();Highlight();PrimaryKey.Text="↵";SearchBox.Focus();
        Primary.IsEnabled=Current!=null;
        PrimaryDivider.Visibility=Primary.Visibility=Primary.IsEnabled?Visibility.Visible:Visibility.Collapsed;
        if(refreshQueued){refreshQueued=false;Reload(true);}
        else if(Current!=null)SelectClip(Clips,null);
    }
    void ResetVariantJob()
    {
        variantJob?.Cancel();variantJob?.Dispose();variantJob=null;
    }
    void FilterVariants()
    {
        if(filteringVariants || variants.Length==0)return;
        filteringVariants=true;
        try
        {
            VariantList.Items.Clear();
            var words=SearchBox.Text.Trim().Split(' ',StringSplitOptions.RemoveEmptyEntries);
            string? group=null;
            foreach(var choice in variants)
            {
                if(!words.All(word=>(choice.Title+" "+choice.Group+" "+choice.Id).Contains(word,StringComparison.OrdinalIgnoreCase)))continue;
                var row=new DockPanel();
                string symbol=choice.Id switch
                {
                    "tasks"=>"\uE73A","unique"=>"\uE8C8","sort"=>"\uE8CB","single"=>"\uE8E4",
                    "trim"=>"\uE8C6","comma"=>"\uE97C","blank"=>"\uE738",
                    _=>choice.Group switch
                    {
                    "Link"=>"\uE71B","Email"=>"\uE715","Color"=>"\uE790","Files"=>"\uE8A5","JSON"=>"\uE943",
                    "Lines"=>"\uE8FD","Format"=>"\uE8C1",_=>"\uE8E9"
                    }
                };
                var icon=Studio.Symbol(symbol,14);icon.Width=18;icon.Margin=new(0,0,10,0);
                icon.Foreground=IconBrush(choice.Group);Studio.Dock(row,icon,Dock.Left);
                row.Children.Add(Studio.Text(choice.Title,13.5));
                var item=Studio.Describe(new ListBoxItem{Content=row,Tag=choice,Cursor=Cursors.Hand,Padding=new(9,8,8,8),
                    Margin=new(0,group!=null && group!=choice.Group?7:0,0,0)},choice.Title);
                item.MouseDoubleClick+=(_,e)=>{e.Handled=true;if(Variant==choice)UseVariant(VariantPastes);};
                VariantList.Items.Add(item);
                group=choice.Group;
            }
            if(VariantList.Items.Count>0)
            {
                VariantList.SelectedIndex=0;
                VariantList.ScrollIntoView(VariantList.SelectedItem);
            }
        }
        finally{filteringVariants=false;}
        VariantSelected(VariantList,null);
    }
    void VariantButton(bool enabled)
    {
        PrimaryTitle.Text=EditingCopy?"Copy edited text":VariantPastes?"Paste":"Copy to Clipboard";
        PrimaryKey.Text=EditingCopy?"Ctrl ↵":"↵";
        Primary.IsEnabled=enabled;
        PrimaryDivider.Visibility=Primary.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
    }
    async void VariantSelected(object sender,SelectionChangedEventArgs? args)
    {
        if(filteringVariants || variantSource is not ClipboardItem source || variants.Length==0)return;
        ResetVariantJob();
        variantValue=null;VariantOutput.IsReadOnly=true;
        Status.Text="Transform a copy";
        VariantOutput.Clear();VariantSize.Text="";VariantNote.Text="";VariantButton(false);
        if(Variant is not ClipVariant choice)
        {
            VariantTitle.Text="No matching formats";
            VariantNote.Text="Try another search or press Esc to go back.";return;
        }
        VariantTitle.Text=choice.Title;
        variantJob=CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
        var token=variantJob.Token;
        try
        {
            var output=await Task.Run(()=>ClipVariants.Convert(source,choice.Id,token),token);
            if(token.IsCancellationRequested || Variant!=choice || !InVariants)return;
            int size=output.Text.Length;
            int end=Math.Min(size,PreviewMax);
            if(end<size && char.IsHighSurrogate(output.Text[end-1]))end--;
            VariantOutput.Text=output.Text[..end];VariantOutput.ScrollToHome();
            VariantSize.Text=output.Files is { } files?$"{files.Length:N0} file"+(files.Length==1?"":"s"):
                $"{size:N0} character"+(size==1?"":"s");
            VariantNote.Text=(end<size?"Preview shortened. Full result will be used. ":string.Empty)+
                (output.Formatted?"Text preview only. Formatting is preserved.":output.Files!=null?"File references will be used.":"The original entry stays unchanged.");
            variantValue=output;
            Status.Text=CanEditCopy?"Edit this copy  ·  Ctrl E":"Transform a copy";
            VariantButton(true);
        }
        catch(OperationCanceledException){}
        catch(Exception ex)
        {
            if(token.IsCancellationRequested)return;
            VariantNote.Text=ex switch
            {
                System.Text.Json.JsonException json=>$"Invalid JSON at line {json.LineNumber+1}, byte {json.BytePositionInLine+1}.",
                FormatException=>ex.Message,
                _=>"This transformation isn’t available for the current entry."
            };
        }
    }
    void EditCopy()
    {
        if(!CanEditCopy || running)return;
        VariantOutput.IsReadOnly=false;
        VariantOutput.MaxLength=PreviewMax;
        VariantOutput.IsUndoEnabled=true;
        VariantNote.Text="Editing this copy only. Esc discards your edits.";
        VariantTitle.Text="Edit copy";VariantSize.Text="";
        Status.Text=canPaste?"Paste  ·  Ctrl Shift Enter":"Edit copy";
        VariantButton(true);
        VariantList.IsEnabled=SearchBox.IsEnabled=false;ResetQuery.Visibility=Visibility.Collapsed;
        VariantOutput.Focus();VariantOutput.CaretIndex=VariantOutput.Text.Length;
    }
    void CancelEdit()
    {
        VariantOutput.IsUndoEnabled=false;
        VariantList.IsEnabled=SearchBox.IsEnabled=true;
        ResetQuery.Visibility=SearchBox.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
        SearchBox.Focus();VariantSelected(VariantList,null);
    }
    void VariantActions()
    {
        if(running)return;
        var actions=new List<ShelfAction>();
        if(variantValue!=null)
        {
            if(canPaste)actions.Add(new("Paste into previous app","\uE77F","Ctrl + Shift + Enter",()=>UseVariant(true)));
            actions.Add(new("Copy to clipboard","\uE8C8","Ctrl + Enter",()=>UseVariant(false)));
            if(!EditingCopy && CanEditCopy)actions.Add(new("Edit this copy","\uE70F","Ctrl + E",EditCopy));
        }
        if(EditingCopy)actions.Add(new("Discard edits","\uE711","Esc",CancelEdit));
        else actions.Add(new("Back to history","\uE72B","Esc",ExitVariants));
        shelf.Show(actions);
    }
    ClipboardItem? Outgoing()
    {
        if(!EditingCopy)return variantValue;
        return VariantOutput.Text is {Length:>0} text && !text.Contains('\0')?ClipboardItem.FromText(text):null;
    }
    async void UseVariant(bool paste)
    {
        if(!InVariants || closing || running || variantValue==null || paste && !canPaste)return;
        var result=Outgoing();
        if(result==null){VariantNote.Text="Type some text first.";return;}
        running=true;
        try
        {
            await Transfer(result,paste,id:Current?.Item.Id);
        }
        catch(Exception ex){if(!closing)VariantNote.Text=ex.Message;}
        finally{running=false;}
    }
    void VariantKeys(KeyEventArgs e,ModifierKeys mods)
    {
        if(e.Key==Key.Escape)
        {
            e.Handled=true;
            if(EditingCopy)CancelEdit();else ExitVariants();
            return;
        }
        if(mods==ModifierKeys.Control && e.Key==Key.K){e.Handled=true;VariantActions();return;}
        if(e.Key==Key.Enter && (mods==ModifierKeys.Control || mods==(ModifierKeys.Control|ModifierKeys.Shift)))
        {e.Handled=true;if(!e.IsRepeat)UseVariant(mods.HasFlag(ModifierKeys.Shift));return;}
        if(EditingCopy)return;
        if(mods==ModifierKeys.Control && e.Key==Key.F){e.Handled=true;SearchBox.Focus();SearchBox.SelectAll();return;}
        if(mods==ModifierKeys.Control && e.Key==Key.E){e.Handled=true;EditCopy();return;}
        if(mods!=ModifierKeys.None)return;
        if(e.Key==Key.Enter && (SearchBox.IsKeyboardFocused || VariantList.IsKeyboardFocusWithin))
        {e.Handled=true;if(!e.IsRepeat)UseVariant(VariantPastes);return;}
        if(e.Key is Key.Up or Key.Down or Key.PageUp or Key.PageDown && !VariantOutput.IsKeyboardFocused)
        {
            e.Handled=true;
            Move(VariantList,e.Key switch{Key.Up=>-1,Key.Down=>1,Key.PageUp=>-6,_=>6});SearchBox.Focus();
        }
    }
}
