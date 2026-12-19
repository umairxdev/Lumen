namespace Lumen;

public partial class Palette
{
    async Task BindingGallery()
    {
        if(app.Root==Brand.Home || !Path.GetFileName(app.Root).StartsWith("gallery",StringComparison.OrdinalIgnoreCase))return;
        var output=new List<string>();
        void Check(bool ok,string label)
        {
            if(!ok)throw new InvalidOperationException(label);
            output.Add("PASS "+label);
        }
        var entry=app.Bindable().First(x=>x.Id=="clips");
        var editor=new BindingEditor(entry){Owner=this};
        editor.Show();
        try
        {
            editor.Alias="clip";
            editor.Shortcut.Input.Focus();
            await Task.Delay(50);
            Check(editor.Shortcut.Input.IsKeyboardFocused && editor.IsActive,"recorder focus");
            if(app.PrimaryId==0)throw new InvalidOperationException("Fixture needs a registered launcher shortcut.");
            PostMessage(new WindowInteropHelper(this).Handle,0x312,app.PrimaryId,0);
            for(int i=0;i<100 && editor.Shortcut.Value=="";i++)await Task.Delay(12);
            Check(editor.Shortcut.Value==app.Shortcut && editor.IsVisible,"global shortcut is recorded instead of running");
            Check(editor.Problem.Contains("opens"),"reserved launcher shortcut warning");
            editor.Shortcut.Capture("Ctrl+Shift+V");
            editor.Apply.Focus();
            Check(editor.Problem=="" && editor.Apply.IsEnabled,"valid shortcut enables save");
            await DrawSurface(editor,"ShortcutEditor",app.Root);
        }
        finally {editor.Close();}
        Check(app.Config.For(entry).Alias=="","cancel does not save");
        var before=app.Config;
        var cached=app.SearchSnapshot();
        Check(ReferenceEquals(cached,app.SearchSnapshot()),"search reuses stable command snapshot");
        app.Config=before.Update(entry,new("clip","Ctrl+Shift+V"));
        Check(!ReferenceEquals(cached,app.SearchSnapshot()),"shortcut changes invalidate snapshot");
        var page=new Settings("shortcuts","notes"){Owner=this};
        page.Show();
        try
        {
            await Task.Delay(75);
            Check(page.FocusedCommand=="notes","open Settings on the selected command");
            page.CommandScope!.SelectedItem="Assigned";
            Check(page.FocusedCommand=="clips" && page.CommandList!.Items.Count==1,"assigned shortcuts filter");
            await DrawSurface(page,"Shortcuts-Assigned",app.Root);
            page.FindCommand("shift ctrl v");
            Check(page.FocusedCommand=="clips","find assigned keys in different order");
            page.FindCommand("nothing matches these keys");
            Check(page.FocusedCommand==null,"no stale command when search is empty");
            page.FindSettings("clipboard retention");
            Check(page.CurrentSection=="clips","find clipboard preferences");
            page.FindSettings("zzzyyyyyylumen");
            Check(!page.Scroll.IsVisible && page.NoSettings.IsVisible,"no unrelated settings under an empty search");
            page.CancelSearch();
            Check(page.CurrentSection=="shortcuts" && page.Scroll.IsVisible,"escape returns to the original page");
        }
        finally {page.Close();app.Config=before;}
        await File.WriteAllLinesAsync(Path.Combine(app.Root,"binding-checks.txt"),output);
    }
}
