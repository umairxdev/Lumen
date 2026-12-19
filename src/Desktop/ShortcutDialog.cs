namespace Lumen;

internal sealed class ShortcutDialog:ToolWindow
{
    internal string Value="";
    internal static string Help(string hyper)=>hyper=="Off"?
        "Press Ctrl or Alt with a key, or type a shortcut.":
        "Press a combination or type Hyper+J to use "+hyper.Replace("+"," + ")+".";
    public ShortcutDialog(string current):base("Launcher shortcut",414)
    {
        var shortcut=new ShortcutField(current);
        var group=Studio.Group(Form);
        Studio.Row(group,"Open "+Brand.Name,shortcut,"","\uE765");
        Text(Help(AppState.Config.Hyper)+" Backspace clears the field.");
        var save=Button("Set shortcut",()=>{
            Value=shortcut.Value;
            DialogResult=true;
        });
        void Check()
        {
            string message=BindingRules.Conflict(AppState.Config,null,"",shortcut.Value,AppState.BindingTitle);
            save.IsEnabled=message=="";
            Feedback.Text=message;Feedback.Visibility=message==""?Visibility.Collapsed:Visibility.Visible;
        }
        shortcut.Changed+=Check;
        save.IsDefault=true;Check();
        Bar(Button("Cancel",Close),save);Finish();
        Loaded+=(_,_)=>shortcut.Input.Focus();
    }
}
