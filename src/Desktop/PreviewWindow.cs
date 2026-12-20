using System.Text;

namespace Lumen;

public sealed class PreviewWindow : ToolWindow
{
    readonly TextBlock meta;
    readonly Image image;
    readonly TextBox text;
    readonly string path;
    readonly Button next,back;
    int current;
    CancellationTokenSource loading=new();
    public PreviewWindow(string file) : base("Preview",720)
    {
        path=file;
        meta=Text(Path.GetFileName(file));
        image=Add(new Image { MaxHeight=430,Stretch=Stretch.Uniform });
        text=Field("Text and details","",15);
        text.IsReadOnly=true;
        text.Visibility=Visibility.Collapsed;
        back=Make("Previous",()=>Load(Math.Max(0,current-1)));
        next=Make("Next",()=>Load(current+1));
        back.Visibility=next.Visibility=Visibility.Collapsed;
        Bar(back,next,Button("Close",Close));
        Finish();
        Loaded+=async (_,_)=>await Load(0);
        Closed+=(_,_)=>{loading.Cancel();image.Source=null;};
    }
    async Task Load(int page)
    {
        loading.Cancel();loading.Dispose();
        loading=CancellationTokenSource.CreateLinkedTokenSource(Stop.Token);
        var token=loading.Token;
        Feedback.Text="Reading local file…";
        try
        {
            var info=await Task.Run(()=>
            {
                var f=new FileInfo(path);
                return $"{f.Name}   ·   {f.Length:N0} bytes   ·   {f.LastWriteTime:g}";
            },token);
            if(token.IsCancellationRequested)return;
            meta.Text=info;
            string ext=Path.GetExtension(path).ToLowerInvariant();
            if(ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".webp" or ".gif" or ".tif" or ".tiff" or ".pdf")
            {
                int pages=1;
                int decodeWidth=(int)Math.Ceiling(720*VisualTreeHelper.GetDpi(this).DpiScaleX);
                var bitmap=await Task.Run(async ()=>
                {
                    var data=await MediaClient.Read(path,64*1024*1024,token);
                    var png=await MediaClient.Run(ext==".pdf"?"pdf":"image",data,token,page);
                    if(ext==".pdf") { pages=BitConverter.ToInt32(png);png=png[4..]; }
                    return ClipboardAccess.Image(png,decodeWidth);
                },token);
                if(token.IsCancellationRequested)return;
                current=page;
                image.Source=bitmap;
                back.Visibility=next.Visibility=pages>1?Visibility.Visible:Visibility.Collapsed;
                back.IsEnabled=page>0;next.IsEnabled=page<pages-1;
                Feedback.Text=pages>1?$"Page {page+1} of {pages}":"";
            }
            else if(ext is ".txt" or ".log" or ".cs" or ".py" or ".js" or ".ts" or ".json" or ".xml" or ".html" or ".md" or ".css" or ".yaml" or ".yml" or ".csv" or ".ps1" or ".toml" or ".rs" or ".go" or ".cpp" or ".sql" or ".ini")
            {
                var content=await Task.Run(async ()=>
                {
                    var bytes=await MediaClient.Read(path,1024*1024,token);
                    using var reader=new StreamReader(new MemoryStream(bytes),Encoding.UTF8,true);
                    char[] fragment=new char[32768];
                    return new string(fragment,0,reader.ReadBlock(fragment));
                },token);
                if(token.IsCancellationRequested)return;
                text.Text=content;
                text.Visibility=Visibility.Visible;
                Feedback.Text=content.Length==32768?"First 32,768 characters":"";
            }
            else Feedback.Text="Metadata only for this file type.";
        }
        catch(Exception e) { if(!token.IsCancellationRequested)Feedback.Text=e.Message; }
    }
}
