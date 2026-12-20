using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using Lumen.Core;

namespace Lumen.Windows;

public record ClipOptions(bool Enabled=false,bool Paused=false,string Exclusions="1Password;KeePass;KeePassXC;Bitwarden;LastPass;ProtonPass",int Days=0,int Megabytes=0,bool PreferPlain=false,bool PrimaryCopy=false,bool MoveToTop=false,int SequenceSeconds=5,bool Recognize=false,bool Accurate=false,bool ShowInfo=true,bool SequenceNewLine=false)
{
    public static ClipOptions Load(string root)
    {
        // Restoring an earlier opt-in could restart capture after the user disabled it.
        var saved=Disk.Load<ClipOptions>(Path.Combine(root,"privacy.json"),allowBackup:false);
        return saved is {Exclusions:not null,Days:>=0,Megabytes:>=0,SequenceSeconds:>0}?saved:new();
    }
}
public sealed class ClipboardAccess(string root) : IAsyncDisposable
{
    [DllImport("user32")] static extern bool AddClipboardFormatListener(nint hwnd);
    [DllImport("user32")] static extern bool RemoveClipboardFormatListener(nint hwnd);
    [DllImport("user32")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32")] static extern nint GetClipboardOwner();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint hwnd,out int pid);
    [DllImport("user32")] static extern short GetAsyncKeyState(int vk);
    [DllImport("user32")] static extern void keybd_event(byte key, byte scan, uint flags,nuint extra);
    readonly Lazy<Sta> worker = new(() => new Sta("Protected clipboard"));
    Vault? vault;
    readonly SemaphoreSlim recognizeOne=new(1);
    CancellationTokenSource recognizeStop=new();
    public event Action? RecognitionUnavailable;
    nint listener;
    volatile ClipOptions config=new();
    volatile bool disposed;
    public event Action? Changed;
    public event Action? Failed;
    public Task<T> With<T>(Func<Vault,T> action,CancellationToken token=default) =>
        worker.Value.Run(()=>action(vault ??= new Vault(root)),token);
    // Opening Settings on a new profile must not create an empty clipboard database.
    public async Task<ClipUsage> Usage(CancellationToken token=default)
    {
        if(!await Task.Run(()=>System.IO.File.Exists(System.IO.Path.Combine(root,"clipboard.db")),token))
            return ClipUsage.Empty;
        return await With(v=>v.Usage(),token);
    }
    public void Configure(nint handle,ClipOptions options)
    {
        bool enable=options.Enabled && !options.Paused;
        if(enable && listener==0)
        {
            if(!AddClipboardFormatListener(handle))throw new InvalidOperationException("Clipboard notifications unavailable.");
            listener=handle;
        }
        if(!enable && listener!=0){RemoveClipboardFormatListener(listener);listener=0;}
        config=options;
        if(!enable || !options.Recognize)
        {
            var old=recognizeStop;
            recognizeStop=new();
            try{old.Cancel();}catch{}
        }
    }

    public static bool Allowed(string owner,string[] formats,string excludes)
    {
        if (string.IsNullOrWhiteSpace(owner) || excludes.Split(';',StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x=>string.Equals(Path.GetFileNameWithoutExtension(x),owner,StringComparison.OrdinalIgnoreCase) || string.Equals(x,owner,StringComparison.OrdinalIgnoreCase))) return false;
        string[] denied=["ExcludeClipboardContentFromMonitorProcessing","CanIncludeInClipboardHistory","CanUploadToCloudClipboard",
            "Clipboard Viewer Ignore","application/x-kde-passwordManagerHint","Password","1Password","KeePass","Bitwarden","Lumen.Private"];
        return !formats.Any(f=>denied.Any(flag=>f.Contains(flag,StringComparison.OrdinalIgnoreCase)));
    }
    public static Clip? ReadObject(IDataObject data)
    {
        if(data.GetDataPresent(DataFormats.FileDrop,false) && data.GetData(DataFormats.FileDrop,false) is string[] {Length:>0} files)
            return new("Files",string.Join(Environment.NewLine,files),null,files);
        if(data.GetDataPresent(DataFormats.UnicodeText) && data.GetData(DataFormats.UnicodeText) is string {Length:>0} text)
        {
            string? Format(string name)
            {
                try{return data.GetDataPresent(name,false) && data.GetData(name,false) is string {Length:>0} value?value:null;}
                catch(Exception e) when(e is COMException or InvalidOperationException or NotSupportedException){return null;}
            }
            return Clip.FromText(text) with{Html=Format(DataFormats.Html),Rtf=Format(DataFormats.Rtf)};
        }
        if(data.GetDataPresent("PNG",false) && data.GetData("PNG",false) is MemoryStream {Length:>24 and <=67108864} png)
        {
            var bytes=png.ToArray();
            if(bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))
            {
                var dimensions=Image(bytes,32);
                int w=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16,4));
                int h=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20,4));
                if(dimensions.PixelWidth>0)return new("Image",$"{w} × {h}",bytes);
            }
        }
        return data.GetDataPresent(DataFormats.Bitmap) && data.GetData(DataFormats.Bitmap) is BitmapSource bitmap
            ? FromBitmap(bitmap):null;
    }
    static Clip? FromBitmap(BitmapSource bitmap)
    {
        if((long)bitmap.PixelWidth*bitmap.PixelHeight<=40_000_000)
        {
            using var stream=new MemoryStream();
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));encoder.Save(stream);
            return new("Image",$"{bitmap.PixelWidth} × {bitmap.PixelHeight}",stream.ToArray());
        }
        return null;
    }
    public async void Capture()
    {
        if (disposed || listener==0) return;
        uint sequence=GetClipboardSequenceNumber();
        var options=config;
        try
        {
            long recognize=0;
            bool saved=await worker.Value.Run(()=>
            {
                if (sequence!=GetClipboardSequenceNumber() || options!=config || disposed) return false;
                GetWindowThreadProcessId(GetClipboardOwner(),out int pid);
                if(pid<=0 || pid==Environment.ProcessId) return false;
                using var owner=Process.GetProcessById(pid);
                var name=owner.ProcessName;
                if(!Allowed(name,[],options.Exclusions)) return false;
                Clip? item=null;
                for (int attempt=0;attempt<4;attempt++)
                {
                    try
                    {
                        if (sequence!=GetClipboardSequenceNumber()) return false;
                        var data=Clipboard.GetDataObject();
                        if(data==null || !Allowed(name,data.GetFormats(false),options.Exclusions)) return false;
                        item=ReadObject(data);
                        if(item==null && sequence==GetClipboardSequenceNumber() && Clipboard.ContainsImage() &&
                            Clipboard.GetImage() is BitmapSource bitmap)item=FromBitmap(bitmap);
                        break;
                    }
                    catch (COMException) { Thread.Sleep(25); }
                }
                if(item==null || sequence!=GetClipboardSequenceNumber() || disposed || options!=config) return false;
                vault ??= new Vault(root);
                long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                var id=vault.Put(item,now,name);
                if(options.Recognize && item.Png!=null)recognize=id;
                vault.Retain(options.Days,options.Megabytes*1048576L,now);
                return true;
            });
            if(saved) Changed?.Invoke();
            if(recognize>0 && !disposed && config.Recognize && config.Enabled && !config.Paused)
                _=Recognize(recognize,options.Accurate,recognizeStop.Token);
        }
        catch (ArgumentException) { } // Clipboard owner exited.
        catch (Exception) { if(!disposed) Failed?.Invoke(); }
    }
    async Task Recognize(long id,bool detailed,CancellationToken token)
    {
        try
        {
            await recognizeOne.WaitAsync(token);
            try
            {
                var png=await With(v=>v.Get(id).Png,token);
                if(png==null)return;
                var output=await Task.Run(()=>MediaClient.Run(detailed?"ocr-detailed":"ocr-fast",png,token),token);
                string value=System.Text.Encoding.UTF8.GetString(output);
                if(string.IsNullOrWhiteSpace(value) || disposed || token.IsCancellationRequested)return;
                await With(v=>{
                    v.SaveRecognition(id,value);
                    v.Retain(config.Days,config.Megabytes*1048576L,DateTimeOffset.UtcNow.ToUnixTimeSeconds());return true;
                },token);
                if(!disposed)Changed?.Invoke();
            }
            finally{recognizeOne.Release();}
        }
        catch(OperationCanceledException){}
        catch(InvalidOperationException e) when(disposed || token.IsCancellationRequested || e.Message.Contains("no longer available",StringComparison.OrdinalIgnoreCase)){}
        catch(Exception){if(!disposed)RecognitionUnavailable?.Invoke();}
    }
    public static BitmapImage Image(byte[] png,int width=0)
    {
        using var stream=new MemoryStream(png);
        var image=new BitmapImage();
        image.BeginInit();
        image.CacheOption=BitmapCacheOption.OnLoad;
        if(png.Length>=24 && png[0]==137)
        {
            int w=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16,4));
            int h=System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20,4));
            if(w<=0 || h<=0 || (long)w*h>40_000_000)throw new InvalidDataException("Invalid PNG size.");
            if(width>0 && w>=h && w>width)image.DecodePixelWidth=width;
            else if(width>0 && h>w && h>width)image.DecodePixelHeight=width;
        }
        image.StreamSource=stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
    public Task<string> ReadText() => worker.Value.Run(() => Clipboard.GetText());
    public static DataObject WriteObject(Clip clip,bool plain=false)
    {
        var data=new DataObject();
        if(!plain && clip.Png!=null)
        {
            data.SetImage(Image(clip.Png));
            data.SetData("PNG",new MemoryStream(clip.Png,false),false);
        }
        else if(!plain && clip.Files!=null)data.SetData(DataFormats.FileDrop,clip.Files);
        else
        {
            data.SetText(clip.Text);
            if(!plain && clip.Html!=null)data.SetData(DataFormats.Html,clip.Html,false);
            if(!plain && clip.Rtf!=null)data.SetData(DataFormats.Rtf,clip.Rtf,false);
        }
        data.SetData("ExcludeClipboardContentFromMonitorProcessing",new MemoryStream([1,0,0,0]));
        return data;
    }
    public Task Copy(Clip clip,bool plain=false) => worker.Value.Run(()=>
    {
        var data=WriteObject(clip,plain);
        for(int i=0;;i++)
        {
            try { Clipboard.SetDataObject(data,true); break; }
            catch(COMException) when(i<4) { Thread.Sleep(30); }
        }
        return true;
    });
    public static bool SafeDestination(nint target)
    {
        if (target==0 || Native.GetForegroundWindow()!=target || !Native.IsWindow(target)) return false;
        try
        {
            var focus=AutomationElement.FocusedElement;
            if (focus==null || focus.Current.IsPassword || !focus.Current.IsEnabled) return false;
            GetWindowThreadProcessId(target,out int pid);
            return pid==focus.Current.ProcessId;
        }
        catch (Exception) { return false; }
    }
    public async Task Paste(Clip clip,nint target,int left=0,bool plain=false)
    {
        if (!Native.IsWindow(target)) throw new InvalidOperationException("The destination closed.");
        Native.SetForegroundWindow(target);
        await Task.Delay(55);
        for(int attempt=0;attempt<24 && new[]{16,17,18,91,92}.Any(k=>GetAsyncKeyState(k)<0);attempt++)
            await Task.Delay(15);
        if(!await Task.Run(()=>SafeDestination(target)).WaitAsync(TimeSpan.FromSeconds(2)))
            throw new InvalidOperationException("Can't verify the destination. Use Copy instead.");
        await Copy(clip,plain);
        if (target!=Native.GetForegroundWindow() || new[] {16,17,18,91,92}.Any(k => GetAsyncKeyState(k)<0))
            throw new InvalidOperationException("Focus or modifier keys changed. Copied without pasting.");
        keybd_event(17,0,0,0); keybd_event(86,0,0,0); keybd_event(86,0,2,0); keybd_event(17,0,2,0);
        if (left is >0 and <1024)
        {
            await Task.Delay(80);
            while (left-->0 && Native.GetForegroundWindow()==target) { keybd_event(37,0,1,0); keybd_event(37,0,3,0); }
        }
    }
    public async ValueTask DisposeAsync()
    {
        disposed=true;
        recognizeStop.Cancel();recognizeStop.Dispose();
        if(listener!=0) RemoveClipboardFormatListener(listener);
        if(!worker.IsValueCreated) return;
        await worker.Value.Run(()=> { vault?.Dispose();return true; });
        worker.Value.Dispose();
    }
}
