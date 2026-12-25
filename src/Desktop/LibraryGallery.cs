using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Controls.Primitives;

namespace Lumen;

public partial class Palette
{
    internal async Task LibraryGallery()
    {
        if(app.Root==Brand.Home || !Path.GetFileName(app.Root).StartsWith("gallery",StringComparison.OrdinalIgnoreCase))return;
        var active=await Task.Run(()=>{
            var book=app.Book.Value;
            book.Save("gallery-lunch","# Team lunch\r\nCafé on Market Street. Ask about the terrace.",false);
            book.Save("gallery-ideas","# Ideas for autumn\r\nTry the map view for short walks.",false);
            book.Save("gallery-shortcuts","# Useful shortcuts\r\nCtrl + K for actions in the launcher.",false);
            book.Save("gallery-retro","# Weekly review\r\nThe prototypes are ready for a first look.",false);
            book.Save("gallery-workshop","# Workshop agenda\r\nPlan a quiet space for sketching and discussion.",true);
            return book.Save("gallery-design","# Design review\r\nThursday, 10:30 am · Studio 2\r\n\r\n## Decisions\r\nKeep the new search field **visible**. Use the same shortcuts in every view.\r\n\r\n## Before the review\r\n- [x] Collect feedback from the team\r\n- [ ] Check the compact layout\r\n- [ ] Share the prototype with Umair\r\n\r\n> Bring the printed color samples.",true);
        });
        var window=new NoteWindow(active,true){Owner=this};window.Show();
        try{await window.VerifyLibrary(app.Root);}finally{window.Close();}
        var settings=new Settings(){Owner=this};settings.Show();
        try
        {
            settings.FindSettings("retention");
            if(settings.CurrentSection!="clips")throw new InvalidOperationException("Settings search did not navigate.");
            settings.FindSettings("theme");
            if(settings.CurrentSection!="appearance")throw new InvalidOperationException("Settings theme lookup.");
            settings.FindSettings("");
            settings.Width=686;settings.Height=465;
            await DrawSurface(settings,"Settings-Compact",app.Root);
        }
        finally{settings.Close();}
    }
    internal static async Task DrawSurface(Window dialog,string file,string root)
    {
        await dialog.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
        await Task.Delay(95);
        var element=(FrameworkElement)dialog;
        var bounds=new Rect(0,0,element.ActualWidth,element.ActualHeight);
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(29,67,90),Color.FromRgb(36,22,47),42),null,bounds);
            dc.DrawRectangle(new VisualBrush(element){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=bounds,Stretch=Stretch.None,AlignmentX=AlignmentX.Left,AlignmentY=AlignmentY.Top},null,bounds);
        }
        var bitmap=new RenderTargetBitmap((int)Math.Ceiling(bounds.Width*1.5),(int)Math.Ceiling(bounds.Height*1.5),144,144,PixelFormats.Pbgra32);
        bitmap.Render(visual);bitmap.Freeze();
        await Task.Run(()=>{
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream=File.Create(Path.Combine(root,file+".png"));encoder.Save(stream);
        });
    }
}

public partial class NoteWindow
{
    internal async Task VerifyLibrary(string root)
    {
        async Task Until(Func<bool> ready,string label)
        {
            for(int i=0;i<160 && !ready();i++)await Task.Delay(25);
            if(!ready())throw new Exception("Notes "+label);
        }
        await Until(()=>Results.Items.Count>=6 && !loading,"initial results");
        ShowPreview(true);
        if(TaskLabel.Text!="1 of 3 complete" || !ProgressButton.IsVisible || FormatStrip.IsVisible)
            throw new Exception("Reading mode task summary.");
        await Palette.DrawSurface(this,"Notes",root);
        Theme.Apply("Glacier",true,Theme.Current with {Motion=true});Compose();
        await Palette.DrawSurface(this,"Notes-Glacier",root);
        var normal=(Width,Height);
        Width=MinWidth;Height=MinHeight;
        await Palette.DrawSurface(this,"Notes-Narrow",root);
        if(!previewButton.IsVisible || !ProgressButton.IsVisible || modeLabel.IsVisible || Library.IsVisible)throw new Exception("Narrow note controls.");
        (Width,Height)=normal;
        await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ApplicationIdle);
        if(!Library.IsVisible)throw new Exception("Sidebar did not return after resizing.");
        Theme.Apply("Dark",false);Compose();
        if(Preview.Document.Blocks.Count<6)throw new Exception("Markdown preview.");
        int expanded=Preview.Document.Blocks.Count;
        ToggleSection(2);await viewSave;
        if(folded.Count!=1 || Preview.Document.Blocks.Count>=expanded)throw new Exception("Fold preview.");
        if((await Task.Run(()=>app.Book.Value.Get(current.Id)))?.Folds!="2")throw new Exception("Persisted view.");
        await Palette.DrawSurface(this,"Notes-Collapsed",root);
        FoldAll(false);await viewSave;
        if(Preview.Document.Blocks.Count!=expanded)throw new Exception("Restoring section.");
        ProgressButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!shelf.Opened || shelf.ItemCount!=6)throw new Exception("Expected three tasks and three headings.");
        await Palette.DrawSurface(this,"Notes-Outline",root);shelf.Hide();
        ShowPreview(false);
        var before=Editor.Text;
        FindVisible(true,true);find.Text="review";replacement.Text="session";
        if(hits==null || hits.Count!=2 || !Editor.SelectedText.Equals("review",StringComparison.OrdinalIgnoreCase))
            throw new Exception("Find in note.");
        int hit=Editor.SelectionStart;Find(false);
        if(Editor.SelectionStart==hit)throw new Exception("Find next.");
        await Palette.DrawSurface(this,"Notes-Replace",root);
        ChangeMatch(true);
        if(Editor.Text!=before.Replace("review","session",StringComparison.OrdinalIgnoreCase) || !Editor.CanUndo)
            throw new Exception("Replace all.");
        Editor.Undo();
        if(Editor.Text!=before)throw new Exception("Replace all undo.");
        FindVisible(false);
        if(!FormatStrip.IsVisible || ProgressButton.IsVisible)throw new Exception("Editing toolbar visibility.");
        Editor.Select(2,6);
        FormatTools.Children.OfType<Button>().Single(b=>b.ToolTip?.ToString()=="Bold (Ctrl B)").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(!Editor.Text.StartsWith("# **Design**"))throw new Exception("Selection formatting.");
        await Flush();
        var stored=await Task.Run(()=>app.Book.Value.Get(current.Id));
        if(stored?.Body!=Editor.Text)throw new Exception("Save before switching.");
        Format("bold");await Flush();
        search.Text="nothing";search.Text="useful shortc";
        await Until(()=>Results.Items.Count==1,"search");
        Results.SelectedIndex=0;
        await Until(()=>NoteId=="gallery-shortcuts" && !loading,"switch");
        search.Clear();
        ShowPreview(false);
        Editor.CaretIndex=Editor.Text.Length;
        Editor.SelectedText="\r\n- [ ] Try a second action";Editor.CaretIndex=Editor.Text.Length;Format("toggle");await Flush();
        if(!Editor.Text.Contains("[x] Try"))throw new Exception("Task toggle.");
        Editor.SelectedText="\r\n- [ ] Move this row";
        Editor.CaretIndex=Editor.Text.Length;
        string originalOrder=Editor.Text;
        MoveListItem(-1);
        if(Editor.Text.IndexOf("Move this row",StringComparison.Ordinal)>Editor.Text.IndexOf("Try a second action",StringComparison.Ordinal))throw new Exception("Reorder checklist.");
        Editor.Undo();if(Editor.Text!=originalOrder)throw new Exception("Undo moved list.");
        ShowCommands();await Palette.DrawSurface(this,"Notes-Actions",root);shelf.Hide();
        ShowLibrary(false);Width=513;Height=390;
        await Palette.DrawSurface(this,"Notes-Floating",root);
        ShowLibrary(true);
        await Until(()=>shown.Count>=6 && !loading,"reload after float");
        for(int cycle=0;cycle<6;cycle++)
        {
        await NewNote();
        await Until(()=>!searchPending && Results.SelectedIndex<0 && !loading,"create empty draft");
        if(Editor.Text.Length!=0)throw new Exception("New note overwritten.");
        Editor.Text="# Fast edit\r\nReopen this";
        string created=current.Id;
        await Flush();await Reload();
        Results.SelectedIndex=0;Results.SelectedIndex=1;Results.SelectedIndex=shown.ToList().FindIndex(x=>x.Id==created);
        await Until(()=>!loading && current.Id==created,"rapid note switching");
        await Trash(false);
        await Until(()=>!loading && current.Id!=created,"switch after trash");
        Scope.SelectedIndex=(int)NoteScope.Trash;
        await Until(()=>!loading && trash && current.Id==created,"open Trash");
        if(!Editor.IsReadOnly || !Editor.Text.Contains("Reopen this"))throw new Exception("Trash did not preserve note.");
        FindVisible(true,true);
        if(replaceBar.IsVisible || !Editor.IsReadOnly)throw new Exception("Trash exposed a writable find bar.");
        FindVisible(false);
        await Trash(true);
        await Until(()=>!trash && !loading,"restore note");
        if(await Task.Run(()=>app.Book.Value.Get(created)?.Body)!="# Fast edit\r\nReopen this")throw new Exception("Restored body.");
        }
        await File.WriteAllLinesAsync(Path.Combine(root,"notes-checks.txt"),["PASS note library and rendered Markdown","PASS task summary opens outline","PASS compact reading controls","PASS editing toolbar formats the selected text","PASS collapsed headings persist with the original body","PASS find and navigate matching text","PASS replace all in one undo","PASS Trash hides replacement controls","PASS edit and flush to SQLite","PASS search, switch and checklist","PASS heading and task navigation","PASS move and undo a checklist item","PASS quick switching and new draft","PASS trash and restore across 6 fast filter changes"]);
    }
}
