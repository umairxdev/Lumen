using ClipboardItem=Lumen.Windows.Clip;
using System.Windows.Media.Imaging;

namespace Lumen;

public partial class ClipWindow
{
    int anchor=-1,active=-1;
    bool ranging;
    bool Multiple=>Clips.SelectedItems.Count>1;
    ClipSummary[] SelectedClips()=>Clips.Items.Cast<ClipRow>().Where(row=>Clips.SelectedItems.Contains(row)).Select(row=>row.Item).ToArray();
    void Extend(int delta)
    {
        if(pending || Clips.Items.Count==0)return;
        if(anchor<0 || active<0 || anchor>=Clips.Items.Count || active>=Clips.Items.Count)
            anchor=active=Math.Max(0,Clips.SelectedIndex);
        active=Math.Clamp(active+delta,0,Clips.Items.Count-1);
        ranging=true;
        try
        {
            int first=Math.Min(anchor,active),last=Math.Max(anchor,active);
            for(int i=first;i<=last;i++)
                if(!Clips.SelectedItems.Contains(Clips.Items[i]))Clips.SelectedItems.Add(Clips.Items[i]);
            for(int i=0;i<Clips.Items.Count;i++)
                if((i<first || i>last) && Clips.SelectedItems.Contains(Clips.Items[i]))Clips.SelectedItems.Remove(Clips.Items[i]);
        }
        finally{ranging=false;}
        SelectClip(this,null);Clips.ScrollIntoView(Clips.Items[active]);
    }
    void Single()
    {
        int keep=active>=0 && active<Clips.Items.Count?active:Math.Max(0,Clips.SelectedIndex);
        if(Clips.Items.Count==0)return;
        ranging=true;
        try{Clips.UnselectAll();Clips.SelectedIndex=keep;}
        finally{ranging=false;active=anchor=-1;}
        SelectClip(this,null);
        SearchBox.Focus();
        if(refreshQueued){refreshQueued=false;Reload(true);}
    }
    static bool CanJoin(ClipSummary[] rows)=>rows.All(item=>item.Type!="Image" || item.Recognized);
    void SelectionPreview()
    {
        var items=SelectedClips();
        Status.Text=$"{items.Length} selected";
        bool combine=CanJoin(items);
        PrimaryTitle.Text=combine?"Combine…":"Manage…";
        BodyText.Visibility=Visibility.Visible;
        BodyText.Text=string.Join("\r\n\r\n",items.Select((i,n)=>$"{n+1}.  "+(i.Type=="Image"?i.Display:i.Text)));
        BodyText.ScrollToHome();
        Facts.Children.Add(Studio.Text(combine?"Combine as plain text":"Selection",12.5,"Ink",true));
        Fact("Selected",string.Join(", ",items.GroupBy(x=>x.Type).Select(g=>$"{g.Count()} {g.Key.ToLowerInvariant()}")));
        Fact("Order","Top to bottom");
        if(!combine)Fact("Image","Missing recognized text");
        else if(items.Any(i=>i.Type=="Image"))Fact("Images","Recognized text");
        Fact("Select range","Shift + ↑ / ↓");
        Fact("Clear selection","Esc");
    }
    void GroupActions()
    {
        var items=SelectedClips();
        string n=items.Length+" entries";
        if(CanJoin(items))commands.Add(new("combine","Combine as text…","\uE8C8","Enter"));
        bool unpin=items.All(x=>x.Pinned);
        commands.Add(new("pin",(unpin?"Unpin ":"Pin ")+n,"\uE718","Ctrl ."));
        commands.Add(new("deselect","Clear selection","\uE711",""));
        commands.Add(new("delete","Delete "+n+"…","\uE74D","Ctrl X"));
    }
    async Task GroupRun(string action,CancellationToken token)
    {
        if(action=="deselect"){Single();return;}
        var rows=SelectedClips();
        var ids=rows.Select(s=>s.Id).ToArray();
        bool Same()=>!closing && !pending && ids.SequenceEqual(SelectedClips().Select(x=>x.Id));
        if(action is "delete" or "pin")
        {
            bool? desired=action=="delete"?null:!rows.All(x=>x.Pinned);
            if(desired==null)
            {
                dialog=true;
                try
                {
                    int pins=rows.Count(x=>x.Pinned);
                    string confirm=$"Permanently delete {ids.Length} entries"+(pins>0?$", including {pins} pinned":"")+"?";
                    if(MessageBox.Show(this,confirm,Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                }
                finally{dialog=false;}
            }
            await service.With(v=>{v.ChangeSelection(ids,desired);return true;},token);
            Reload(true);return;
        }
        if(action is not ("combine" or "copy" or "paste" or "plain")){Status.Text="Press Ctrl + K for selection actions.";return;}
        if(!CanJoin(rows)){GroupMenu();return;}
        var parts=await service.With(v=>v.CollectText(ids,token),token);
        if(!Same())return;
        bool paste=canPaste && (action=="plain" || action=="paste" || action=="combine" && !app.Clips.PrimaryCopy);
        var preview=new JoinClips(parts,paste,canPaste);
        if(!Own(preview) || !Same() || preview.Result.Length==0)return;
        var content=ClipboardItem.FromText(preview.Result);
        if(preview.Paste){Paste=(content,true);Close();}
        else{await service.Copy(content,true);if(!closing)Close();}
    }
    void GroupMenu()
    {
        Status.Text="Select images with recognized text.";
        Dispatcher.InvokeAsync(()=>{if(!closing && Multiple)ShowActions();});
    }
}
internal sealed class JoinClips:ToolWindow
{
    readonly string[] parts;
    readonly TextBox preview;
    readonly ComboBox split,order;
    static readonly string[] separators=["\r\n","\r\n\r\n"," ",", ","\t",""];
    public bool Paste {get;private set;}
    public string Result {get;private set;}="";
    public JoinClips(string[] parts,bool paste,bool allowPaste):base("Combine "+parts.Length+" entries",502)
    {
        this.parts=parts;
        var options=Studio.Group(Form);
        split=Studio.Options(["New line","Blank line","Space","Comma","Tab","None"],"New line",_=>Update());
        order=Studio.Options(["Top to bottom","Bottom to top"],"Top to bottom",_=>Update());
        Studio.Row(options,"Separate with",split);
        Studio.Row(options,"Order",order);
        preview=Field("Plain text preview","",7);
        preview.IsReadOnly=true;
        var copy=Button("Copy",()=>{Paste=false;DialogResult=true;});
        var send=Button("Paste",()=>{Paste=true;DialogResult=true;});
        copy.IsDefault=!paste;send.IsDefault=paste;
        if(allowPaste)Bar(copy,send);else Bar(copy);
        Finish();Update();
    }
    void Update()
    {
        Result=string.Join(separators[split.SelectedIndex],order.SelectedIndex==0?parts:parts.Reverse());
        preview.Text=Result[..Math.Min(65536,Result.Length)];
        Feedback.Text=Result.Length>65536?"Showing the first 65,536 characters. All text will be included.":"";
    }
}

internal sealed class ClipLook:Window
{
    public ClipLook(string title,string text,BitmapSource? image)
    {
        Title=Brand.Name+" · Preview";WindowStartupLocation=WindowStartupLocation.CenterOwner;
        Width=802;Height=588;MinWidth=338;MinHeight=260;
        var body=new DockPanel{Margin=new(19,0,17,17)};
        _=new StudioFrame(this,body,true);
        var header=new DockPanel{Height=50,Background=Brushes.Transparent};Studio.Draggable(this,header);
        Studio.Dock(header,Studio.Icon("\uE711","Close",Close,11),Dock.Right);
        header.Children.Add(Studio.Text(title,14,"Ink",true));Studio.Dock(body,header,Dock.Top);
        if(image!=null)
        {
            var picture=new Image{Source=image,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly};
            var panel=new ScrollViewer{Content=picture,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
            void Toggle()
            {
                bool zoom=panel.HorizontalScrollBarVisibility==ScrollBarVisibility.Disabled;
                panel.HorizontalScrollBarVisibility=panel.VerticalScrollBarVisibility=zoom?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled;
                picture.Width=zoom?image.PixelWidth*96d/VisualTreeHelper.GetDpi(this).PixelsPerInchX:double.NaN;
                picture.Height=zoom?image.PixelHeight*96d/VisualTreeHelper.GetDpi(this).PixelsPerInchY:double.NaN;
                picture.StretchDirection=zoom?StretchDirection.Both:StretchDirection.DownOnly;
                picture.ToolTip=zoom?"Fit image":"View at actual size";
            }
            picture.Cursor=Cursors.Hand;picture.ToolTip="View at actual size";
            picture.MouseLeftButtonUp+=(_,_)=>Toggle();body.Children.Add(panel);
            PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Toggle();}};
        }
        else body.Children.Add(Studio.Describe(new TextBox{IsReadOnly=true,Text=text,FontSize=15,Padding=new(8),TextWrapping=TextWrapping.Wrap,
            Background=Brushes.Transparent,BorderThickness=new(0),VerticalScrollBarVisibility=ScrollBarVisibility.Auto},"Preview text"));
        PreviewKeyDown+=(_,e)=>{if(e.Key is Key.F3 or Key.Escape){e.Handled=true;Close();}};
    }
}
