namespace Lumen;

public partial class Palette
{
    readonly List<Entry> calculations=[];
    bool calculationsLoaded;
    string CalcFile => Path.Combine(app.Root,"calculator.json");
    void EnsureCalculationsLoaded()
    {
        if(calculationsLoaded)return;
        calculationsLoaded=true;
        try
        {
            var saved=Disk.Load<Entry[]>(CalcFile,false);
            if(saved!=null)calculations.AddRange(saved.Where(e=>e!=null && e.Type==Kind.Answer && e.Id.StartsWith("answer:",StringComparison.Ordinal)).Take(100));
        }
        catch { }
    }
    internal void SaveCalculations()
    {
        if(!calculationsLoaded)return;
        var snapshot=calculations.ToArray();
        _ = Task.Run(()=>{ try { Disk.Save(CalcFile,snapshot,false); } catch { } });
    }
    static string NormalizeFormula(string id)=>string.Concat(id.Where(c=>!char.IsWhiteSpace(c))).ToLowerInvariant();
    void RememberAnswer(Entry answer)
    {
        if(answer.Type!=Kind.Answer || !answer.Id.StartsWith("answer:",StringComparison.Ordinal))return;
        EnsureCalculationsLoaded();
        string norm=NormalizeFormula(answer.Id);
        calculations.RemoveAll(x=>NormalizeFormula(x.Id)==norm && x.Target==answer.Target);
        calculations.Insert(0,answer);
        if(calculations.Count>100)calculations.RemoveAt(100);
        SaveCalculations();
    }
    void CalculatorHistory()
    {
        EnsureCalculationsLoaded();
        var history=new CalculationHistory(calculations,SaveCalculations);
        if(!Own(history) || history.Formula==null)return;
        if(!IsVisible)Open();
        Input.Text=history.Formula;Input.CaretIndex=Input.Text.Length;Input.Focus();
    }
    async Task CalculationGallery()
    {
        if(app.Root==Brand.Home)return;
        calculationsLoaded=true;
        calculations.Clear();
        foreach(string text in new[]{"250 * 18%","10 km to miles","72 f to c","250 * 18%"})
            RememberAnswer(Calculator.Evaluate(text)??throw new Exception("Calculation fixture "+text));
        var history=new CalculationHistory(calculations,SaveCalculations){Owner=this};
        history.Show();
        try
        {
            if(history.Count!=3 || history.Selected?.Target!="45")throw new Exception("History order");
            await DrawSurface(history,"Calculator-History",app.Root);
            history.Query="miles";
            if(history.Count!=1 || history.Selected?.Id!="answer:10 km to miles")throw new Exception("History filter");
            history.Remove();
            if(history.Selected!=null || calculations.Count!=2)throw new Exception("History stale item");
            history.Query="";
            if(history.Count!=2)throw new Exception("History reset");
            await File.WriteAllLinesAsync(Path.Combine(app.Root,"calculator-checks.txt"),
                ["PASS recent answers and deduplication","PASS filter by formula","PASS delete selected answer","PASS clear filter"]);
        }
        finally{history.Close();calculations.Clear();}
    }
}

internal sealed class CalculationHistory:WorkspaceWindow
{
    readonly List<Entry> history;
    readonly Action? persist;
    readonly TextBox search;
    readonly ListBox list=Studio.Describe(new ListBox{Style=(Style)App.Current.FindResource("QuietList"),Margin=new(9,7,9,7)},"Calculations");
    readonly StackPanel empty=new(){VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
    readonly TextBlock message=Studio.Text("",14,"Ink",true);
    readonly TextBlock hint=Studio.Text("",12.5,"Muted");
    internal Entry? Selected=>(list.SelectedItem as ListBoxItem)?.Tag as Entry;
    internal int Count=>list.Items.Count;
    internal string Query{set=>search.Text=value;}
    internal string? Formula{get;private set;}
    internal CalculationHistory(List<Entry> items,Action? onChanged=null):base("Calculator History",628,390)
    {
        history=items;persist=onChanged;
        Header.Children.Add(Studio.Search(out search,"Search calculations and answers…",16,false));
        Work.Children.Add(list);Work.Children.Add(empty);
        empty.Children.Add(Studio.Symbol("\uE8EF",25,"Accent"));
        message.TextAlignment=hint.TextAlignment=TextAlignment.Center;
        message.Margin=new(0,10,0,4);empty.Children.Add(message);empty.Children.Add(hint);
        search.TextChanged+=(_,_)=>Refresh();
        list.SelectionChanged+=(_,_)=>Primary(Selected==null?"":"Use expression",Selected==null?null:Reuse);
        PreviewKeyDown+=ActionShortcuts;
        PreviewKeyDown+=(_,e)=>{
            if(Shelf.Opened || e.Handled || Keyboard.Modifiers!=ModifierKeys.None)return;
            if(e.Key is Key.Up or Key.Down && Count>0)
            {
                e.Handled=true;
                list.SelectedIndex=Math.Clamp(list.SelectedIndex+(e.Key==Key.Up?-1:1),0,Count-1);
                list.ScrollIntoView(list.SelectedItem);
            }
            if(e.Key==Key.Enter && (search.IsKeyboardFocused || list.IsKeyboardFocusWithin))
            {e.Handled=true;if(!e.IsRepeat)RunPrimary();}
        };
        Loaded+=(_,_)=>search.Focus();
        Refresh();
    }
    void Refresh()
    {
        list.Items.Clear();
        string[] words=search.Text.Trim().Split(' ',StringSplitOptions.RemoveEmptyEntries);
        foreach(var entry in history)
        {
            string formula=entry.Id[7..];
            string haystack=formula+" "+entry.Target+" "+entry.Subtitle;
            if(!words.All(w=>haystack.Contains(w,StringComparison.OrdinalIgnoreCase)))continue;
            var panel=new DockPanel();
            var result=Studio.Text(entry.Target,15,"Accent",true);
            result.MaxWidth=235;result.ToolTip=entry.Target;
            Studio.Dock(panel,result,Dock.Right);
            var glyph=Studio.Symbol("\uE8EF",15);glyph.Margin=new(3,0,12,0);
            Studio.Dock(panel,glyph,Dock.Left);
            var textStack=new StackPanel{Margin=new(0,0,16,0),VerticalAlignment=VerticalAlignment.Center};
            var label=Studio.Text(formula,14);label.ToolTip=formula;
            textStack.Children.Add(label);
            if(entry.Subtitle!="" && entry.Subtitle!="Calculator")
                textStack.Children.Add(Studio.Text(entry.Subtitle,11.5,"Muted"));
            panel.Children.Add(textStack);
            var row=Studio.Describe(new ListBoxItem{Tag=entry,Content=panel,Padding=new(10,8,10,8)},formula+" equals "+entry.Target);
            row.MouseDoubleClick+=(_,e)=>{if(Selected==entry){e.Handled=true;RunPrimary();}};
            list.Items.Add(row);
        }
        if(Count>0)list.SelectedIndex=0;
        empty.Visibility=Count==0?Visibility.Visible:Visibility.Collapsed;
        message.Text=history.Count==0?"No calculations yet":"No matching calculations";
        hint.Text=history.Count==0?"Type 250 * 18% in the launcher and press Enter.":"Try another expression or answer.";
        Notice("Calculator History  ·  Saved locally");
    }
    private protected override bool Escape()
    {
        if(search.Text=="")return false;
        search.Clear();search.Focus();return true;
    }
    void Reuse(){if(Selected is Entry entry){Formula=entry.Id[7..];DialogResult=true;}}
    internal void Remove(){if(Selected is Entry entry){history.Remove(entry);persist?.Invoke();Refresh();search.Focus();}}
    private protected override IEnumerable<ShelfAction> Actions()
    {
        if(Selected is Entry entry)
        {
            yield return new("Use expression","\uE70F","Enter",Reuse);
            yield return new("Copy answer","\uE8C8","Ctrl + Enter",()=>Copy(entry.Target));
            yield return new("Copy expression","\uE8C8","Ctrl + Shift + C",()=>Copy(entry.Id[7..]));
            yield return new("Remove calculation","\uE74D","Ctrl + Del",Remove,"History",true);
        }
        if(history.Count>0)yield return new("Clear history…","\uE894","",()=>{
            if(MessageBox.Show(this,"Remove all saved calculations?",Title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
            {history.Clear();persist?.Invoke();Refresh();}
        },"History",true);
        yield return new("Search calculations","\uE721","Ctrl + F",()=>{search.Focus();search.SelectAll();});
    }
    void Copy(string value)=>Perform(async token=>{
        await AppState.ClipboardService.Copy(Lumen.Windows.Clip.FromText(value));
        Notice("Copied " + (value.Length>40?value[..40]+"…":value));
    });
}
