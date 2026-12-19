using System.Windows.Automation;

namespace Lumen;

public partial class NoteWindow
{
    TextBox find=null!;
    readonly TextBox replacement=new(){Height=32,VerticalContentAlignment=VerticalAlignment.Center,MaxLength=8192};
    readonly TextBlock matches=Studio.Text("",11.5,"Muted");
    readonly DockPanel replaceBar=new(){Margin=new(0,5,0,0)};
    Button enableReplace=null!,replaceOne=null!,replaceAll=null!,caseButton=null!,prior=null!,following=null!;
    NoteSearch? hits;
    CancellationTokenSource? matching;
    bool matchCase;
    void BuildFind()
    {
        var panel=new StackPanel();
        FindBar.Children.Add(panel);
        var header=new DockPanel();
        var searchField=Studio.Search(out find,"Find in note");
        find.MaxLength=8192;
        enableReplace=Studio.Icon("\uE76C","Show replacement field (Ctrl + H)",ToggleReplace,11);
        Studio.Dock(header,enableReplace,Dock.Left);
        Studio.Dock(header,Studio.Icon("\uE711","Close find (Esc)",()=>FindVisible(false),10),Dock.Right);
        following=Studio.Icon("\uE70D","Next match (F3)",()=>Find(false),11);
        prior=Studio.Icon("\uE70E","Previous match (Shift + F3)",()=>Find(true),11);
        Studio.Dock(header,following,Dock.Right);
        Studio.Dock(header,prior,Dock.Right);
        matches.Margin=new(8,0,5,0);
        AutomationProperties.SetLiveSetting(matches,AutomationLiveSetting.Polite);
        Studio.Dock(header,matches,Dock.Right);
        var aa=Studio.Describe(new Button{Width=33,Content="Aa",ToolTip="Match case",Style=(Style)FindResource("QuietButton"),
            Padding=new(4,2,4,2),Margin=new(4,0,0,0),FontSize=12.5},"Match case");
        caseButton=aa;
        CaseStyle();
        aa.Click+=(_,_)=>{matchCase=!matchCase;CaseStyle();QueryNote(true);find.Focus();};
        Studio.Dock(header,aa,Dock.Right);
        header.Children.Add(searchField);
        panel.Children.Add(header);
        replaceBar.Visibility=Visibility.Collapsed;
        var entry=new Grid();
        Studio.Describe(replacement,"Replace with");
        entry.Children.Add(replacement);
        var placeholder=Studio.Text("Replace with",12.5,"Muted");
        placeholder.Margin=new(10,0,7,0);placeholder.IsHitTestVisible=false;
        entry.Children.Add(placeholder);
        replacement.TextChanged+=(_,_)=>placeholder.Visibility=replacement.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        replaceOne=Studio.Small("Replace",()=>ChangeMatch(false));replaceOne.ToolTip="Replace current match (Enter)";
        replaceAll=Studio.Small("All",()=>ChangeMatch(true));replaceAll.ToolTip="Replace all matches (Ctrl + Enter)";
        Studio.Describe(replaceAll,"Replace all matches");
        foreach(var button in new[]{replaceAll,replaceOne})
        {
            button.Margin=new(5,0,0,0);
            Studio.Dock(replaceBar,button,Dock.Right);
        }
        replaceBar.Children.Add(entry);
        panel.Children.Add(replaceBar);
        FindBar.SizeChanged+=(_,_)=>{
            bool small=FindBar.ActualWidth<343;
            replaceBar.Margin=new(small || trash?0:30,5,0,0);
            replaceAll.Content=small?"All":"Replace all";
            matches.Visibility=small?Visibility.Collapsed:Visibility.Visible;
            prior.Visibility=following.Visibility=small?Visibility.Collapsed:Visibility.Visible;
            caseButton.Visibility=FindBar.ActualWidth<245?Visibility.Collapsed:Visibility.Visible;
        };
        find.TextChanged+=(_,_)=>QueryNote(true);
        find.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Enter){e.Handled=true;Find(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));}
            else if(e.Key==Key.Tab && Keyboard.Modifiers==ModifierKeys.None && replaceBar.IsVisible)
            {e.Handled=true;replacement.Focus();replacement.SelectAll();}
        };
        replacement.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Enter){e.Handled=true;if(!e.IsRepeat)ChangeMatch(Keyboard.Modifiers==ModifierKeys.Control);}
        };
    }
    void CaseStyle()
    {
        caseButton.SetResourceReference(ForegroundProperty,matchCase?"Accent":"Muted");
        caseButton.FontWeight=matchCase?FontWeights.Bold:FontWeights.Normal;
        AutomationProperties.SetName(caseButton,matchCase?"Match case on":"Match case off");
    }
    void HideFind()
    {
        matching?.Cancel();hits=null;FindBar.Visibility=Visibility.Collapsed;
    }
    void ToggleReplace()
    {
        if(trash)return;
        ShowReplace(!replaceBar.IsVisible);
        if(replaceBar.IsVisible)replacement.Focus();else find.Focus();
    }
    void ShowReplace(bool show)
    {
        enableReplace.Visibility=trash?Visibility.Collapsed:Visibility.Visible;
        replaceBar.Visibility=show && !trash?Visibility.Visible:Visibility.Collapsed;
        enableReplace.Content=Studio.Symbol(show?"\uE70D":"\uE76C",11,"Muted");
        enableReplace.ToolTip=show?"Hide replacement field":"Show replacement field (Ctrl + H)";
        Studio.Describe(enableReplace,enableReplace.ToolTip.ToString()!);
    }
    void FindVisible(bool visible,bool replace=false)
    {
        if(!visible){HideFind();FocusDocument();return;}
        if(loading || closing || deleting)return;
        var selected=preview?Preview.Selection.Text:Editor.SelectedText;
        if(preview)ShowPreview(false);
        FindBar.Visibility=Visibility.Visible;
        ShowReplace(replace);
        if(selected.Length is >0 and <=8192 && !selected.Contains('\n') && !selected.Contains('\r'))find.Text=selected;
        QueryNote(true);
        if(replace && !trash && find.Text!=""){replacement.Focus();replacement.SelectAll();}
        else {find.Focus();find.SelectAll();}
    }
    void MatchCount(int index=-1)
    {
        bool found=hits is {Count:>0};
        prior.IsEnabled=following.IsEnabled=found;
        replaceOne.IsEnabled=replaceAll.IsEnabled=found && !trash && !loading;
        matches.Text=find.Text==""?"":hits==null?"…":found?index<0?$"{hits.Count:N0}":$"{index+1:N0} / {hits.Count:N0}":"No matches";
        AutomationProperties.SetHelpText(find,matches.Text);
    }
    async void QueryNote(bool select)
    {
        if(!FindBar.IsVisible || updating || closing)return;
        matching?.Cancel();hits=null;
        MatchCount();
        var word=find.Text;
        if(word.Length==0)return;
        string body=Editor.Text;
        bool exact=matchCase;
        using var mine=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        matching=mine;
        try
        {
            var data=body.Length<120000?new NoteSearch(body,word,exact):
                await Task.Run(()=>new NoteSearch(body,word,exact,mine.Token),mine.Token);
            if(mine.IsCancellationRequested)return;
            hits=data;
            if(select)SelectHit(data.AtOrAfter(Editor.SelectionStart));else MatchCount();
        }
        catch(OperationCanceledException){}
        catch(Exception){if(!mine.IsCancellationRequested)Report("Couldn’t search this note.",true);}
        finally{if(matching==mine)matching=null;}
    }
    void SelectHit(int index)
    {
        MatchCount(index);
        if(hits==null || index<0)return;
        Editor.IsInactiveSelectionHighlightEnabled=true;
        Editor.Select(hits[index],hits.Term.Length);
        int line=Editor.GetLineIndexFromCharacterIndex(hits[index]);
        if(line>=0)Editor.ScrollToLine(line);
    }
    void Find(bool backwards)
    {
        if(hits==null)return;
        int index=backwards?hits.Before(Editor.SelectionStart):hits.AtOrAfter(Editor.SelectionStart+Editor.SelectionLength);
        SelectHit(index);
    }
    void ChangeMatch(bool all)
    {
        var data=hits;
        if(!replaceBar.IsVisible || trash || deleting || loading || closing || preview || data==null || data.Count==0 || data.Body!=Editor.Text)return;
        try
        {
            int index=data.AtOrAfter(Editor.SelectionStart);
            if(!all && (Editor.SelectionStart!=data[index] || Editor.SelectionLength!=data.Term.Length))
            {SelectHit(index);return;}
            var edit=all?data.SubstituteAll(replacement.Text):data.Substitute(index,replacement.Text);
            if(edit==null)return;
            Replace(edit);
            if(all)
            {
                Report($"Replaced {data.Count:N0} "+(data.Count==1?"match":"matches")+"  ·  Ctrl Z to undo");
                Editor.Focus();
            }
            else
            {
                if(hits!=null)SelectHit(hits.AtOrAfter(Editor.SelectionStart));
                replacement.Focus();
            }
        }
        catch(InvalidOperationException e){Report(e.Message,true);}
    }
}
