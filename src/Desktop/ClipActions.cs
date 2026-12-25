using System.Text;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using ClipboardItem=Lumen.Windows.Clip;

namespace Lumen;

public partial class ClipWindow
{
    string When(long at)
    {
        var date=DateTimeOffset.FromUnixTimeSeconds(at).LocalDateTime;
        return date.Date==DateTime.Today ? "Today at "+date.ToString("HH:mm"):date.ToString("MMM d, yyyy · HH:mm");
    }
    void Fact(string name,string value)
    {
        if(value=="")return;
        var pair=new DockPanel{Height=21};
        var key=new TextBlock{Text=name,Style=(Style)FindResource("Caption"),Margin=new(0,0,8,0)};
        var text=new TextBlock{Text=value,VerticalAlignment=VerticalAlignment.Center,FontSize=12,TextAlignment=TextAlignment.Right,TextTrimming=TextTrimming.CharacterEllipsis};
        text.ToolTip=value;
        pair.Children.Add(key);pair.Children.Add(text);Facts.Children.Add(pair);
    }
    async void SelectClip(object sender,SelectionChangedEventArgs? e)
    {
        if(ranging || closing)return;
        if(e!=null)anchor=active=-1;
        var oldPreview=previewing;
        previewing=CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
        try { oldPreview.Cancel(); } catch { }
        var token=previewing.Token;
        Facts.Children.Clear();
        BodyText.Clear();Picture.Source=null;
        Picture.Visibility=BodyText.Visibility=Address.Visibility=Swatch.Visibility=Visibility.Collapsed;
        if(pending)return;
        Primary.IsEnabled=Current!=null;
        Primary.Visibility=PrimaryDivider.Visibility=Current!=null?Visibility.Visible:Visibility.Collapsed;
        RefreshState();
        if(Multiple){SelectionPreview();return;}
        if(Current is not ClipRow chosen)return;
        var row=chosen.Item;
        AutomationProperties.SetHelpText(SearchBox,chosen.Accessible);
        if(AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            LiveClip.Text=chosen.Accessible;
            UIElementAutomationPeer.CreatePeerForElement(LiveClip)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        try
        {
            var info=await service.With(v=>
            {
                var clip=v.Get(row.Id);
                var preview=clip.Text[..Math.Min(clip.Text.Length,32768)];
                var bitmap=clip.Png!=null?ClipboardAccess.Image(clip.Png,900):null;
                int count=0;bool boundary=true;
                if(row.Type=="Text")
                {
                    foreach(char c in clip.Text)
                    {
                        if(char.IsWhiteSpace(c))boundary=true;
                        else if(boundary){boundary=false;count++;}
                    }
                }
                return (Text:preview,Image:bitmap,Characters:clip.Text.Length,Words:count,Paths:clip.Files,Bytes:clip.Png?.Length??0);
            },token);
            if(token.IsCancellationRequested || Current!=chosen)return;
            var title=new TextBlock{Text=row.Name!="" ? row.Name:"Information",FontSize=12,FontWeight=FontWeights.SemiBold,
                TextTrimming=TextTrimming.CharacterEllipsis,Margin=new(0,0,0,4)};
            Facts.Children.Add(title);
            if(row.Source!="")Fact("Source",row.Source);
            Fact("Type",row.Rich?"Rich text":row.Type);
            string text=info.Text;
            switch(row.Type)
            {
                case "Image":
                    if(row.Recognized)Fact("Text recognition","Searchable");
                    Picture.Source=info.Image;Picture.Visibility=Visibility.Visible;Fact("Dimensions",text);Fact("PNG size",info.Bytes>1048576?$"{info.Bytes/1048576d:N2} MB":$"{info.Bytes/1024d:N1} KB");
                    break;
                case "Color":
                    ColorDisk.Background=chosen.Color;
                    ColorCode.Text=text.Trim();
                    ColorRGB.Text=ColorVariant(text,1);
                    Swatch.Visibility=Visibility.Visible;
                    Fact("HSL",ColorVariant(text,2));
                    break;
                case "Link":case "Email":
                    AddressIcon.Text=chosen.Icon;
                    AddressName.Text=row.Type=="Link" && Uri.TryCreate(text.Trim(),UriKind.Absolute,out var site)?site.Host:text.Trim().Split('@').Last();
                    AddressDetail.Text=text.Trim();
                    Address.Visibility=Visibility.Visible;
                    Fact("Characters",info.Characters.ToString("N0"));
                    break;
                default:
                    BodyText.Text=text+(info.Characters>text.Length?"\n… Preview shortened. Copy or paste for the complete text.":"");
                    BodyText.ScrollToHome();BodyText.Visibility=Visibility.Visible;
                    if(info.Paths is {Length:>0} paths)
                    {
                        Fact("Items",paths.Length.ToString());
                        var availability=await Task.Run(()=>ClipFiles.Availability(paths,token),token);
                        if(token.IsCancellationRequested || Current!=chosen)return;
                        Fact("Availability",availability);
                        if(availability.Contains("unavailable"))Status.Text="File unavailable  ·  Ctrl T for paths";
                    }
                    else {Fact("Characters",info.Characters.ToString("N0"));Fact("Words",info.Words.ToString("N0"));}
                    break;
            }
            WorkspaceFeedback.Reveal(Preview);
            if(row.Copies>1)Fact("Times copied",row.Copies.ToString("N0"));
            Fact("Last copied",When(row.At));
            if(row.First>0 && row.First!=row.At)Fact("First copied",When(row.First));
        }
        catch(OperationCanceledException) { }
        catch(Exception) { if(!token.IsCancellationRequested)Status.Text="Preview unavailable."; }
    }
    static string ColorVariant(string value,int number)
    {
        string hex=ClipboardItem.Swatch(value)??throw new FormatException("Invalid color.");
        return Developer.ConvertText("Convert Color","#"+hex[^6..]).Split("\r\n")[number];
    }
    record Choice(string Id,string Title,string Icon,string Shortcut="");
    readonly List<Choice> commands=new();
    void ShowActions()
    {
        if(InVariants){VariantActions();return;}
        if(TypeOverlay.IsVisible)CloseTypePicker();
        if(shelf.Opened){HideActions();return;}
        if(pending || running || closing)return;
        commands.Clear();
        if(Multiple)GroupActions();
        else if(Current is ClipRow selection)
        {
            var row=selection.Item;
            bool text=row.Type is not ("Image" or "Files");
            bool paste=canPaste && !app.Clips.PrimaryCopy;
            if(paste)commands.Add(new("paste","Paste to previous app","\uE77F","Enter"));
            commands.Add(new("copy","Copy to clipboard","\uE8C8",paste?"Ctrl + Enter":"Enter"));
            if(canPaste && !paste)commands.Add(new("paste","Paste to previous app","\uE77F"));
            commands.Add(new("look","Quick look","\uE890","F3"));
            if(row.Type=="Link" && !app.Config.Offline)commands.Add(new("open","Open in browser…","\uE774"));
            if(row.Type!="Image")commands.Add(new("format",paste?"Paste as…":"Copy as…","\uE8C1","Ctrl + T"));
            if(canPaste && row.Type!="Image")commands.Add(new("plain","Paste as plain text","\uE8C1","Ctrl + Shift + V"));
            commands.Add(new("pin",row.Pinned?"Unpin entry":"Pin entry",row.Pinned?"\uE77A":"\uE718","Ctrl + ."));
            commands.Add(new("rename","Rename entry","\uE8AC","Ctrl + E"));
            if(row.Type=="Image")
            {
                commands.Add(new("ocr","Copy text from image","\uE8A3"));
                commands.Add(new("qr","Copy text from QR code","\uE8C8"));
            }
            if(row.Type=="Files")commands.Add(new("paths","Copy file paths","\uE8A5"));
            if(row.Type=="Color")
            {
                commands.Add(new("hex","Copy HEX","\uE790"));
                commands.Add(new("rgb","Copy RGB","\uE790"));
                commands.Add(new("hsl","Copy HSL","\uE790"));
            }
            if(text)
            {
                commands.Add(new("edit","Edit content","\uE70F"));
                if(!app.SnippetsLocked)commands.Add(new("snippet","Save as snippet","\uE8C8"));
            }
            if(row.Type!="Image" || row.Recognized)
            {
                commands.Add(new("note","Save as note","\uE70B","Ctrl + N"));
                commands.Add(new("chat","Use as AI context…","\uE945"));
            }
            if(row.Source!="" && row.Source!=clipScope.Source)commands.Add(new("source","Filter by source app","\uE71C"));
            if(CanExclude(row.Source))commands.Add(new("exclude","Exclude source app…","\uE72E"));
            commands.Add(new("save",row.Type=="Image"?"Save as PNG…":"Save as text file…","\uE74E","Ctrl + S"));
            commands.Add(new("delete","Delete entry…","\uE74D","Ctrl + X"));
        }
        commands.Add(new("clear","Delete entries…","\uE894","Ctrl + Shift + X"));
        commands.Add(new("filter","Filter by type","\uE71C","Ctrl + P"));
        commands.Add(new("apps","Filter by recent app","\uECAA","Ctrl + Shift + P"));
        commands.Add(new("dates","Filter by date","\uE787","Ctrl + D"));
        if(clipScope.Active || category!=0 || SearchBox.Text!="")commands.Add(new("unfilter","Clear search and filters","\uE894"));
        commands.Add(new("pause",!app.Clips.Enabled?"Enable history…":app.Clips.Paused?"Resume capture":"Pause capture",app.Clips.Paused?"\uE768":"\uE769"));
        commands.Add(new("settings","Clipboard settings","\uE713","Ctrl + ,"));
        shelf.Show(commands.Select(x=>new ShelfAction(x.Title,x.Icon,x.Shortcut,()=>Run(x.Id),x.Id switch
        {
            "copy" or "paste" or "plain" or "format"=>"Transfer",
            "filter" or "apps" or "dates" or "unfilter" or "pause" or "settings"=>"History",
            "clear" or "delete"=>"Remove",
            _=>"Entry"
        },x.Id is "clear" or "delete")));
    }
    bool CanExclude(string source)=>source.Length is >0 and <=255 && source.Trim()==source &&
        !source.Contains(';') && source.IndexOfAny(Path.GetInvalidFileNameChars())<0 &&
        ClipboardAccess.Allowed(source,[],app.Clips.Exclusions);
    void HideActions()=>shelf.Hide();
    void ContextClick(object sender,MouseButtonEventArgs e)
    {
        if(sender is ListBoxItem {DataContext:ClipRow row})
        {
            e.Handled=true;if(!Clips.SelectedItems.Contains(row))Clips.SelectedItem=row;ShowActions();
        }
    }
    void ActionClick(object sender,RoutedEventArgs e)=>ShowActions();
    void PrimaryClick(object sender,RoutedEventArgs e)=>PrimaryAction();
    void PrimaryAction()
    {
        if(InVariants){UseVariant(VariantPastes && !EditingCopy);return;}
        if(!pending && Multiple)
        {
            if(CanJoin(SelectedClips()))Run("combine");else ShowActions();
            return;
        }
        Run(!canPaste || app.Clips.PrimaryCopy?"copy":"paste");
    }
    void CopyHexClick(object sender,RoutedEventArgs args)=>Run("hex");
    void CopyRgbClick(object sender,RoutedEventArgs args)=>Run("rgb");
    void QuickCopyClick(object sender,RoutedEventArgs e)
    {
        if(pending || running || sender is not Button {DataContext:ClipRow row})return;
        e.Handled=true;
        if(Multiple)Clips.UnselectAll();
        Clips.SelectedItem=row;
        SearchBox.Focus();
        Run("copy");
    }
    void DoubleClick(object sender,MouseButtonEventArgs e)
    {
        if(e.ChangedButton!=MouseButton.Left || pending || Keyboard.Modifiers!=ModifierKeys.None || e.Source is Button ||
            sender is not ListBoxItem {DataContext:ClipRow row} || Current!=row || Multiple)return;
        e.Handled=true;
        Run("copy");
    }
    bool SelectedText=>(SearchBox.IsKeyboardFocused && SearchBox.SelectionLength>0) ||
        (BodyText.IsKeyboardFocused && BodyText.SelectionLength>0);
    void Keys(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.ImeProcessed)return;
        var mods=Keyboard.Modifiers;
        if(shelf.Opened)return;
        if(InVariants){VariantKeys(e,mods);return;}
        if(mods==ModifierKeys.Control && e.Key==Key.P){e.Handled=true;TypesClick(this,e);return;}
        if(mods==(ModifierKeys.Control|ModifierKeys.Shift) && e.Key==Key.P){e.Handled=true;ShowFilters(1);return;}
        if(mods==ModifierKeys.Control && e.Key==Key.D){e.Handled=true;ShowFilters(2);return;}
        if(mods==ModifierKeys.Control && e.Key is >=Key.D1 and <=Key.D8){e.Handled=true;Choose(e.Key-Key.D1);return;}
        if(TypeOverlay.IsVisible)
        {
            if(e.Key is Key.Enter or Key.Space){e.Handled=true;ChooseFilter(Categories.SelectedIndex);}
            else if(e.Key==Key.Escape){e.Handled=true;CloseTypePicker();}
            else if(e.Key is Key.Left or Key.Right or Key.Tab)
            {
                e.Handled=true;
                ShowFilters((filterTab+(e.Key==Key.Left || e.Key==Key.Tab && mods.HasFlag(ModifierKeys.Shift)?2:1))%3);
            }
            else if(e.Key is Key.Up or Key.Down){e.Handled=true;Move(Categories,e.Key==Key.Down?1:-1);}
            return;
        }
        if(e.Key==Key.Escape)
        {
            e.Handled=true;
            if(Multiple){Single();return;}
            if(clipScope.Active || category!=0 || SearchBox.Text!=""){ClearFilters();return;}
            ReturnToSearch=true;Close();
            return;
        }
        if(mods==ModifierKeys.Control && e.Key==Key.K){e.Handled=true;ShowActions();return;}
        if(mods==ModifierKeys.None && e.Key==Key.F3 && !Multiple){e.Handled=true;if(!e.IsRepeat)Run("look");return;}
        if(mods==ModifierKeys.Shift && e.Key is Key.Down or Key.Up && !BodyText.IsKeyboardFocused)
        {
            e.Handled=true;Extend(e.Key==Key.Down?1:-1);return;
        }
        if(mods==ModifierKeys.Control && e.Key==Key.F){e.Handled=true;SearchBox.Focus();SearchBox.SelectAll();return;}
        if(mods==ModifierKeys.Control && e.Key is Key.PageDown or Key.PageUp)
        {
            e.Handled=true;
            if(e.Key==Key.PageDown && Next.IsEnabled)NextPage(this,e);
            if(e.Key==Key.PageUp && Prev.IsEnabled)PreviousPage(this,e);
            return;
        }
        if(mods==ModifierKeys.None && e.Key is Key.Up or Key.Down or Key.PageDown or Key.PageUp && !BodyText.IsKeyboardFocused)
        {
            e.Handled=true;
            if(Multiple)Single();
            Move(Clips,e.Key switch{Key.Up=>-1,Key.Down=>1,Key.PageUp=>-7,_=>7});SearchBox.Focus();return;
        }
        if(e.Key==Key.Enter && mods==ModifierKeys.None && (SearchBox.IsKeyboardFocused || Clips.IsKeyboardFocusWithin))
        {
            e.Handled=true;
            if(!e.IsRepeat){if(!pending && Empty.IsVisible && Enable.IsVisible)Enable.Focus();else PrimaryAction();}
            return;
        }
        string? action=(mods,e.Key) switch
        {
            (ModifierKeys.Control,Key.Enter)=>"copy",
            (ModifierKeys.Control,Key.C) when !SelectedText=>"copy",
            (ModifierKeys.Control,Key.T) when !Multiple && Current?.Item is {Type:not "Image"}=>"format",
            (ModifierKeys.Control,Key.N) when Current?.Item is {Type:not "Image"} or {Recognized:true}=>"note",
            (ModifierKeys.Control,Key.OemComma)=>"settings",
            (ModifierKeys.Control,Key.OemPeriod)=>"pin",
            (ModifierKeys.Control,Key.S)=>"save",
            (ModifierKeys.Control,Key.E)=>"rename",
            (ModifierKeys.Control,Key.X) when !SelectedText=>"delete",
            (ModifierKeys.Control|ModifierKeys.Shift,Key.X)=>"clear",
            (ModifierKeys.Control|ModifierKeys.Shift,Key.V) when canPaste=>"plain",
            _=>null
        };
        if(action!=null){e.Handled=true;if(!e.IsRepeat)Run(action);}
    }
    static void Move(ListBox list,int step)
    {
        if(list.Items.Count==0)return;
        list.SelectedIndex=Math.Clamp(list.SelectedIndex+step,0,list.Items.Count-1);
        list.ScrollIntoView(list.SelectedItem);
    }
    async void Run(string action)
    {
        if(running || closing)return;
        if(pending)
        {
            // Fast typists can press Enter before the newest query finishes.
            if(searchPending && action is "copy" or "paste" or "plain")queuedTransfer=action;
            return;
        }
        ClearReceipt();
        running=true;
        var row=Current?.Item;
        if(shelf.Opened)HideActions();
        var token=closed.Token;
        try
        {
            if(action=="clear")
            {
                if(Own(new ClearClips())){offset=0;Reload();}
                return;
            }
            if(action=="settings"){SettingsClick(this,new());return;}
            if(action=="filter"){TypesClick(this,new());return;}
            if(action=="apps"){ShowFilters(1);return;}
            if(action=="dates"){ShowFilters(2);return;}
            if(action=="unfilter"){ClearFilters();return;}
            if(action=="pause"){PauseClick(Pause,new());return;}
            if(Multiple){await GroupRun(action,token);return;}
            if(row==null)return;
            var id=row.Id;
            if(action=="source"){SetScope(clipScope with{Source=row.Source});return;}
            if(action=="exclude" && CanExclude(row.Source))
            {
                dialog=true;
                try
                {
                    if(MessageBox.Show(this,$"Stop saving new copies from {row.Source}?\n\nExisting entries will stay. You can undo this in Clipboard History settings.",
                        "Exclude source app",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
                    var current=app.Clips;
                    await app.SetClips(current with{Exclusions=string.Join(';',current.Exclusions.Split(';',StringSplitOptions.RemoveEmptyEntries).Append(row.Source))});
                    Status.Text="Excluded "+row.Source;
                }
                finally{dialog=false;}
                return;
            }
            if(action=="pin")
            {
                await service.With(v=>{v.Pin(id);return true;},token);
                Reload(true);return;
            }
            if(action=="delete")
            {
                dialog=true;
                try
                {
                    if(MessageBox.Show(this,"Permanently delete the selected entry?",Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                }
                finally {dialog=false;}
                await service.With(v=>{v.Delete(id);return true;},token);
                Reload();return;
            }
            var item=await service.With(v=>v.Get(id),token);
            if(token.IsCancellationRequested || Current?.Item.Id!=id || pending || Multiple)return;
            switch(action)
            {
                case "look":
                    var picture=item.Png==null?null:await Task.Run(()=>ClipboardAccess.Image(item.Png,8192),token);
                    if(!token.IsCancellationRequested && !pending && Current?.Item.Id==id && !Multiple)
                        Own(new ClipLook(row.Name!=""?row.Name:row.Type+"  ·  "+When(row.At),item.Text,picture));
                    break;
                case "open":
                    if(app.Config.Offline || row.Type!="Link" || !Uri.TryCreate(item.Text.Trim(),UriKind.Absolute,out var url) ||
                        url.Scheme is not ("http" or "https") || url.UserInfo!="")return;
                    dialog=true;
                    try
                    {
                        if(MessageBox.Show(this,"Open this address in your browser?\n\n"+url.AbsoluteUri,Title,MessageBoxButton.OKCancel,
                            MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
                        await Task.Run(()=>{using var p=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url.AbsoluteUri){UseShellExecute=true});},token);
                        target=0;UpdateTransfer();
                    }
                    finally{dialog=false;}
                    break;
                case "format":
                    if(item.Png==null)
                    {
                        var variants=await Task.Run(()=>ClipVariants.Choices(item).ToArray(),token);
                        if(!closing && !pending && Current?.Item.Id==id && !Multiple && variants.Length>0)
                            EnterVariants(item,variants);
                    }
                    break;
                case "paste":case "plain":
                    if(!canPaste || action=="plain" && item.Png!=null)return;
                    await Transfer(item,true,item.Png==null && (action=="plain" || item.Files==null && app.Clips.PreferPlain),id);
                    break;
                case "copy":
                    await Transfer(item,false,id:id);
                    break;
                case "paths":await CopyText(item.Text);break;
                case "rename":case "edit":
                    if(Own(new ClipEdit(row,action=="rename"?row.Name:item.Text,action=="rename")))Reload(true);
                    break;
                case "snippet":
                    Own(new SnippetsWindow(item.Text,row.Name!=""?row.Name:row.Display[..Math.Min(row.Display.Length,64)]));
                    break;
                case "hex":case "rgb":case "hsl":
                    await CopyText(ColorVariant(item.Text,action=="hex"?0:action=="rgb"?1:2));
                    break;
                case "note":case "chat":
                    string reference=row.Recognized?await service.With(v=>v.RecognizedText(id),token):item.Text;
                    if(string.IsNullOrWhiteSpace(reference))return;
                    if(action=="note")
                    {
                        dialog=true;
                        try{if(MessageBox.Show(this,"Save a copy in Notes? Notes are stored as local, unencrypted text.",Title,MessageBoxButton.OKCancel,MessageBoxImage.Information,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;}
                        finally{dialog=false;}
                        await Task.Run(()=>app.Book.Value.Save(Guid.NewGuid().ToString("N"),reference,false),token);
                        app.NotesChanged();
                        Status.Text="Saved to Notes.";
                    }
                    else
                    {
                        var review=new ReviewWindow("Review clipboard context",reference,true);
                        if(!Own(review))return;
                        var chat=new WritingWindow(target,attachment:review.Value);
                        Own(chat);
                        if(chat.Insertion!=null && canPaste)await Transfer(ClipboardItem.FromText(chat.Insertion),true);
                    }
                    break;
                case "ocr":case "qr":
                    Status.Text=action=="ocr"?"Reading text on this PC…":"Reading QR code…";
                    var result=action=="ocr" && row.Recognized?
                        Encoding.UTF8.GetBytes(await service.With(v=>v.RecognizedText(id),token)):
                        await Task.Run(()=>MediaClient.Run(action=="qr"?"qr":app.Clips.Accurate?"ocr-detailed":"ocr",item.Png!,token));
                    if(!token.IsCancellationRequested && Current?.Item.Id==id)
                    {
                        string value=Encoding.UTF8.GetString(result);
                        if(string.IsNullOrWhiteSpace(value))Status.Text=action=="qr"?"No QR code found.":"No text detected.";
                        else await CopyText(value);
                    }
                    break;
                case "save":
                    var save=new Microsoft.Win32.SaveFileDialog{Filter=item.Png!=null?"PNG image|*.png":"Text|*.txt",FileName="Clipboard-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")};
                    dialog=true;
                    try {if(save.ShowDialog(this)!=true)return;}finally{dialog=false;}
                    if(item.Png!=null)await File.WriteAllBytesAsync(save.FileName,item.Png,token);
                    else await File.WriteAllTextAsync(save.FileName,item.Text,token);
                    Status.Text="Saved.";
                    break;
            }
        }
        catch(OperationCanceledException){ }
        catch(Exception ex){if(!closing)Status.Text=ex.Message;}
        finally
        {
            running=false;
            if(refreshQueued && !Multiple && !InVariants && !closing && !TypeOverlay.IsVisible){refreshQueued=false;Reload(true);}
        }
    }
    void ClearReceipt()
    {
        receiptTimer.Stop();
        Receipt.Visibility=Visibility.Collapsed;
        Status.Visibility=Visibility.Visible;
    }
    async Task Transfer(ClipboardItem item,bool paste,bool plain=false,long? id=null)
    {
        if(closing)return;
        if(paste)
        {
            if(!canPaste || !IsActive)return;
            await service.Paste(item,target,plain:plain);
        }
        else await copy(item,plain);
        if(closing)return;
        receiptTimer.Stop();
        Confirmation.Text=paste?"Pasted":"Copied";
        Status.Visibility=Visibility.Hidden;
        Receipt.Visibility=Visibility.Visible;
        WorkspaceFeedback.Reveal(Receipt);
        receiptTimer.Start();
        if(id is long used && app.Clips.MoveToTop)
        {
            await service.With(v=>{v.Touch(used,DateTimeOffset.UtcNow.ToUnixTimeSeconds());return true;});
            refreshQueued=true;
        }
    }
    Task CopyText(string text)=>Transfer(ClipboardItem.FromText(text),false);
}
