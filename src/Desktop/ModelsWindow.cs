namespace Lumen;

public partial class App
{
    internal ModelSettings Models=new();
    internal void LoadModels()
    {
        try
        {
            var data=Disk.Load<ModelSettings>(Path.Combine(Root,"models.json"))??new();
            foreach(var model in data.Installed)model.Validate();
            if(data.Styles is not {Length:>0} || data.Styles.Any(s=>s==null || !Manifest.Title(s.Name) || s.Corrections==null || s.Prefix==null || s.Suffix==null))
                data=data with {Styles=[VoiceStyle.Original,VoiceStyle.Sentence]};
            Models=data;
        }
        catch(Exception){Models=new();}
    }
    internal async Task SaveModels(ModelSettings next)
    {
        await Task.Run(()=>Disk.Save(Path.Combine(Root,"models.json"),next));
        Models=next;
    }
}
public sealed class ModelsWindow:ToolWindow
{
    public ModelsWindow():base("Local models",513)=>Reload();
    void Reload()
    {
        Form.Children.Clear();
        var installed=AppState.Models.Installed;
        var library=Studio.Group(Form,installed.Length>0?"Installed on this PC":"Add a model",
            installed.Length>0?"Select a model to see its source details or remove the local copy.":"Choose a model for chat, dictation or translation, then set up its runtime below.");
        foreach(var item in installed)
        {
            string glyph=item.Kind switch{"Whisper"=>"\uE720","GGUF"=>"\uE945",_=>"\uE8C1"};
            Studio.Link(library,item.Name,glyph,()=>{
                new ModelDetails(item){Owner=this}.ShowDialog();Reload();
            },$"{item.Size/1048576d:N1} MiB");
        }
        Studio.Link(library,"Import a file…","\uE8B7",()=>{new ImportModel{Owner=this}.ShowDialog();Reload();},"Local");
        Studio.Link(library,"Browse downloads","\uE896",()=>{new DownloadModel{Owner=this}.ShowDialog();Reload();},AppState.Config.Offline?"Offline":"Online");
        var engines=Studio.Group(Form,"Runtimes","These programs run only when you use their tools. Select executables from sources you trust.");
        var settings=AppState.Models;
        void AddRuntime(string name,string glyph,string path,EnginePackage? engine)
        {
            Studio.Link(engines,name,glyph,()=>{new EngineWindow(name,path,engine){Owner=this}.ShowDialog();Reload();},
                path==""?"Set up":engine!=null && EnginePackages.Managed(AppState.Root,path,engine)?engine.Version:"Configured");
        }
        AddRuntime("AI chat  ·  llama.cpp","\uE945",settings.Llama,EnginePackages.Llama);
        AddRuntime("Dictation  ·  whisper.cpp","\uE720",settings.Whisper,EnginePackages.Whisper);
        AddRuntime("Translation  ·  Python","\uE8C1",settings.Translation,null);
        if(installed.Any(m=>m.Kind=="GGUF"))
        {
            var mode=new ComboBox{ItemsSource=new[]{"Model default","Precise"},SelectedIndex=settings.PreciseReplies?1:0,Width=151};
            Studio.Row(Studio.Group(Form),"Local chat style",mode,"Precise uses zero temperature for less variation.");
            mode.SelectionChanged+=async (_,_)=>{
                if(!mode.IsEnabled)return;
                Form.IsEnabled=false;
                try{await AppState.SaveModels(AppState.Models with{PreciseReplies=mode.SelectedIndex==1});}
                catch(Exception ex){mode.SelectedIndex=AppState.Models.PreciseReplies?1:0;MessageBox.Show(this,ex.Message,Title);}
                finally{Form.IsEnabled=true;}
            };
        }
    }
}
internal sealed class ModelDetails:ToolWindow
{
    internal ModelDetails(LocalModel model):base("Model details",463)
    {
        var g=Studio.Group(Form,model.Name);
        Studio.Row(g,"Format",Studio.Text(model.Kind,13,"Muted"));
        Studio.Row(g,"Size",Studio.Text($"{model.Size/1048576d:N1} MiB",13,"Muted"));
        if(model.Kind=="Translation")Studio.Row(g,"Languages",Studio.Text(model.From+"  →  "+model.To,13,"Muted"));
        Text(model.License);
        var digest=Field("SHA-256",model.Digest,2);digest.IsReadOnly=true;
        var remove=Make("Remove model…",async ()=>{
            if(MessageBox.Show(this,"Remove the local copy of "+model.Name+"? Your original file is unchanged.",Title,
                MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            var current=AppState.Models;
            await AppState.SaveModels(current with {Installed=current.Installed.Where(m=>m.Id!=model.Id).ToArray()});
            try{await Task.Run(()=>ModelStore.Remove(AppState.Root,model));}
            catch{await AppState.SaveModels(current);throw;}
            if(IsVisible)Close();
        });
        remove.SetResourceReference(ForegroundProperty,"Alert");
        Bar(remove,Button("Done",Close));Finish();
    }
}

internal class ModelTaskWindow:ToolWindow
{
    CancellationTokenSource? operation;
    readonly ProgressBar progress;
    protected ModelTaskWindow(string name):base(name,560)
    {
        progress=new ProgressBar{Minimum=0,Maximum=100,Height=4,Margin=new(0,8,0,2),Visibility=Visibility.Collapsed};
    }
    protected void Actions(string label,Func<IProgress<double>,CancellationToken,Task<LocalModel>> create)
    {
        Add(progress);
        Bar(Make(label,async()=>
        {
            if(operation!=null)return;
            using var cancel=CancellationTokenSource.CreateLinkedTokenSource(Stop.Token);
            operation=cancel;
            progress.Value=0;progress.Visibility=Visibility.Visible;
            try
            {
                var report=new Progress<double>(p=>{progress.Value=p;Feedback.Text=$"Preparing model · {p:F0}%";});
                var model=await Task.Run(()=>create(report,cancel.Token),cancel.Token);
                var settings=AppState.Models;
                try
                {
                    cancel.Token.ThrowIfCancellationRequested();
                    if(settings.Installed.Any(m=>m.Digest==model.Digest))throw new InvalidOperationException("This model is already installed.");
                    await AppState.SaveModels(settings with {Installed=[..settings.Installed,model]});
                }
                catch{await Task.Run(()=>ModelStore.Remove(AppState.Root,model));throw;}
                if(IsVisible)Close();
            }
            finally{operation=null;progress.Visibility=Visibility.Collapsed;}
        }),Button("Cancel",()=>{if(operation!=null)operation.Cancel();else Close();}));Finish();
    }
}
internal sealed class ImportModel:ModelTaskWindow
{
    public ImportModel():base("Import local model")
    {
        var path=Field("Local .bin, .argosmodel or .gguf file");
        var title=Field("Display name");
        var kind=Choose("Runtime",["Whisper","Translation","GGUF"]);
        var license=Field("Model license or terms","Personal import · verify source terms");
        var hash=Field("Expected SHA-256 · optional for local files");
        Bar(Button("Browse…",()=>
        {
            var file=PickFile(this,"Model|*.argosmodel;*.bin;*.gguf");
            if(file=="")return;
            path.Text=file;title.Text=Path.GetFileNameWithoutExtension(file);
            kind.SelectedItem=Path.GetExtension(file).ToLowerInvariant() switch{".argosmodel"=>"Translation",".gguf"=>"GGUF",_=>"Whisper"};
        }));
        Text("Import only a trusted model. The header and any supplied checksum are checked before a local copy is added.");
        Actions("Import",async (report,token)=>
        {
            var input=await Dispatcher.InvokeAsync(()=>(File:path.Text.Trim(),Name:title.Text.Trim(),Kind:(string)kind.SelectedItem,
                License:license.Text.Trim(),Hash:hash.Text.Trim()));
            if(!Apps.Local(input.File) || (File.GetAttributes(input.File)&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)
                throw new IOException("Choose an available file on a local drive.");
            await using var source=new FileStream(input.File,FileMode.Open,FileAccess.Read,FileShare.Read,131072,true);
            return await ModelStore.Import(AppState.Root,input.Name,input.Kind,input.License,source,source.Length,input.Hash,report,token);
        });
    }
}
internal sealed class DownloadModel:ModelTaskWindow
{
    public DownloadModel():base("Download a model")
    {
        var list=Add(new ListBox{Height=174,Style=(Style)FindResource("QuietList"),ItemsSource=ModelStore.Options,DisplayMemberPath=nameof(ModelSource.Name)},"Available models");
        var details=Text("");
        list.SelectionChanged+=(_,_)=>
        {
            if(list.SelectedItem is ModelSource m)
                details.Text=$"{m.Size/1048576d:N1} MiB    ·    {m.Requirements}\n{m.License}\n\n{m.Url}\n\nSHA-256   {m.Sha256}";
        };
        list.SelectedIndex=0;
        if(AppState.Config.Offline)
        {
            Text("Strict offline mode is on. You can import a local model or allow network access in Settings › Privacy.");
            Bar(Button("Close",Close));Finish();return;
        }
        var consent=Toggle("I reviewed the model terms and want to download this file",false);
        Actions("Download and verify",async (report,token)=>
        {
            var item=await Dispatcher.InvokeAsync(()=>consent.IsChecked==true?list.SelectedItem as ModelSource:null);
            if(item==null)throw new InvalidOperationException("Review the model terms before downloading.");
            return await ModelStore.Download(AppState.Root,item,AppState.Config.Offline,report,token);
        });
    }
}
