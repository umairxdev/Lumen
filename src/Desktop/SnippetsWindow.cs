namespace Lumen;

public sealed class SnippetsWindow : LibraryEditor
{
    public SnippetsWindow(string initial="",string initialName="") : base(false,initial,initialName){}
}
public sealed class LinksWindow : LibraryEditor
{
    public LinksWindow() : base(true){}
}
public sealed class PromptWindow : ToolWindow
{
    readonly Dictionary<string,TextBox> fields;
    public Dictionary<string,string> Values => fields.ToDictionary(x=>x.Key,x=>x.Value.Text);
    public PromptWindow(string title,IEnumerable<string> names) : base(title)
    {
        fields=names.Distinct().ToDictionary(x=>x,x=>Field(x));
        var ok=Button("Continue",()=>DialogResult=true);
        ok.IsDefault=true;
        Bar(ok,Button("Cancel",Close));
        Loaded+=(_,_)=>fields.Values.FirstOrDefault()?.Focus();
    }
}
