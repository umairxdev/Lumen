namespace Lumen;

internal sealed class KeyboardGuide:ToolWindow
{
    public KeyboardGuide():base("Keyboard shortcuts",431)
    {
        var panel=Studio.Group(Form,"Launcher");
        foreach(var (title,key) in new[]{("Show actions","Ctrl + K"),("Open settings","Ctrl + ,"),("Settings for selection","Ctrl + Shift + ,"),("Open by position","Ctrl + 1 – 9"),("Go back","Esc")})
            Studio.Row(panel,title,Studio.Text(key,12.5,"Muted"));
        var clips=Studio.Group(Form,"Clipboard History");
        foreach(var (title,key) in new[]{("Filter by type","Ctrl + P"),("Filter by app","Ctrl + Shift + P"),("Filter by date","Ctrl + D"),("Quick look","F3"),("Select several entries","Shift + ↑ / ↓"),("Combine selected entries","Enter"),("Copy","Ctrl + Enter"),("Transform a copy","Ctrl + T"),("Paste plain text","Ctrl + Shift + V"),("Pin or unpin","Ctrl + ."),("Rename","Ctrl + E"),("Save as note","Ctrl + N")})
            Studio.Row(clips,title,Studio.Text(key,12.5,"Muted"));
        Finish();
    }
}
