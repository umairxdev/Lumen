using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Media.Imaging;

namespace Lumen;

internal sealed class UpdatesWindow:ToolWindow
{
    static string Platform=>RuntimeInformation.ProcessArchitecture==Architecture.Arm64?"win-arm64":"win-x64";
    readonly StackPanel sources=new(),details=new();
    readonly TextBox address=new(){MaxLength=2048,Padding=new(9,7,9,7),Margin=new(1,5,1,0)};
    bool busy;
    internal UpdatesWindow():base("Check for updates",464)
    {
        var here=Studio.Group(Form);
        var art=new IconBitmapDecoder(new Uri("pack://application:,,,/Lumen.ico"),
            BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        var logo=new System.Windows.Controls.Image{Width=32,Height=32,
            Source=art.Frames.OrderByDescending(frame=>frame.PixelWidth).First()};
        RenderOptions.SetBitmapScalingMode(logo,BitmapScalingMode.HighQuality);
        var line=new DockPanel{Margin=new(0,12,0,12)};
        logo.Margin=new(0,0,12,0);
        Studio.Dock(line,logo,Dock.Left);
        var words=new StackPanel();
        words.Children.Add(Studio.Text($"{Brand.Name}  {ReleaseInfo.Current}",14,"Ink",true));
        words.Children.Add(Studio.Text($"Windows {Platform[4..]}  ·  Unsigned preview",12,"Muted"));
        line.Children.Add(words);
        here.Children.Add(line);
        sources.Margin=new(0,18,0,0);
        details.Margin=new(0,14,0,0);
        details.Visibility=Visibility.Collapsed;
        Add(sources);
        var options=Studio.Group(sources,"Release source");
        Studio.Link(options,"Open release file…","\uE8E5",Open,"release.json");
        if(!AppState.Config.Offline)
        {
            Studio.Link(options,"Check a website…","\uE774",Online);
        }
        var hint=Studio.Text(AppState.Config.Offline?"Strict offline mode is on. Choose release.json from a source you trust.":"Use a release file or its direct HTTPS address from a source you trust.",12,"Muted");
        hint.TextWrapping=TextWrapping.Wrap;hint.Margin=new(3,7,3,3);sources.Children.Add(hint);
        Add(details);
        Feedback.Visibility=Visibility.Collapsed;
        Finish();
        address.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;CheckOnline();}};
        AutomationProperties.SetName(address,"Direct HTTPS URL of release.json");
    }

    void Online()
    {
        if(busy)return;
        details.Visibility=Visibility.Visible;
        details.Children.Clear();Feedback.Text="";
        var source=Studio.Group(details,"Direct address");
        if(address.Parent is Panel previous)previous.Children.Remove(address);
        source.Children.Add(address);
        Studio.Link(source,"Check online","\uE72C",CheckOnline);
        address.Focus();
    }
    void CheckOnline()=>Do(async token=>{
        string link=address.Text;
        var loaded=await ReleaseInfo.Fetch(link,Platform,AppState.Config.Offline,token);
        token.ThrowIfCancellationRequested();
        ShowRelease(loaded);
    });
    void Open()
    {
        if(busy)return;
        string path=PickFile(this,"Lumen release|*.json");
        if(path=="")return;
        Do(async token=>
        {
            var info=await Task.Run(async ()=>{
                Local(path);
                await using var input=File.OpenRead(path);
                return await ReleaseInfo.Read(input,Platform,token);
            },token);
            token.ThrowIfCancellationRequested();
            ShowRelease(info);
        });
    }
    static void Local(string file)
    {
        if(!Apps.Local(file) || (File.GetAttributes(file)&(FileAttributes.Offline|FileAttributes.ReparsePoint))!=0)
            throw new IOException("Select a file stored locally on this PC.");
    }
    internal void ShowRelease(ReleaseInfo info)
    {
        details.Visibility=Visibility.Visible;
        details.Children.Clear();
        var current=Version.Parse(ReleaseInfo.Current);
        var label=info.Number==current?"Matches your version":info.Number>current?"New version available":"Older version";
        var group=Studio.Group(details,label+"  ·  "+info.Version);
        foreach(var file in info.Files.OrderBy(x=>x.Name))
        {
            bool isZip=file.Name.EndsWith(".zip",StringComparison.Ordinal);
            Studio.Link(group,isZip?"Verify portable ZIP…":"Verify installer…",isZip?"\uE8B7":"\uE74C",()=>Verify(info,isZip),
                $"{file.Bytes/1048576d:N1} MiB");
        }
        var hint=Studio.Text("A matching checksum confirms the file matches this manifest. Verify the source separately. Lumen never installs updates automatically.",12,"Muted");
        hint.TextWrapping=TextWrapping.Wrap;hint.Margin=new(3,7,3,2);details.Children.Add(hint);
    }
    void Verify(ReleaseInfo info,bool zip)
    {
        if(busy)return;
        var path=PickFile(this,zip?"Lumen portable|*.zip":"Lumen installer|*.msi");
        if(path=="")return;
        Do(async token=>
        {
            var match=await Task.Run(()=>{Local(path);return info.Verify(path,token);},token);
            token.ThrowIfCancellationRequested();
            Feedback.Text="SHA-256 matches  ·  "+match.Name;
        });
    }
    async void Do(Func<CancellationToken,Task> work)
    {
        if(busy)return;
        busy=true;details.IsEnabled=sources.IsEnabled=false;
        Feedback.SetResourceReference(TextBlock.ForegroundProperty,"Accent");
        Feedback.Visibility=Visibility.Visible;
        Feedback.Text="Checking…";
        try
        {
            await work(Stop.Token);
            if(Feedback.Text=="Checking…"){Feedback.Text="";Feedback.Visibility=Visibility.Collapsed;}
        }
        catch(OperationCanceledException){if(!Stop.IsCancellationRequested)Feedback.Text="The check timed out.";}
        catch(Exception e)
        {
            Feedback.SetResourceReference(TextBlock.ForegroundProperty,"Alert");
            Feedback.Text=e is InvalidDataException or InvalidOperationException or IOException?e.Message:"Couldn’t read this source. Check the location and try again.";
        }
        finally{busy=false;details.IsEnabled=sources.IsEnabled=true;}
    }
}
