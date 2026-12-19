namespace Lumen;

public sealed class InstalledWindow : ToolWindow
{
    public InstalledWindow() : base("Installed software",610)
    {
        var input=Field("Filter desktop programs");
        var list=Add(new ListBox { Height=295,Margin=new(0,8,0,0) });
        string[] items=[];
        void Filter()=>list.ItemsSource=items.Where(x=>x.Contains(input.Text,StringComparison.OrdinalIgnoreCase)).ToArray();
        input.TextChanged+=(_,_)=>Filter();
        Loaded+=async (_,_) =>
        {
            input.Focus();
            try { items=await Task.Run(Installed.Names);Filter(); }
            catch(Exception){Feedback.Text="Registry list unavailable. Open Windows Settings to view applications.";}
        };
        Text("Open Windows Settings to review, repair or uninstall programs, including Store apps. No uninstall command is run here.");
        Bar(Make("Open Installed apps",async ()=>{ await Task.Run(()=>SystemTools.Execute("Installed Apps and Uninstall"));Close(); }));
        Finish();
    }
}

public sealed class AppRules : ToolWindow
{
    public AppRules():base("Auto quit",620)
    {
        Text("Only apps listed here receive a normal close request after you switch away. Returning cancels the countdown. All other apps are excluded. Save your work before enabling a rule.");
        var rules=AppState.Rules.ToList();
        var list=Add(new ListBox { Height=160 },"Enabled rules");
        void Refresh()=>list.ItemsSource=rules.Select(r=>$"{r.Minutes} min · {r.Path}").ToArray();
        Refresh();
        var delay=Field("Minutes away, from 1 to 1440","30");
        Bar(Button("Choose app…",()=>
        {
            if(!int.TryParse(delay.Text,out int minutes) || minutes is <1 or >1440)throw new FormatException("Invalid delay.");
            var picker=new Microsoft.Win32.OpenFileDialog { Filter="Windows app|*.exe" };
            if(picker.ShowDialog(this)!=true)return;
            if(!AutoClose.Eligible(picker.FileName))throw new InvalidOperationException("Choose a non-system application.");
            rules.RemoveAll(x=>x.Path==picker.FileName);
            rules.Add(new(picker.FileName,minutes));Refresh();
        }),Button("Exclude selected",()=>{if(list.SelectedIndex>=0)rules.RemoveAt(list.SelectedIndex);Refresh();}),
            Button("Clear",()=>{rules.Clear();Refresh();}),Make("Save",async () =>
        {
            var data=rules.ToArray();
            await Task.Run(()=>Disk.Save(Path.Combine(AppState.Root,"autoquit.json"),data));
            AppState.Auto?.Dispose();
            AppState.Auto=new(data);
            AppState.Rules=data;
            Close();
        }));
        Finish();
    }
}
