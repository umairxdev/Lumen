using System.Diagnostics;
using System.IO;
using System.Text;

namespace Lumen.Windows;

public static class MediaClient
{
    public static string Executable
    {
        get
        {
            var portable=Path.Combine(AppContext.BaseDirectory,"Lumen.Media.exe");
            return File.Exists(portable)?portable:Path.Combine(AppContext.BaseDirectory,"Media","Lumen.Media.exe");
        }
    }
    public static async Task<byte[]> Run(string mode,byte[] bytes,CancellationToken token,int page=0,string? executable=null)
    {
        if(bytes.Length>64*1024*1024) throw new InvalidDataException("Media exceeds the 64 MB safety bound.");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(12));
        var cancel=deadline.Token;
        var info=new ProcessStartInfo(executable??Executable)
        {
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true
        };
        info.ArgumentList.Add(mode);
        info.ArgumentList.Add(page.ToString());
        using var worker=Process.Start(info) ?? throw new InvalidOperationException("Media worker unavailable.");
        void KillWorker()
        {
            try { if(!worker.HasExited)worker.Kill(true); }
            catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception or ObjectDisposedException or AggregateException){ }
        }
        using var stop=cancel.Register(KillWorker);
        try
        {
            using var output=new MemoryStream();
            var read=Task.Run(async ()=>
            {
                byte[] buf=new byte[32768];
                while(true)
                {
                    int n=await worker.StandardOutput.BaseStream.ReadAsync(buf,cancel).ConfigureAwait(false);
                    if(n==0)break;
                    if(output.Length+n>64*1024*1024){KillWorker();throw new InvalidDataException("Media output exceeded the 64 MB safety bound.");}
                    output.Write(buf,0,n);
                }
            },cancel);
            try
            {
                await worker.StandardInput.BaseStream.WriteAsync(bytes,cancel);
                worker.StandardInput.Close();
            }
            catch(IOException){ }
            await worker.WaitForExitAsync(cancel);
            await read;
            if(worker.ExitCode!=0)
                throw new InvalidDataException(mode.StartsWith("spotify-") ? worker.ExitCode==9 ? "Play a track in the Spotify desktop app first.":"Spotify or Windows declined that operation." : worker.ExitCode==7 ? "Install a Windows OCR language pack first.":"Unable to decode this file.");
            return output.ToArray();
        }
        catch(Exception) when(cancel.IsCancellationRequested)
        {
            KillWorker();
            token.ThrowIfCancellationRequested();
            throw new TimeoutException("Media processing timed out.");
        }
        finally { KillWorker(); }
    }
    public static async Task<byte[]> Read(string path,int maxBytes,CancellationToken token)
    {
        if(!Apps.Local(path))throw new InvalidOperationException("Preview needs a local, available file.");
        for(string? dir=Path.GetDirectoryName(Path.GetFullPath(path));dir!=null;dir=Path.GetDirectoryName(dir))
            if(Directory.Exists(dir) && (File.GetAttributes(dir)&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)
                throw new InvalidOperationException("Preview needs a local, available file.");
        if((File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)
            throw new InvalidOperationException("Preview needs a local, available file.");
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,32768,true);
        if(stream.Length>maxBytes)throw new InvalidDataException("Preview skipped because the file is too large.");
        var data=new byte[stream.Length];
        await stream.ReadExactlyAsync(data,token);
        return data;
    }
}
