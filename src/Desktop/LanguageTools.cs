using System.Windows.Automation;
using System.Windows.Automation.Text;
using Engine=Lumen.Windows.Language;
using ClipboardItem=Lumen.Windows.Clip;

namespace Lumen;

public partial class Palette
{
    async Task OpenLanguage(string command)
    {
        if(command=="models"){Own(new ModelsWindow());return;}
        var target=previous;
        var dictation=command=="dictation";
        LanguageWindow form=dictation ? new DictationWindow() : new TranslationWindow(target);
        if(Own(form) && form.Result is string text)
        {
            Dismiss(false);
            await app.ClipboardService.Paste(ClipboardItem.FromText(text),target);
        }
    }
}
public static class SelectionText
{
    public static async Task<string> Read(Window window,nint target)
    {
        if(!Native.IsWindow(target))throw new InvalidOperationException("Select text in another app first.");
        var top=window.Topmost;
        window.Topmost=false;
        try
        {
            Native.SetForegroundWindow(target);
            await Task.Delay(120);
            return await Task.Run(()=>
            {
                if(ClipboardAccess.SafeDestination(target) && AutomationElement.FocusedElement is AutomationElement focused &&
                   !focused.Current.IsPassword && focused.TryGetCurrentPattern(TextPattern.Pattern,out object? value) &&
                   value is TextPattern pattern && pattern.GetSelection().FirstOrDefault() is TextPatternRange range)
                {
                    string text=range.GetText(200001);
                    if(text.Length>200000)throw new InvalidOperationException("Select a shorter passage.");
                    if(text.Length!=0)return text;
                }
                throw new InvalidOperationException("No readable selection. Copy the text and use Read clipboard.");
            }).WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally {if(window.IsVisible){window.Topmost=top;window.Activate();}}
    }
}
public abstract class LanguageWindow(string title):ToolWindow(title,575)
{
    public string? Result {get;private set;}
    protected bool NeedsSetup(bool speech,nint target=0)
    {
        bool Ready()=>AppState.Models.Installed.Any(m=>m.Kind==(speech?"Whisper":"Translation")) &&
            !string.IsNullOrWhiteSpace(speech?AppState.Models.Whisper:AppState.Models.Translation);
        if(Ready())return false;
        SetupState(speech?"\uE720":"\uE8C1",speech?"Set up local dictation":"Set up local translation",
            speech?"Choose a Whisper speech model and its runtime. The microphone stays off until you hold the talk button.":
            "Choose a language pair and the Python runtime to translate on this PC.",
            "Manage local models",()=>{
                new ModelsWindow{Owner=this}.ShowDialog();
                if(!Ready())return;
                LanguageWindow next=speech?new DictationWindow():new TranslationWindow(target);
                next.Owner=this;
                if(next.ShowDialog()==true){Result=next.Result;DialogResult=true;}
                else Close();
            });
        return true;
    }
    protected void OutputActions(TextBox output,Button? primary=null,Button? stop=null)
    {
        string Value()=>string.IsNullOrWhiteSpace(output.Text)?throw new InvalidOperationException("Check the preview first."):output.Text;
        var copy=Make("Copy",async ()=>{await AppState.ClipboardService.Copy(ClipboardItem.FromText(Value()));Feedback.Text="Copied.";});
        var insert=Button("Insert into previous app",()=>{Result=Value();DialogResult=true;});
        insert.ToolTip="Replaces selected text and changes the clipboard (Ctrl+Shift+Enter)";
        copy.ToolTip="Copy (Ctrl+Enter)";
        void Sync()=>copy.IsEnabled=insert.IsEnabled=!string.IsNullOrWhiteSpace(output.Text);
        output.TextChanged+=(_,_)=>Sync();Sync();
        PreviewKeyDown+=(_,e)=>{
            if(Shelf.Opened || e.Key!=Key.Enter || !Keyboard.Modifiers.HasFlag(ModifierKeys.Control))return;
            e.Handled=true;
            var action=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)?insert:copy;
            if(action.IsEnabled && !e.IsRepeat)action.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent,action));
        };
        if(primary==null)Bar(copy,insert);
        else
        {
            var row=Add(new WrapPanel{Margin=new(0,14,0,0),HorizontalAlignment=HorizontalAlignment.Right});
            foreach(var b in new[]{copy,insert,stop!,primary}){b.FontSize=13;b.Margin=new(7,0,0,0);row.Children.Add(b);}
        }
        Finish();
    }
}
public sealed partial class TranslationWindow:LanguageWindow
{
    CancellationTokenSource? active;
    int generation;
    internal Action? VerifyPairs;
    public TranslationWindow(nint target):base("Translate text")
    {
        if(NeedsSetup(false,target))return;
        var models=AppState.Models.Installed.Where(m=>m.Kind=="Translation").ToArray();
        var pair=Add(new Grid{Margin=new(0,4,0,5)});
        pair.ColumnDefinitions.Add(new());
        pair.ColumnDefinitions.Add(new(){Width=new(48)});
        pair.ColumnDefinitions.Add(new());
        ComboBox Picker(string label,int column)
        {
            var box=Studio.Describe(new ComboBox{MaxDropDownHeight=260,DisplayMemberPath="Label",SelectedValuePath="Code"},label);
            Grid.SetColumn(box,column);pair.Children.Add(box);return box;
        }
        static object[] Options(IEnumerable<string> codes)=>codes.Distinct().Select(code=>{
            string label;
            try{label=code=="auto"?"Detect language":System.Globalization.CultureInfo.GetCultureInfo(code.Replace('_','-')).DisplayName;}
            catch(System.Globalization.CultureNotFoundException){label=code;}
            return new{Code=code,Label=label};
        }).ToArray();
        var source=Picker("Source language",0);
        var dest=Picker("Target language",2);
        source.ItemsSource=Options(models.Select(m=>m.From).Prepend("auto"));
        source.SelectedIndex=0;
        string? detected=null;
        string? From()=>source.SelectedValue as string is "auto"?detected:source.SelectedValue as string;
        var input=Field("Original text  ·  Ctrl+K for selection or clipboard","",5);
        MoreActions(Make("Read selection",async ()=>input.Text=await SelectionText.Read(this,target)),
            Make("Read clipboard",async ()=>input.Text=await AppState.ClipboardService.ReadText()));
        var output=Field("Translation · local preview","",4);
        var swap=Studio.Icon("\uE8AB","Swap languages",()=>{
            var from=From();
            var translated=output.Text;
            source.SelectedValue=dest.SelectedValue;
            dest.SelectedValue=from;
            if(!string.IsNullOrWhiteSpace(translated))input.Text=translated;
            input.Focus();
        });
        Grid.SetColumn(swap,1);pair.Children.Add(swap);
        ToolTipService.SetShowOnDisabled(swap,true);
        void Sync()
        {
            swap.IsEnabled=models.Any(m=>m.From==dest.SelectedValue as string && m.To==From());
            swap.ToolTip=swap.IsEnabled?"Swap languages":From()==null?"Select a language or translate first":"Install the reverse language pair to swap";
        }
        void Changed()
        {
            ++generation;active?.Cancel();output.Clear();Feedback.Text="";detected=null;Sync();
        }
        void Targets()
        {
            var old=dest.SelectedValue;
            dest.ItemsSource=Options(models.Where(m=>source.SelectedValue is "auto" || m.From==source.SelectedValue as string).Select(m=>m.To));
            dest.SelectedValue=old;
            if(dest.SelectedIndex<0)dest.SelectedIndex=0;
            Changed();
        }
        input.TextChanged+=(_,_)=>Changed();source.SelectionChanged+=(_,_)=>Targets();dest.SelectionChanged+=(_,_)=>Changed();
        Targets();
        VerifyPairs=()=>{
            source.SelectedValue="fr";
            if(dest.Items.Count!=1 || dest.SelectedValue is not "en" || swap.IsEnabled)throw new Exception("Unavailable language pair");
            source.SelectedValue="en";
            input.Text="Good morning";output.Text="Buenos días";
            if(!swap.IsEnabled)throw new Exception("Missing reverse pair");
            swap.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent,swap));
            if(source.SelectedValue is not "es" || dest.SelectedValue is not "en" || input.Text!="Buenos días" || output.Text!="")
                throw new Exception("Swap failed to clear stale translation");
        };
        var stop=Button("Stop",()=>active?.Cancel());stop.Visibility=Visibility.Collapsed;
        var start=Make("Translate",async()=>
        {
            var current=generation;
            string text=input.Text,from=(string)source.SelectedValue,to=(string)dest.SelectedValue;
            using var work=CancellationTokenSource.CreateLinkedTokenSource(Stop.Token);
            active=work;stop.Visibility=Visibility.Visible;Feedback.Text="Translating on this PC…";
            try
            {
                var result=await Task.Run(()=>Engine.Translate(AppState.Root,AppState.Models,text,from,to,work.Token));
                work.Token.ThrowIfCancellationRequested();
                if(generation!=current)return;
                output.Text=result.Output;detected=result.Source;Sync();
                Feedback.Text=result.Source+" → "+to+"   ·   Local";
            }
            finally {active=null;stop.Visibility=Visibility.Collapsed;}
        });
        start.IsDefault=true;
        OutputActions(output,start,stop);
        Loaded+=(_,_)=>input.Focus();
    }
}
public sealed class DictationWindow:LanguageWindow
{
    readonly TextBox output=null!,language=null!;
    readonly ComboBox models=null!,styles=null!;
    readonly Button talk=null!;
    readonly TextBlock state=null!;
    TaskCompletionSource? released;
    CancellationTokenSource? active;
    string original="";
    public DictationWindow():base("Dictate text")
    {
        if(NeedsSetup(true))return;
        var speech=AppState.Models.Installed.Where(m=>m.Kind=="Whisper").ToArray();
        var group=Studio.Group(Form);
        models=new ComboBox{ItemsSource=speech,DisplayMemberPath=nameof(LocalModel.Name),SelectedIndex=0,Width=245};
        Studio.Row(group,"Speech model",models,"","\uE8D4");
        language=new TextBox{Text=speech.First().Name.Contains("English")?"en":"auto",Width=106,MaxLength=12};
        Studio.Row(group,"Language",language,"Use auto or a language code like en.","\uE774");
        styles=new ComboBox{ItemsSource=AppState.Models.Styles,DisplayMemberPath=nameof(VoiceStyle.Name),SelectedIndex=0,Width=205};
        Studio.Row(group,"Writing style",styles,"","\uE70F");
        styles.SelectionChanged+=(_,_)=>Apply();
        Studio.Link(group,"Edit styles","\uE713",()=>
        {
            if(active!=null)return;
            var current=styles.SelectedItem as VoiceStyle;
            new VoiceStyles {Owner=this}.ShowDialog();
            styles.ItemsSource=AppState.Models.Styles;
            styles.SelectedIndex=Math.Max(0,Array.FindIndex(AppState.Models.Styles,s=>s.Id==current?.Id));
        });
        state=Text("Microphone off · hold the button or Space while it has focus.");
        AutomationProperties.SetLiveSetting(state,AutomationLiveSetting.Assertive);
        talk=new Button{Content="Hold to talk",Margin=new(0,0,7,6)};
        talk.Background=(Brush)FindResource("Accent");talk.Foreground=(Brush)FindResource("OnAccent");
        talk.PreviewMouseLeftButtonDown+=(_,e)=>
        {
            e.Handled=true;
            if(active!=null)return;
            talk.Focus();talk.CaptureMouse();Begin();
        };
        talk.PreviewMouseLeftButtonUp+=(_,e)=>{e.Handled=true;Release();};
        talk.LostMouseCapture+=(_,_)=>released?.TrySetResult();
        talk.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Space){e.Handled=true;if(!e.IsRepeat)Begin();}};
        talk.PreviewKeyUp+=(_,e)=>{if(e.Key==Key.Space){e.Handled=true;Release();}};
        talk.LostKeyboardFocus+=(_,_)=>Release();
        Deactivated+=(_,_)=>{if(released!=null)active?.Cancel();Release();};
        Bar(talk,Button("Stop",()=>{active?.Cancel();Release();}),
            Make("Transcribe WAV…",async()=>
            {
                if(active!=null)return;
                var file=PickFile(this,"PCM audio|*.wav");
                if(file!="")await Run(file);
            }));
        output=Field("Transcript","",5);
        OutputActions(output);
        Loaded+=(_,_)=>talk.Focus();
    }
    void Release(){released?.TrySetResult();if(talk.IsMouseCaptured)talk.ReleaseMouseCapture();}
    async void Begin()
    {
        if(active!=null)return;
        try {await Run(null);}
        catch(OperationCanceledException){Feedback.Text="Cancelled. Audio discarded.";}
        catch(Exception ex){Feedback.Text=ex.Message;}
    }
    async Task Run(string? file)
    {
        if(active!=null || models.SelectedItem is not LocalModel model)return;
        string lang=language.Text.Trim().ToLowerInvariant();
        if(!LocalModel.Language(lang))throw new FormatException("Enter a language code or auto.");
        using var work=CancellationTokenSource.CreateLinkedTokenSource(Stop.Token);
        active=work;Feedback.Text="";
        models.IsEnabled=styles.IsEnabled=language.IsEnabled=false;
        byte[]? audio=null;
        try
        {
            if(file==null)
            {
                state.Text="Starting microphone…";state.SetResourceReference(TextBlock.ForegroundProperty,"Accent");
                talk.Content="Release to finish";
                released=new(TaskCreationOptions.RunContinuationsAsynchronously);
                var held=released;
                var progress=new Progress<string>(text=>{if(held==released)state.Text=text;});
                audio=await Task.Run(()=>Engine.Record(held.Task,progress,work.Token),work.Token);
                released=null;
            }
            else audio=await Task.Run(()=>MediaClient.Read(file,268435456,work.Token));
            state.Text="Microphone off · transcribing on this PC…";talk.Content="Hold to talk";
            original=await Task.Run(()=>Engine.Transcribe(AppState.Root,AppState.Models,model,audio,lang,work.Token));
            work.Token.ThrowIfCancellationRequested();
            Apply();Feedback.Text="Ready to review.";
        }
        finally
        {
            if(audio!=null)Array.Clear(audio);
            released=null;active=null;
            Release();
            models.IsEnabled=styles.IsEnabled=language.IsEnabled=true;
            state.Text="Microphone off";state.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
            talk.Content="Hold to talk";
        }
    }
    void Apply()
    {
        if(original=="" || styles.SelectedItem is not VoiceStyle style)return;
        try {output.Text=style.Apply(original);}
        catch(Exception ex){Feedback.Text=ex.Message;}
    }
}
public sealed class VoiceStyles:ToolWindow
{
    public VoiceStyles():base("Dictation styles")
    {
        var list=Add(new ListBox{ItemsSource=AppState.Models.Styles,DisplayMemberPath=nameof(VoiceStyle.Name),Height=95},"Styles");
        var name=Field("Name");
        var prefix=Field("Start with");
        var suffix=Field("End with");
        var rules=Field("Correction rules · one spoken=preferred pair per line","",4);
        var punctuation=Toggle("Capitalize the first letter and add final punctuation",true);
        void Fill(VoiceStyle? style)
        {
            name.Text=style?.Name??"";prefix.Text=style?.Prefix??"";suffix.Text=style?.Suffix??"";
            rules.Text=style?.Corrections??"";punctuation.IsChecked=style?.Punctuation??true;
        }
        list.SelectionChanged+=(_,_)=>Fill(list.SelectedItem as VoiceStyle);
        async Task Save(VoiceStyle[] data)
        {
            if(data.Length==0)throw new InvalidOperationException("Keep at least one style.");
            await AppState.SaveModels(AppState.Models with {Styles=data});
            list.ItemsSource=data;Fill(null);
        }
        Bar(Make("Save style",async()=>
        {
            if(!Manifest.Title(name.Text.Trim()))throw new FormatException("Give this style a name.");
            var item=new VoiceStyle((list.SelectedItem as VoiceStyle)?.Id??Guid.NewGuid().ToString("N"),name.Text.Trim(),prefix.Text,suffix.Text,rules.Text,punctuation.IsChecked==true);
            item.Apply("Sample");
            await Save([..AppState.Models.Styles.Where(s=>s.Id!=item.Id),item]);
        }),Button("New",()=>{list.SelectedIndex=-1;Fill(null);}),Make("Remove",async ()=>
        {
            if(list.SelectedItem is VoiceStyle style)await Save(AppState.Models.Styles.Where(s=>s.Id!=style.Id).ToArray());
        }));Finish();
    }
}
