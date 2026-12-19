namespace Lumen;

internal sealed class EngineWindow:ToolWindow
{
    readonly EnginePackage? package;
    readonly string exe,initial;
    readonly ProgressBar progress;
    readonly StackPanel options;
    readonly Button cancel;
    CancellationTokenSource? work;
    internal EngineWindow(string title,string path,EnginePackage? package):base(title,496)
    {
        this.package=package;initial=path;exe=package?.Exe??"python.exe";
        options=Add(new StackPanel());
        if(path!="")
        {
            var group=Studio.Group(options,"In use");
            var clear=Studio.Icon("\uE738","Disconnect runtime",()=>{
                bool managed=package!=null && EnginePackages.Managed(AppState.Root,initial,package);
                string warning=managed?"Disconnect and remove the managed runtime files? Models will stay installed.":"Disconnect this program? Its files will stay on disk.";
                if(MessageBox.Show(this,warning,Title,MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)==MessageBoxResult.OK)
                    Run((_,_)=>Task.FromResult(""));
            });
            Studio.Row(group,exe,clear,path);
        }
        var local=Studio.Group(options,"On this PC",package==null?
            "Select the Python interpreter from an environment with CTranslate2 and SentencePiece. See the translation setup guide in docs/LANGUAGE.md.":
            "Select a trusted Windows executable with its companion libraries, or use a verified Windows x64 archive.");
        Studio.Link(local,"Choose "+exe+"…","\uE8B7",()=>{
            var selected=PickFile(this,"Runtime|"+exe);
            if(selected!="")Run((_,_)=>Task.FromResult(selected));
        });
        if(package!=null)
        {
            Studio.Link(local,"Import runtime ZIP…","\uE8B7",()=>{
                var zip=PickFile(this,"Runtime archive|*.zip");
                if(zip=="")return;
                Run(async(progress,token)=>{
                    if(!Apps.Local(zip))throw new InvalidDataException("Choose a local ZIP file.");
                    await using var stream=File.OpenRead(zip);
                    return await EnginePackages.Import(AppState.Root,package,stream,progress,token);
                },true);
            },package.Version);
            var online=Studio.Group(options,"From GitHub",AppState.Config.Offline?
                "Strict offline mode is on. Local imports are available.":"Windows x64 CPU build from ggml-org. The archive must match the expected SHA-256 before extraction.");
            if(!AppState.Config.Offline)
            {
                Studio.Link(online,"Download and install…","\uE896",()=>{
                    string review=package.Name+" "+package.Version+"  ·  Windows x64\n\n"+package.Url+"\n\nSHA-256\n"+package.Hash;
                    var check=new ReviewWindow("Install runtime",review,false,"Download and verify","This downloads an executable package from GitHub. It runs only when you use this tool."){Owner=this};
                    if(check.ShowDialog()==true)Run((progress,token)=>EnginePackages.Download(AppState.Root,package,AppState.Config.Offline,progress,token),true);
                },$"{package.Size/1048576d:N1} MiB");
            }
            Studio.Link(online,"Package details","\uE946",()=>new ReviewWindow("Package details",
                $"{package.Name} {package.Version}\r\nWindows x64  ·  CPU\r\n{package.Size:N0} bytes\r\n\r\n{package.Url}\r\n\r\nSHA-256\r\n{package.Hash}\r\n\r\nUpstream project license    MIT\r\nBundled components have their own terms."){Owner=this}.ShowDialog(),package.Version);
        }
        progress=Add(new ProgressBar{Height=4,Margin=new(0,9,0,2),Visibility=Visibility.Collapsed});
        cancel=Button("Cancel",()=>work?.Cancel());
        Add(cancel);cancel.HorizontalAlignment=HorizontalAlignment.Right;cancel.Margin=new(0,9,0,0);cancel.Visibility=Visibility.Collapsed;
        Closing+=(_,e)=>{if(work!=null && !AppState.Exiting){work.Cancel();e.Cancel=true;}};
        Finish();
    }
    async void Run(Func<IProgress<double>,CancellationToken,Task<string>> get,bool creates=false)
    {
        if(work!=null)return;
        using var cts=CancellationTokenSource.CreateLinkedTokenSource(Stop.Token);
        work=cts;
        options.IsEnabled=false;
        progress.Value=0;progress.Visibility=cancel.Visibility=Visibility.Visible;
        var report=new Progress<double>(x=>{if(work==cts){progress.Value=x;Feedback.Text=$"Verifying runtime  ·  {x:F0}%";}});
        string path="";
        bool saved=false;
        try
        {
            path=await Task.Run(async ()=>{
                string selected=await get(report,cts.Token);
                if(selected!="" && (!Apps.Local(selected) || !Path.GetFileName(selected).Equals(exe,StringComparison.OrdinalIgnoreCase) ||
                    !File.Exists(selected) || (File.GetAttributes(selected)&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0))
                    throw new FormatException("Select "+exe+" on a local drive.");
                return selected;
            },cts.Token);
            cts.Token.ThrowIfCancellationRequested();
            var current=AppState.Models;
            await AppState.SaveModels(package==EnginePackages.Llama?current with{Llama=path}:package==EnginePackages.Whisper?
                current with{Whisper=path}:current with{Translation=path});
            saved=true;
            if(package!=null && !string.Equals(path,initial,StringComparison.OrdinalIgnoreCase))
                await Task.Run(()=>EnginePackages.Remove(AppState.Root,initial,package));
            work=null;
            if(IsVisible)Close();
        }
        catch(OperationCanceledException){Feedback.Text="Cancelled.";}
        catch(Exception e){Feedback.Text=saved?"Path updated. Could not remove the previous runtime.":e.Message;}
        finally
        {
            if(creates && !saved && package!=null && !string.Equals(path,initial,StringComparison.OrdinalIgnoreCase) && path!="")
            {
                try{await Task.Run(()=>EnginePackages.Remove(AppState.Root,path,package));}catch(Exception){Feedback.Text="Could not clean up the unused runtime.";}
            }
            options.IsEnabled=true;work=null;
            progress.Visibility=cancel.Visibility=Visibility.Collapsed;
        }
    }
}
