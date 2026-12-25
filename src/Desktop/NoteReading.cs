using System.Diagnostics;
using System.Windows.Documents;
using System.Text.RegularExpressions;

namespace Lumen;

public partial class NoteWindow
{
    void UpdateCaption()
    {
        var date=DateTimeOffset.FromUnixTimeSeconds(current.Modified).LocalDateTime;
        NoteTitle.Text=preview?date.ToString(date.Date==DateTime.Today?"'Today at' h:mm tt":"MMM d, yyyy  ·  h:mm tt"):current.Title;
    }
    void ShowPreview(bool show,bool focus=true)
    {
        if(show)HideFind();
        preview=show;
        if(show)Compose();
        UpdateCaption();
        FormatStrip.Visibility=show || trash?Visibility.Collapsed:Visibility.Visible;
        if(!show)ProgressButton.Visibility=Visibility.Collapsed;
        Fit();
        Editor.Visibility=show?Visibility.Collapsed:Visibility.Visible;
        Placeholder.Visibility=!show && Editor.Text==""?Visibility.Visible:Visibility.Collapsed;
        Preview.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        var hint=show?"Edit Markdown (Ctrl+Shift+P)":"Preview Markdown (Ctrl+Shift+P)";
        modeIcon.Text=show?"\uE70F":"\uE890";
        modeLabel.Text=show?"Edit":"Preview";
        previewButton.Visibility=trash?Visibility.Collapsed:Visibility.Visible;
        WorkspaceFeedback.Reveal(DocumentHost);
        previewButton.ToolTip=hint;Studio.Describe(previewButton,hint);
        if(focus)FocusDocument();
    }
    void Compose()
    {
        var doc=new FlowDocument
        {
            PagePadding=new(8,4,9,8),FontFamily=FontFamily,
            FontSize=Editor.FontSize,Foreground=Foreground,TextAlignment=TextAlignment.Left
        };
        string body=Editor.Text;
        bool block=false;
        int cursor=0,through=0,completed=0,total=0;
        var lines=body.Split('\n',5001);
        if(lines.Length>5000)lines=lines[..5000];
        ReadHeadings(lines);
        var headings=sections.Where(s=>s.HasBody && s.Level<=3).ToDictionary(x=>x.Line);
        for(int line=0;line<lines.Length;line++)
        {
            string original=lines[line];
            int position=cursor;cursor+=original.Length+1;
            var raw=original.TrimEnd('\r');
            var task=NoteFormatting.TaskLine().Match(raw);
            if(!block && task.Success)
            {
                total++;
                if(task.Groups["mark"].Value is "X" or "x")completed++;
            }
            if(line<through)
            {
                if(raw.StartsWith("\u0060\u0060\u0060") || raw.StartsWith("~~~"))block=!block;
                continue;
            }
            var p=new Paragraph{Margin=new(0,1,0,6),LineHeight=Editor.FontSize*1.46};
            if(raw.StartsWith("\u0060\u0060\u0060") || raw.StartsWith("~~~"))
            {block=!block;continue;}
            string content=raw;
            if(block)
            {
                p.Background=(Brush)FindResource("GlassKey");p.FontFamily=new("Cascadia Mono, Consolas");
                p.FontSize=Editor.FontSize-1;p.Padding=new(10,3,8,3);p.Margin=new(0);p.Inlines.Add(new Run(raw));
                doc.Blocks.Add(p);continue;
            }
            if(raw.Trim() is "---" or "___")
            {
                p.BorderBrush=(Brush)FindResource("GlassRule");p.BorderThickness=new(0,1,0,0);p.Margin=new(0,11,0,1);
                p.FontSize=2;p.LineHeight=2;doc.Blocks.Add(p);continue;
            }
            if(!trash && (task.Success || Regex.IsMatch(raw,@"^\s*(?:[-+*]|\d+[.)])\s")))AttachReorder(p,line);
            int level=raw.TakeWhile(c=>c=='#').Count();
            if(level is >0 and <=6 && raw.Length>level && raw[level]==' ')
            {
                p.FontSize=Editor.FontSize+(level==1?10:level==2?5:2);
                p.LineHeight=p.FontSize*1.34;p.FontWeight=FontWeights.SemiBold;
                content=raw[(level+1)..].TrimStart();
                p.Margin=new(0,position==0?0:9,0,level==1?8:4);
            }
            else if(task.Success)
            {
                bool done=task.Groups["mark"].Value.Equals("x",StringComparison.OrdinalIgnoreCase);
                content=task.Groups["tail"].Value.TrimStart();
                var button=Studio.Icon(done?"\uE73A":"\uE739",done?"Mark incomplete":"Mark complete",()=>{
                    if(trash)return;
                    double offset=Preview.VerticalOffset;
                    var change=Keyboard.Modifiers.HasFlag(ModifierKeys.Control)?NoteFormatting.ToggleBranch(Editor.Text,position):NoteFormatting.Change(Editor.Text,position,0,"toggle");
                    Replace(change);
                    Compose();
                    Dispatcher.InvokeAsync(()=>Preview.ScrollToVerticalOffset(offset));
                    Preview.Focus();
                },15);
                button.Width=22;button.Height=20;button.MinHeight=0;button.Padding=new(0);
                var tick=new Border{Width=15,Height=15,CornerRadius=new(8),BorderThickness=new(1)};
                tick.SetResourceReference(Border.BorderBrushProperty,done?"Accent":"Muted");
                if(done){tick.SetResourceReference(Border.BackgroundProperty,"Accent");var check=new System.Windows.Shapes.Path{Data=Geometry.Parse("M1 5 L4 8 L10 1"),StrokeThickness=1.5,StrokeLineJoin=PenLineJoin.Round,
                    HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Width=10,Height=8,Stretch=Stretch.Uniform};
                    check.SetResourceReference(System.Windows.Shapes.Path.StrokeProperty,"OnAccent");tick.Child=check;}
                button.Content=tick;
                button.ToolTip="Toggle task · Ctrl+click includes subtasks · Alt+drag to move";
                button.IsEnabled=!trash;
                p.Inlines.Add(new InlineUIContainer(button){BaselineAlignment=BaselineAlignment.Center});
                if(done)p.Foreground=(Brush)FindResource("Muted");
                p.Margin=new(task.Groups["indent"].Length*5,0,0,5);
                var span=new Span();
                if(done)span.TextDecorations=TextDecorations.Strikethrough;
                AddText(span.Inlines," "+content);p.Inlines.Add(span);doc.Blocks.Add(p);continue;
            }
            else if(raw.StartsWith("> "))
            {
                p.BorderBrush=(Brush)FindResource("Accent");p.BorderThickness=new(2,0,0,0);p.Padding=new(12,0,0,0);
                p.Foreground=(Brush)FindResource("Muted");content=raw[2..];
            }
            else if(raw.StartsWith("- ") || raw.StartsWith("* ") || raw.StartsWith("+ "))
            {content="•   "+raw[2..];p.Margin=new(8,0,0,4);}
            else if(raw.Length==0){p.LineHeight=5;p.FontSize=4;p.Margin=new(0);}
            AddText(p.Inlines,content);
            if(!trash && headings.TryGetValue(line,out var heading))
            {
                AddFold(p,heading);
                if(folded.Contains(heading.Number))through=heading.End;
            }
            doc.Blocks.Add(p);
        }
        if(cursor<body.Length)doc.Blocks.Add(new Paragraph(new Run("Preview shortened. Switch to Edit to see the whole note.")){Foreground=(Brush)FindResource("Muted")});
        ProgressButton.Visibility=total>0 && !trash && cursor>=body.Length?Visibility.Visible:Visibility.Collapsed;
        if(total>0)
        {
            TaskLabel.Text=completed==total?"All tasks complete":$"{completed} of {total} complete";
            Studio.Describe(ProgressButton,$"{completed} of {total} tasks complete. Show outline");
            WorkspaceFeedback.Progress(TaskFill,(double)completed/total);
        }
        movingLine=null;Preview.Document=doc;Preview.ScrollToHome();
    }
    int? movingLine;
    void AttachReorder(Paragraph p,int line)
    {
        p.ToolTip="Alt+drag onto another list item to move";
        p.PreviewMouseLeftButtonDown+=(_,e)=>{
            if(Keyboard.Modifiers==ModifierKeys.Alt){movingLine=line;e.Handled=true;}
            else movingLine=null;
        };
        p.PreviewMouseLeftButtonUp+=(_,e)=>{
            if(movingLine is not int source)return;
            movingLine=null;
            if(!Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) || line==source)return;
            e.Handled=true;
            var change=NoteFormatting.Reorder(Editor.Text,source,line);
            if(change==null){Report("Choose an item at the same list level.");return;}
            var offset=Preview.VerticalOffset;
            Replace(change);Compose();
            Dispatcher.InvokeAsync(()=>Preview.ScrollToVerticalOffset(offset));
        };

    }
    static readonly Regex InlinePattern=new(
        @"(\*\*|__|~~|==)(.{1,1000}?)\1|(\*|_)(.+?)\3|\x60([^\x60]+)\x60|\[([^\]]{1,400})\]\((https?://[^\s)]{1,2048}|note:[A-Za-z0-9_-]{1,128})\)",
        RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(35));
    void AddText(InlineCollection into,string content)
    {
        if(content.Length>8192){into.Add(new Run(content));return;}
        int start=0;
        try
        {
            foreach(System.Text.RegularExpressions.Match part in InlinePattern.Matches(content))
            {
                if(part.Index>start)into.Add(new Run(content[start..part.Index]));
                Inline inline;
                if(part.Groups[1].Success)
                {
                    var run=new Run(part.Groups[2].Value);
                    switch(part.Groups[1].Value)
                    {
                        case "~~":run.TextDecorations=TextDecorations.Strikethrough;break;
                        case "==":run.Background=(Brush)FindResource("GlassSelection");run.Foreground=(Brush)FindResource("Accent");break;
                        default:run.FontWeight=FontWeights.Bold;break;
                    }
                    inline=run;
                }
                else if(part.Groups[3].Success)inline=new Run(part.Groups[4].Value){FontStyle=FontStyles.Italic};
                else if(part.Groups[5].Success)inline=new Run(" "+part.Groups[5].Value+" "){FontFamily=new FontFamily("Cascadia Mono, Consolas"),FontSize=Editor.FontSize-1,Background=(Brush)FindResource("GlassKey")};
                else
                {
                    var url=part.Groups[7].Value;
                    var link=new Hyperlink(new Run(part.Groups[6].Value)){Foreground=(Brush)FindResource("Accent"),ToolTip=url};
                    link.Click+=(_,_)=>Safe(async ()=>{
                        if(url.StartsWith("note:",StringComparison.Ordinal))
                        {
                            string id=url[5..];
                            if(app.ActivateNote(id))return;
                            var linked=await Task.Run(()=>app.Book.Value.Get(id),lifetime.Token);
                            if(!closing && linked!=null)app.ShowNote(linked);
                            else if(!closing)Report("The linked note is missing or in Trash.");
                            return;
                        }
                        if(app.Config.Offline){Report("Strict offline mode is on.");return;}
                        if(!Uri.TryCreate(url,UriKind.Absolute,out var uri) || uri.Scheme is not ("http" or "https") || uri.UserInfo!="")return;
                        if(!Confirm("Open this address in your browser?\n\n"+uri.AbsoluteUri))return;
                        await Task.Run(()=>{using var p=Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});});
                    });
                    inline=link;
                }
                into.Add(inline);start=part.Index+part.Length;
            }
        }
        catch(RegexMatchTimeoutException){ }
        if(start<content.Length)into.Add(new Run(content[start..]));
    }
}
