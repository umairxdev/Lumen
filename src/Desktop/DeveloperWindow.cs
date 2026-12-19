using System.Text;
using System.Text.Json;
using System.Windows.Automation;

namespace Lumen;

public sealed class DeveloperWindow:WorkspaceWindow
{
    const int PreviewLength=65_536;
    readonly ComboBox tools;
    readonly TextBox input=Area("Input",false),output=Area("Result",true);
    readonly TextBlock hint=Paragraph("",13),message=Paragraph("",13);
    readonly TextBlock sourceInfo=Studio.Text("",11.5,"Muted"),resultInfo=Studio.Text("",11.5,"Muted");
    readonly TextBlock messageTitle=Studio.Text("",14,"Ink",true);
    readonly TextBlock sign=Studio.Symbol("\uE943",23);
    readonly StackPanel empty=new(){VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,Margin=new(16,0,16,12),MaxWidth=315};
    readonly Border swatch=new(){Height=17,Width=26,CornerRadius=new(5),BorderThickness=new(1),Margin=new(0,0,8,0),Visibility=Visibility.Collapsed};
    readonly Border left,right;
    readonly nint target;
    readonly SemaphoreSlim worker=new(1);
    CancellationTokenSource? pending;
    string tool,result="";
    int errorIndex=-1;
    internal string? PasteResult {get;private set;}
    internal bool Ready=>pending==null;
    internal string InputText {get=>input.Text;set=>input.Text=value;}
    internal string OutputText=>result;
    internal string CurrentTool {get=>tool;set=>tools.SelectedItem=value;}
    internal string Issue {get;private set;}="";
    bool uuid=>tool=="New UUID";
    bool timed=>tool=="Timestamp" && input.Text.Trim()=="";

    public DeveloperWindow(string action,nint target):base("Developer Tools",774,467)
    {
        this.target=target;
        tool=Developer.Names.Contains(action)?action:Developer.Names[0];
        tools=Studio.Describe(Studio.Options(Developer.Names,tool,op=>{tool=op;Refresh();},205),"Tool");
        tools.VerticalAlignment=VerticalAlignment.Center;
        tools.ToolTip="Choose a tool (Ctrl + P)";
        Studio.Dock(Header,tools,Dock.Right);
        var title=Studio.Text("Developer Tools",16,"Ink",true);title.Margin=new(9,0,0,0);
        Header.Children.Add(title);
        swatch.SetResourceReference(Border.BorderBrushProperty,"Rule");
        hint.VerticalAlignment=VerticalAlignment.Top;hint.Margin=new(3,0,0,0);
        hint.IsHitTestVisible=false;
        messageTitle.HorizontalAlignment=HorizontalAlignment.Center;
        messageTitle.Margin=new(0,11,0,5);message.TextAlignment=TextAlignment.Center;
        empty.Children.Add(sign);empty.Children.Add(messageTitle);empty.Children.Add(message);
        AutomationProperties.SetLiveSetting(message,AutomationLiveSetting.Polite);
        left=Pane(input,"Input",sourceInfo,hint);
        right=Pane(output,"Result",resultInfo,empty);
        right.SetResourceReference(Border.BackgroundProperty,"Inset");
        right.SetResourceReference(Border.BorderBrushProperty,"GlassRule");
        Work.Children.Add(left);Work.Children.Add(right);
        Work.SizeChanged+=(_,_)=>ArrangePanes();
        input.TextChanged+=(_,_)=>Refresh(true);
        DataObject.AddPastingHandler(input,(_,e)=>
        {
            if(e.DataObject.GetData(DataFormats.UnicodeText) is string value &&
               value.Length+input.Text.Length-input.SelectionLength>Developer.Limit)
            {
                e.CancelCommand();Notice("Paste up to 2 million characters.",true);
            }
        });
        Loaded+=(_,_)=>{Refresh();(uuid?output:input).Focus();};
        PreviewKeyDown+=ActionShortcuts;
    }

    static TextBox Area(string caption,bool readOnly)
    {
        var box=Studio.Describe(new TextBox
        {
            BorderThickness=new(0),Background=Brushes.Transparent,Padding=new(0),
            TextWrapping=TextWrapping.Wrap,FontFamily=new("Cascadia Mono, Consolas"),
            FontSize=13.5,AcceptsReturn=true,IsReadOnly=readOnly,IsUndoEnabled=!readOnly,UndoLimit=readOnly?0:40,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalContentAlignment=VerticalAlignment.Top
        },caption);
        TextBlock.SetLineHeight(box,20);
        return box;
    }
    Border Pane(TextBox editor,string caption,TextBlock count,FrameworkElement overlay)
    {
        var main=new DockPanel{Margin=new(17,14,15,14)};
        var head=new DockPanel{Margin=new(2,0,3,14)};
        var label=Studio.Text(caption,12.5,"Muted",true);
        if(editor==output)Studio.Dock(head,swatch,Dock.Left);
        Studio.Dock(head,label,Dock.Left);
        count.HorizontalAlignment=HorizontalAlignment.Right;
        head.Children.Add(count);
        Studio.Dock(main,head,Dock.Top);
        var body=new Grid{Background=Brushes.Transparent};
        body.Children.Add(editor);body.Children.Add(overlay);
        main.Children.Add(body);
        body.MouseLeftButtonDown+=(_,_)=>editor.Focus();
        editor.GotKeyboardFocus+=(_,_)=>label.SetResourceReference(TextBlock.ForegroundProperty,"Accent");
        editor.LostKeyboardFocus+=(_,_)=>label.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
        return new(){Child=main};
    }
    void ArrangePanes()
    {
        bool stacked=Work.ActualWidth<654 && !uuid;
        Work.ColumnDefinitions.Clear();Work.RowDefinitions.Clear();
        if(!uuid)
        {
            if(stacked){Work.RowDefinitions.Add(new());Work.RowDefinitions.Add(new());}
            else{Work.ColumnDefinitions.Add(new());Work.ColumnDefinitions.Add(new());}
        }
        Grid.SetColumn(right,!stacked && !uuid?1:0);Grid.SetRow(right,stacked?1:0);
        right.BorderThickness=uuid?new(0):stacked?new(0,1,0,0):new(1,0,0,0);
        left.Visibility=uuid?Visibility.Collapsed:Visibility.Visible;
        output.FontSize=uuid?17:13.5;
        output.TextAlignment=uuid?TextAlignment.Center:TextAlignment.Left;
        output.VerticalContentAlignment=uuid?VerticalAlignment.Center:VerticalAlignment.Top;
        TextBlock.SetLineHeight(output,uuid?26:20);
    }
    void Feedback(string title,string text,bool error=false)
    {
        Issue=error?text:"";
        sign.Text=error?"\uE7BA":"\uE943";
        sign.SetResourceReference(TextBlock.ForegroundProperty,error?"Alert":"Muted");
        messageTitle.Text=title;message.Text=text;
        empty.Visibility=Visibility.Visible;
        output.Visibility=Visibility.Collapsed;
    }
    static string Stats(string text)
    {
        if(text.Length==0)return "";
        int lines=1+text.AsSpan().Count('\n');
        int bytes=Encoding.UTF8.GetByteCount(text);
        return (lines>1?$"{lines:N0} lines  ·  ":"")+(bytes>=1024?$"{bytes/1024d:0.#} KB":bytes==1?"1 byte":$"{bytes} bytes");
    }
    static string Error(Exception e)=>e switch
    {
        JsonException j=>$"Line {(j.LineNumber??0)+1}, byte {(j.BytePositionInLine??0)+1}. "+j.Message.Split(" LineNumber:",2)[0],
        DecoderFallbackException=>"The decoded bytes are not UTF-8 text.",
        _=>e.Message
    };
    async void Refresh(bool editing=false)
    {
        pending?.Cancel();pending=null;
        var op=tool;
        var text=uuid?"":input.Text;
        if(!editing)ArrangePanes();
        hint.Text=Developer.Hint(op);
        AutomationProperties.SetHelpText(input,hint.Text);
        hint.Visibility=text==""?Visibility.Visible:Visibility.Collapsed;
        swatch.Visibility=Visibility.Collapsed;
        sourceInfo.Text="";resultInfo.Text="";
        result="";output.Clear();Issue="";errorIndex=-1;
        Primary("",null);
        Notice("Choose a tool  ·  Ctrl P");
        if(text.Length==0 && !uuid && op!="Timestamp")
        {
            Feedback("Waiting for input","Results update as you type.");
            Primary("Try example",UseExample,"F2");return;
        }
        empty.Visibility=Visibility.Collapsed;output.Visibility=Visibility.Visible;
        using var mine=CancellationTokenSource.CreateLinkedTokenSource(Stop.Token);
        pending=mine;
        try
        {
            if(editing)await Task.Delay(text.Length<8192?85:180,mine.Token);
            await worker.WaitAsync(mine.Token);
            try
            {
                var data=await Task.Run(()=>
                {
                    var value=Developer.ConvertText(op,text);
                    if(value.Contains('\0'))throw new FormatException("The result contains a null character and cannot be placed on the Windows clipboard.");
                    if(value.Length>8_000_000)throw new FormatException("Use a smaller input. The output exceeds 8 million characters.");
                    return (value,source:Stats(text),details:Stats(value));
                },mine.Token);
                mine.Token.ThrowIfCancellationRequested();
                sourceInfo.Text=data.source;
                resultInfo.Text=data.details;
                result=data.value;
            }
            finally{worker.Release();}
            if(result.Length==0){Feedback("Empty result","This input converts to an empty string.");return;}
            if(result.Length>PreviewLength)
            {
                int length=char.IsHighSurrogate(result[PreviewLength-1])?PreviewLength-1:PreviewLength;
                output.Text=result[..length];
                Notice("Preview only  ·  Copy takes the full result");
            }
            else
            {
                output.Text=result;
                if(uuid || timed)Notice("F5 to refresh");
                else if(op=="JSON to CSV")Notice("Check formulas before opening in a spreadsheet");
                else if(op=="CSV to JSON")Notice("Cell values stay as text");
                else if(op=="Timestamp")Notice(long.TryParse(result,out _)?"Unix seconds":"UTC");
                else if(Developer.Inverse(op)!=null && result.Length<=Developer.Limit)Notice("Reverse conversion  ·  Ctrl R");
            }
            output.ScrollToHome();
            if(op=="Convert Color")
            {
                var color=(Color)ColorConverter.ConvertFromString(result[..7]);
                swatch.Background=new SolidColorBrush(color);swatch.Visibility=Visibility.Visible;
            }
            Primary("Copy result",Copy,"Ctrl  Enter");
        }
        catch(OperationCanceledException)when(mine.IsCancellationRequested){}
        catch(Exception e)when(!mine.IsCancellationRequested)
        {
            result="";output.Clear();
            Feedback("Check your input",Error(e),true);
            if(e is JsonException{LineNumber:long line,BytePositionInLine:long offset})
            {
                errorIndex=Developer.JsonPosition(text,line,offset);
                Primary("Go to error",GoToError,"Ctrl  G");
            }
            else Primary("Select input",SelectInput,"Ctrl  L");
        }
        catch(Exception)when(mine.IsCancellationRequested){}
        finally{if(pending==mine)pending=null;}
    }
    void SelectInput(){input.Focus();input.SelectAll();}
    internal string SelectedError=>input.SelectedText;
    internal void GoToError()
    {
        if(errorIndex<0 || errorIndex>input.Text.Length)return;
        input.Focus();
        int take=errorIndex==input.Text.Length?0:char.IsSurrogatePair(input.Text,errorIndex)?2:1;
        input.Select(errorIndex,take);
        var line=input.GetLineIndexFromCharacterIndex(errorIndex);
        if(line>=0)input.ScrollToLine(line);
    }
    void Copy()
    {
        if(result=="")return;
        string copy=result;
        Perform(async _=>{await AppState.ClipboardService.Copy(Lumen.Windows.Clip.FromText(copy));if(copy==result)Notice("Copied result");});
    }
    void Insert()
    {
        if(result=="" || !Native.IsWindow(target))return;
        PasteResult=result;DialogResult=true;
    }
    void Supply(string text)
    {
        if(text.Length>Developer.Limit){Notice("Use up to 2 million characters.",true);return;}
        input.Focus();
        input.SelectAll();input.SelectedText=text;input.CaretIndex=text.Length;
        input.ScrollToHome();
    }
    internal void UseExample()=>Supply(Developer.Example(tool));
    void Read(bool selection)
    {
        var previous=input.Text;
        var op=tool;
        Perform(async stop=>
        {
            var text=selection?await SelectionText.Read(this,target):await AppState.ClipboardService.ReadText();
            stop.ThrowIfCancellationRequested();
            if(previous!=input.Text || op!=tool)return;
            if(string.IsNullOrEmpty(text)){Notice("No text to read.",true);return;}
            Supply(text);
        });
    }
    internal void Reverse()
    {
        if(result=="" || result.Length>Developer.Limit || Developer.Inverse(tool) is not string reverse)return;
        var value=result;
        tools.SelectedItem=reverse;
        Supply(value);
    }
    private protected override IEnumerable<ShelfAction> Actions()
    {
        if(result!="")
        {
            yield return new("Copy result","\uE8C8","Ctrl + Enter",Copy);
            if(target!=0)yield return new("Paste into previous app","\uE77F","Ctrl + Shift + Enter",Insert);
            if(result.Length<=Developer.Limit && Developer.Inverse(tool)!=null)
                yield return new("Reverse conversion","\uE8AB","Ctrl + R",Reverse);
            if(!uuid && result.Length<=Developer.Limit)
                yield return new("Use result as input","\uE845","Ctrl + U",()=>Supply(result));
        }
        if(uuid || timed)yield return new(uuid?"Generate another UUID":"Refresh time","\uE72C","F5",()=>Refresh());
        if(!uuid)
        {
            if(errorIndex>=0)yield return new("Go to error","\uE7BA","Ctrl + G",GoToError,"Input");
            yield return new("Read clipboard","\uE77F","Ctrl + Shift + V",()=>Read(false),"Input");
            if(target!=0)yield return new("Read selected text","\uE8E9","Ctrl + Shift + S",()=>Read(true),"Input");
            yield return new("Try example","\uE82D","F2",UseExample,"Input");
            yield return new("Select input","\uE8B3","Ctrl + L",SelectInput,"Input");
            if(input.Text!="")yield return new("Clear input","\uE894","",()=>Supply(""),"Input");
        }
        yield return new("Choose a tool","\uE713","Ctrl + P",()=>{tools.Focus();tools.IsDropDownOpen=true;},"Tools");
        foreach(var op in Developer.Names.Where(x=>x!=tool))
            yield return new(op,"\uE943","",()=>tools.SelectedItem=op,"Switch to");
    }
}
