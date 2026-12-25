using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClipboardItem=Lumen.Windows.Clip;

namespace Lumen;

public partial class Palette
{
    async Task ClipboardGallery()
    {
        // Only generated data in a test-specific profile. Never read or write the system clipboard.
        if(app.Root==Brand.Home || !Path.GetFileName(app.Root).StartsWith("gallery",StringComparison.OrdinalIgnoreCase))return;
        long now=new DateTimeOffset(DateTime.Today.AddHours(15).AddMinutes(41)).ToUnixTimeSeconds();
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(135,191,255),Color.FromRgb(255,228,172),83),null,new Rect(0,0,960,540));
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(255,237,190)),null,new Point(637,215),96,96);
            foreach(var (index,shade) in new[]{(0,"#7184B0"),(1,"#466896"),(2,"#214A6C"),(3,"#153651")})
            {
                var geom=new StreamGeometry();
                using(var context=geom.Open())
                {
                    context.BeginFigure(new Point(0,540),true,true);
                    for(int x=0;x<=960;x+=20)context.LineTo(new Point(x,260+58*index+Math.Sin(x/100.0+index*3)*45+Math.Sin(x/39.0+index+1)*16),true,true);
                    context.LineTo(new Point(960,540),true,true);
                }
                dc.DrawGeometry(new SolidColorBrush((Color)ColorConverter.ConvertFromString(shade)),null,geom);
            }
        }
        var image=new RenderTargetBitmap(960,540,96,96,PixelFormats.Pbgra32);
        image.Render(visual);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
        using var stream=new MemoryStream();png.Save(stream);var bytes=stream.ToArray();
        app.Clips=new(true);
        await app.ClipboardService.With(v=>
        {
            v.Clear(true);
            long pinned=v.Put(ClipboardItem.FromText("https://design.example.org/library"),now-10080,"Edge");
            v.Pin(pinned);v.Rename(pinned,"Design library");
            v.Put(ClipboardItem.FromText("#78B9EA"),now-20000,"Figma");
            v.Put(ClipboardItem.FromText("#78B9EA"),now,"Figma");
            v.Put(ClipboardItem.FromText("Product review on Thursday"),now-300,"Visual Studio Code");
            v.Put(new("Image","960 × 540",bytes),now-1320,"Photos");
            v.Put(ClipboardItem.FromText("https://example.org/roadmap"),now-3600,"Edge");
            v.Put(ClipboardItem.FromText("studio@example.org"),now-7920,"Outlook");
            v.Put(new("Files",@"C:\Projects\Field notes.pdf",null,[@"C:\Projects\Field notes.pdf"]),now-10440,"Explorer");
            v.Put(ClipboardItem.FromText("Remember to share the prototypes."),now-90000,"Notepad");
            v.Put(ClipboardItem.FromText("#F3AE83"),now-126000,"Figma");
            return true;
        });
        var copied=new List<ClipboardItem>();
        var dialog=new ClipWindow((item,_)=>{copied.Add(item);return Task.CompletedTask;});
        dialog.Show();
        try {await dialog.VerifyGallery(app.Root,copied);}
        finally {dialog.Close();app.Clips=new();}
    }
}
public partial class ClipWindow
{
    internal async Task VerifyGallery(string root,List<ClipboardItem> copied)
    {
        var results=new List<string>();
        async Task Ready()
        {
            for(int i=0;i<150 && (pending || Facts.Children.Count==0);i++)await Task.Delay(25);
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            if(pending || Current==null || Facts.Children.Count==0)throw new InvalidOperationException("Clipboard selection was not rendered.");
        }
        async Task CheckCopy(string expected)
        {
            for(int i=0;i<100 && (running || pending || copied.Count==0);i++)await Task.Delay(20);
            if(!IsVisible || closing || copied.Count!=1 || copied[0].Text!=expected)
                throw new Exception($"Clipboard copy lost its window or copied the wrong result ({copied.Count} writes).");
            copied.Clear();
        }
        async Task Save(string name)
        {
            await Ready();
            await Task.Delay(110);
            // Render actual WPF elements over a controlled background, with no screen capture.
            var composite=new DrawingVisual();
            using(var dc=composite.RenderOpen())
            {
                var area=new Rect(0,0,ActualWidth,ActualHeight);
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(35,84,102),Color.FromRgb(27,23,46),22),null,area);
                dc.DrawEllipse(new RadialGradientBrush(Color.FromRgb(45,77,128),Color.FromArgb(0,0,27,60)),null,new Point(580,506),460,320);
                dc.DrawRectangle(new VisualBrush(this){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=area},null,area);
            }
            var bmp=new RenderTargetBitmap((int)(ActualWidth*1.5),(int)(ActualHeight*1.5),144,144,PixelFormats.Pbgra32);
            bmp.Render(composite);bmp.Freeze();
            using var stream=File.Create(Path.Combine(root,name+".png"));
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));encoder.Save(stream);
        }
        await Ready();
        if(Current?.Item.Pinned!=true || Clips.Items.Count!=9)throw new Exception("Missing clipboard items.");
        Clips.SelectedIndex=1;await Save("Clipboard");
        results.Add("PASS pinned, timeline and preview");
        Theme.Apply("Glacier",true);Reload(true);await Save("Clipboard-Glacier");
        Theme.Apply("Dark",false);Reload(true);await Ready();
        var colorRow=(ListBoxItem)Clips.ItemContainerGenerator.ContainerFromIndex(1);
        var quickCopy=(Button)colorRow.Template.FindName("QuickCopy",colorRow);
        Clips.SelectedIndex=0;
        quickCopy.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await CheckCopy("#78B9EA");
        if(!Receipt.IsVisible || Current?.Item.Type!="Color")throw new Exception("Inline copy confirmation.");
        await Save("Clipboard-Copied");
        HexButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await CheckCopy(ColorVariant("#78B9EA",0));
        RgbButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await CheckCopy(ColorVariant("#78B9EA",1));
        ClearReceipt();
        results.Add("PASS swatch copies HEX and RGB independently");
        var normal=(Width,Height);
        Width=MinWidth;Height=MinHeight;
        await Save("Clipboard-Narrow");
        if(Right.IsVisible || !Clips.IsVisible)throw new Exception("Compact clipboard layout.");
        (Width,Height)=normal;
        await Ready();
        if(!Right.IsVisible || !Info.IsVisible)throw new Exception("Clipboard preview not restored after resizing.");
        results.Add("PASS compact history restores the preview on resize");
        results.Add("PASS inline copy targets the clicked row and shows confirmation");
        TypesClick(this,new());
        await Save("Clipboard-Types");
        if(Categories.Items.Count!=Types.Length || Categories.SelectedIndex!=0)throw new Exception("Type picker");
        CloseTypePicker();
        results.Add("PASS keyboard type picker");
        for(int i=1;i<Types.Length;i++)
        {
            Choose(i);await Ready();
            if(Clips.Items.Count==0 || Clips.Items.Cast<ClipRow>().Any(x=>Types[i].Filter=="Pinned"?!x.Item.Pinned:x.Item.Type!=Types[i].Filter))throw new Exception(Types[i].Name+" filter");
            results.Add("PASS "+Types[i].Name);
            if(i==2)
            {
                if(Picture.Source==null)throw new Exception("image decode");
                await Save("Clipboard-Images");
            }
        }
        Choose(0);await Ready();
        ShowFilters(1);ShowFilters(2);
        await Save("Clipboard-Date");
        if(filterTab!=2 || Categories.Items.Count!=6)throw new Exception("Stale app picker.");
        results.Add("PASS date tab survives cancellation of app lookup");
        ChooseFilter((int)CopyPeriod.Today);await Ready();
        ShowFilters(1);
        for(int i=0;i<100 && filterLoading!=null;i++)await Task.Delay(15);
        int appIndex=Array.IndexOf(recentApps,"Visual Studio Code");
        if(appIndex<1)throw new Exception("Missing source app.");
        await Save("Clipboard-Sources");
        ChooseFilter(appIndex);await Ready();
        if(Clips.Items.Count!=1 || Current?.Item.Type!="Text" || FilterChips.Children.Count!=2)throw new Exception("Combined source and day filter.");
        results.Add("PASS app names with spaces and combined date filter");
        await Save("Clipboard-Filters");
        Choose(2);
        for(int i=0;i<100 && pending;i++)await Task.Delay(15);
        if(Empty.Visibility!=Visibility.Visible || Current!=null || !Enable.IsVisible)throw new Exception("Empty filter state.");
        results.Add("PASS impossible intersection clears stale action and exposes reset");
        ClearFilters();await Ready();
        if(Clips.Items.Count!=9 || FilterStrip.Visibility==Visibility.Visible)throw new Exception("Clear filters.");
        results.Add("PASS reset restores all history and compact header");
        SearchBox.Text="sample";SearchBox.Text="studio";SearchBox.Text="design";
        await Ready();
        if(Current?.Item.Name!="Design library" || Clips.Items.Count!=1)throw new Exception("Clipboard search race.");
        results.Add("PASS latest input and encrypted title");
        var notes=new NoteWindow();
        try
        {
            Present(new WindowInteropHelper(app.Palette).Handle,"clipboard history");
            if(!canPaste || !ShowInTaskbar || Topmost)throw new Exception("Clipboard window presentation.");
            notes.Show();notes.Activate();
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
            if(!IsVisible || canPaste || !notes.IsVisible)throw new Exception("Switching to Notes must keep history open and clear the old paste destination.");
            Present(0,null);
            if(!notes.IsVisible || SearchBox.Text!="design" || Current?.Item.Name!="Design library")
                throw new Exception("Returning to clipboard lost a window or the search.");
        }
        finally{notes.Close();}
        results.Add("PASS switching between Notes and history keeps both windows and selection");
        SearchBox.Clear();await Ready();
        var listItem=(ListBoxItem)Clips.ItemContainerGenerator.ContainerFromIndex(0);
        if(!listItem.Focus())throw new Exception("Clipboard entry cannot receive pointer focus.");
        var composition=new TextComposition(InputManager.Current,listItem,"roadmap");
        listItem.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice,composition)
            {RoutedEvent=TextCompositionManager.PreviewTextInputEvent});
        if(SearchBox.Text!="roadmap" || !pending || Primary.IsEnabled)throw new Exception("Typing from clipboard list missed the search box.");
        PrimaryAction();
        await CheckCopy("https://example.org/roadmap");
        await Ready();
        if(Current?.Item.Type!="Link" || SearchBox.Text!="roadmap")throw new Exception("Copy reset search.");
        results.Add("PASS type from list and immediately copy only the new match");
        listItem=(ListBoxItem)Clips.ItemContainerGenerator.ContainerFromIndex(0);
        var doubleClick=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left)
            {RoutedEvent=Control.MouseDoubleClickEvent};
        listItem.RaiseEvent(doubleClick);
        if(!doubleClick.Handled)throw new Exception($"Double click ignored. Button={doubleClick.ChangedButton} pending={pending} mods={Keyboard.Modifiers} match={listItem.DataContext==Current} multiple={Multiple}");
        await CheckCopy("https://example.org/roadmap");
        results.Add("PASS double-click copies without closing");
        SearchBox.Text="Thursday";await Ready();
        if(!BodyText.Focus())throw new Exception("Clipboard preview could not receive focus.");
        SearchBox.SelectAll();
        BodyText.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice,
            new TextComposition(InputManager.Current,BodyText,"prototypes"))
            {RoutedEvent=TextCompositionManager.PreviewTextInputEvent});
        await Ready();
        if(!SearchBox.IsKeyboardFocused || Current?.Item.Text!="Remember to share the prototypes.")
            throw new Exception("Typing in the read-only preview did not select the match.");
        results.Add("PASS typing from a preview replaces the selected query");
        SearchBox.Text="studio";Run("copy");SearchBox.Text="design";
        await Ready();
        if(copied.Count!=0)throw new Exception("Superseded search copied stale content.");
        results.Add("PASS changing the query cancels a pending copy");
        SearchBox.Clear();await Ready();
        ShowActions();await Save("Clipboard-Actions");
        shelf.FilterText="exclude source";
        if(shelf.ItemCount!=1 || CanExclude("KeePass") || CanExclude("bad;name"))throw new Exception("Source exclusions");
        results.Add("PASS exclude source action ignores already excluded and invalid process names");
        shelf.FilterText="pin";
        if(shelf.ItemCount!=1)throw new Exception("Clipboard actions failed to filter.");
        HideActions();results.Add("PASS contextual actions search");
        Extend(1);Extend(1);
        if(!Multiple || SelectedClips().Length!=3 || !CanJoin(SelectedClips()))throw new Exception("Shift selection.");
        await Save("Clipboard-Selection");
        var ids=SelectedClips().Select(c=>c.Id).ToArray();
        var texts=await app.ClipboardService.With(v=>v.CollectText(ids,default));
        // Exercise the real modal action while its nested dispatcher is processing input.
        _=Dispatcher.InvokeAsync(()=>Run("copy"));
        JoinClips? combine=null;
        for(int i=0;i<150 && combine==null;i++)
        {
            await Task.Delay(20);
            combine=OwnedWindows.OfType<JoinClips>().SingleOrDefault(w=>w.IsLoaded && w.IsVisible);
        }
        if(combine==null)throw new Exception("Combine dialog did not open.");
        var expected=string.Join(Environment.NewLine,texts);
        try
        {
            if(combine.Result!=expected)throw new Exception("Clipboard combine order.");
            await Palette.DrawSurface(combine,"Clipboard-Combine",root);
            Palette.ClickFixture(combine,"Copy");
        }
        finally{if(combine.IsVisible)combine.Close();}
        await CheckCopy(expected);
        if(!ids.SequenceEqual(SelectedClips().Select(c=>c.Id)))throw new Exception("Combined copy changed the selection.");
        results.Add("PASS combined copy writes once and keeps history and selected entries open");
        Extend(-1);if(SelectedClips().Length!=2)throw new Exception("Shift contraction.");
        Single();if(Multiple || Current==null)throw new Exception("Clear selection.");
        results.Add("PASS range selection, combine and collapse");
        const string lines="Review the new layout\r\nTest keyboard navigation\r\nShare the prototype";
        long dataId=await app.ClipboardService.With(v=>v.Put(ClipboardItem.FromText(lines),DateTimeOffset.UtcNow.ToUnixTimeSeconds(),"Notepad"));
        SearchBox.Text="keyboard";await Ready();SearchBox.Select(2,3);
        async Task VariantReady(string name)
        {
            for(int i=0;i<150 && (running || !InVariants || Variant?.Id!=name || variantValue==null);i++)await Task.Delay(15);
            if(variantValue==null || Variant?.Id!=name || VariantPanel.Visibility!=Visibility.Visible || !Primary.IsEnabled)
                throw new Exception("Failed to show transformed copy "+name);
        }
        Run("format");
        await VariantReady("single");
        if(Browser.IsVisible || variantValue?.Text.Contains('\n')!=false)throw new Exception("Duplicate clipboard browser or single line preview.");
        results.Add("PASS inline transform opens over original search");
        VariantList.SelectedIndex=4;VariantList.SelectedIndex=5;
        await VariantReady("tasks");
        if(VariantOutput.Text!="- [ ] "+lines.Replace("\r\n","\r\n- [ ] "))throw new Exception("Stale checklist result.");
        await Save("Clipboard-Transform");
        results.Add("PASS rapid navigation previews the latest checklist");
        EditCopy();VariantOutput.Text="A private change";
        if(!EditingCopy || Outgoing()?.Text!="A private change" || SearchBox.IsEnabled)throw new Exception("Temporary editor");
        UseVariant(false);await CheckCopy("A private change");
        if(!EditingCopy || !InVariants)throw new Exception("Copy dismissed the transformation editor.");
        results.Add("PASS copy keeps transformed text editable");
        CancelEdit();await VariantReady("tasks");
        if(VariantOutput.Text.Contains("private") || !SearchBox.IsEnabled)throw new Exception("Cancel edits");
        results.Add("PASS edit disposable copy and cancel");
        SearchBox.Text="no-such-format";
        if(Outgoing()!=null || Primary.IsEnabled || VariantList.Items.Count!=0)throw new Exception("Action remained enabled without a result.");
        SearchBox.Text="duplicate";await VariantReady("unique");
        ExitVariants();await Ready();
        if(InVariants || SearchBox.Text!="keyboard" || SearchBox.SelectedText!="ybo" || Current?.Item.Id!=dataId ||
            (await app.ClipboardService.With(v=>v.Get(dataId))).Text!=lines || !Browser.IsVisible)
            throw new Exception("Transform lost original selection or changed the entry.");
        results.Add("PASS empty format search disables transfer and back restores history and caret");
        var settings=new ClipboardSettings{Owner=this};
        settings.Show();
        try
        {
            await Task.Delay(110);
            await Palette.DrawSurface(settings,"Clipboard-Storage",root);
            settings.FindSettings("clipboard paste");
            if(settings.ClipTabs?.SelectedIndex!=1)throw new Exception("Paste preferences search");
            settings.FindSettings("clipboard shortcuts");
            if(settings.ClipTabs?.SelectedIndex!=2)throw new Exception("Shortcuts preferences search");
            results.Add("PASS clipboard settings search selects the correct section");
            var clear=new ClearClips{Owner=settings};
            clear.Show();
            try
            {
                clear.Range.SelectedIndex=6;clear.Range.SelectedIndex=5;
                for(int j=0;j<100 && clear.Review==null;j++)await Task.Delay(15);
                if(clear.Review?.Items is not {Count:9,Pinned:0} || !clear.DeleteButton.IsEnabled)throw new Exception("Review unpinned entries");
                await Palette.DrawSurface(clear,"Clipboard-Clear",root);
                clear.Range.SelectedIndex=6;
                for(int j=0;j<100 && clear.Review==null;j++)await Task.Delay(15);
                if(clear.Review?.Items is not {Count:10,Pinned:1})throw new Exception("Review all entries");
                results.Add("PASS removal preview supports quick changes and explicit pins");
            }
            finally{clear.Close();}
        }
        finally{settings.Close();}
        await File.WriteAllLinesAsync(Path.Combine(root,"clipboard-checks.txt"),results);
    }
}
