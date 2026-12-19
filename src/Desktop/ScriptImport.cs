namespace Lumen;

public sealed class ScriptImport:WorkspaceWindow
{
    readonly TextBox name=Studio.Describe(new TextBox{Width=245,MaxLength=120},"Command name");
    readonly TextBox timeout=Studio.Describe(new TextBox{Width=82,Text="15",MaxLength=3},"Timeout in seconds");
    readonly StackPanel file;
    readonly TextBlock alert=Paragraph("Scripts can access your files and network with your Windows permissions. Review the source before you install.",12);
    readonly CommandInputs inputs;
    string path="",runtime="";
    internal CommandInputs Arguments=>inputs;
    public ScriptImport():base("Add a script",552,483)
    {
        var title=Studio.Text("Add a script",16,"Ink",true);
        title.Margin=new(8,0,0,0);Header.Children.Add(title);
        var form=new StackPanel{Margin=new(23,17,23,20)};
        Work.Children.Add(new ScrollViewer{Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        file=Studio.Group(form);
        alert.Margin=new(4,8,6,0);form.Children.Add(alert);
        var command=Studio.Group(form,"Command");
        Studio.Row(command,"Command name",name);
        Studio.Row(command,"Timeout in seconds",timeout,"From 1 to 300");
        inputs=new(this,form,[],"Inputs","The script receives inputs as JSON on stdin and as environment variables such as LUMEN_ARG_count.");
        Refresh();
        PreviewKeyDown+=ActionShortcuts;
    }
    void Refresh()
    {
        file.Children.Clear();
        string details=runtime switch{"powershell"=>"PowerShell","cmd"=>"CMD","python"=>"Python",_=>"PS1, CMD or PY"};
        var pick=Studio.Route(path==""?"Choose a local script…":Path.GetFileName(path),"\uE756",Pick,details);
        pick.ToolTip=path==""?"Select a local script to review (Ctrl + O)":path;
        file.Children.Add(pick);
        if(path=="")Primary("Choose script",Pick,"Ctrl  O");
        else Primary("Review script",Review,"Ctrl  Enter");
        Notice(path==""?"Select a script":"Source review required");
    }
    void Pick()
    {
        var picker=new Microsoft.Win32.OpenFileDialog{Title="Choose a script",Filter="Local scripts|*.ps1;*.cmd;*.py"};
        if(picker.ShowDialog(this)==true)SelectScript(picker.FileName);
    }
    internal void SelectScript(string next)
    {
        var interpreter=Path.GetExtension(next).ToLowerInvariant() switch{".ps1"=>"powershell",".cmd"=>"cmd",".py"=>"python",_=>""};
        if(interpreter==""){Notice("Choose a PS1, CMD or PY file.",true);return;}
        if(name.Text=="" || name.Text==Path.GetFileNameWithoutExtension(path))name.Text=Path.GetFileNameWithoutExtension(next);
        path=next;runtime=interpreter;
        Refresh();
        name.Focus();name.SelectAll();
    }
    internal Task<AddonPackage> Prepare(CancellationToken stop)
    {
        var title=name.Text.Trim();
        if(!Manifest.Title(title))throw new FormatException("Choose a command name of up to 120 characters.");
        if(!int.TryParse(timeout.Text,out var limit) || limit is <1 or >300)throw new FormatException("Use a timeout between 1 and 300 seconds.");
        var fields=inputs.Values;
        var source=path;
        var interpreter=runtime;
        return Task.Run(async()=>
        {
            if(!Apps.Local(source))throw new InvalidDataException("Choose a local script.");
            byte[] bytes=await MediaClient.Read(source,AddonPackage.MaxBytes,stop);
            stop.ThrowIfCancellationRequested();
            return AddonPackage.Script(title,interpreter,fields,limit,bytes);
        },stop);
    }
    void Review()=>Perform(async stop=>
    {
        Work.IsEnabled=false;
        try
        {
            var reviewed=await Prepare(stop);
            stop.ThrowIfCancellationRequested();
            if(ShowChild(new TrustExtension(reviewed)))DialogResult=true;
            else Notice("Review cancelled");
        }
        finally{Work.IsEnabled=true;}
    },label:"Reading script…");
    private protected override IEnumerable<ShelfAction> Actions()
    {
        if(path!="")yield return new("Review script","\uE890","Ctrl + Enter",Review);
        yield return new("Choose a local script…","\uE8B7","Ctrl + O",Pick);
        if(inputs.Values.Length<16)yield return new("Add input…","\uE710","Ctrl + N",inputs.Add);
    }
}
