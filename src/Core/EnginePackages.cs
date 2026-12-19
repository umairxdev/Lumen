using System.IO.Compression;
using System.Security.Cryptography;
using System.Runtime.InteropServices;

namespace Lumen.Core;

public sealed record EnginePackage(string Name,string Version,string Exe,string Url,long Size,string Hash);

/// <summary>Optional upstream archives verified against pinned SHA-256 digests. Only a known Windows x64 build can be unpacked.</summary>
public static class EnginePackages
{
    public static readonly EnginePackage Llama=new("llama.cpp","b13418","llama-server.exe",
        "https://github.com/ggml-org/llama.cpp/releases/download/b13418/llama-b13418-bin-win-cpu-x64.zip",
        27602208,"04e64b1c07fb7ef70a332fcb6ed44accbc444ef56600b3b4046cfdbf870d36b9");
    public static readonly EnginePackage Whisper=new("whisper.cpp","b5907","whisper-cli.exe",
        "https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-x64.zip",
        9168428,"ecca07b277d943e9b9f4712856a144b857271a6b333104e511e1988e80db582b");
    static void Check(EnginePackage item)
    {
        if(item!=Llama && item!=Whisper)throw new InvalidDataException("Unknown runtime package.");
        if(RuntimeInformation.OSArchitecture!=Architecture.X64 || !OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("This package requires Windows x64.");
    }
    public static async Task<string> Download(string home,EnginePackage item,bool offline,IProgress<double>? progress,CancellationToken token)
    {
        if(offline)throw new InvalidOperationException("Strict offline mode is on.");
        Check(item);
        using var client=new HttpClient(new HttpClientHandler{MaxAutomaticRedirections=4});
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(token);
        linked.CancelAfter(TimeSpan.FromMinutes(8));
        using var result=await client.GetAsync(item.Url,HttpCompletionOption.ResponseHeadersRead,linked.Token).ConfigureAwait(false);
        result.EnsureSuccessStatusCode();
        if(result.RequestMessage?.RequestUri?.Scheme!="https" || result.Content.Headers.ContentLength is long n && n!=item.Size)
            throw new InvalidDataException("Unexpected runtime response.");
        await using var stream=await result.Content.ReadAsStreamAsync(linked.Token).ConfigureAwait(false);
        return await Import(home,item,stream,progress,linked.Token).ConfigureAwait(false);
    }
    static void RequireDirectory(string directory)
    {
        Directory.CreateDirectory(directory);
        if((File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0)throw new IOException("Runtime folders cannot be links.");
    }
    public static async Task<string> Import(string home,EnginePackage item,Stream input,IProgress<double>? progress,CancellationToken token)
    {
        Check(item);
        using var data=new MemoryStream((int)item.Size);
        byte[] buffer=new byte[131072];
        while(true)
        {
            int n=await input.ReadAsync(buffer,token).ConfigureAwait(false);
            if(n==0)break;
            if(data.Length+n>item.Size)throw new InvalidDataException("Runtime exceeds the expected size.");
            data.Write(buffer,0,n);
            progress?.Report(data.Length*80d/item.Size);
        }
        if(data.Length!=item.Size || !CryptographicOperations.FixedTimeEquals(SHA256.HashData(data.GetBuffer().AsSpan(0,(int)data.Length)),Convert.FromHexString(item.Hash)))
            throw new InvalidDataException("Runtime checksum does not match the selected release.");
        data.Position=0;
        using var archive=new ZipArchive(data,ZipArchiveMode.Read);
        string parent=Path.Combine(Path.GetFullPath(home),"runtimes");
        RequireDirectory(home);RequireDirectory(parent);
        string dir=Path.Combine(parent,Guid.NewGuid().ToString("N"));
        RequireDirectory(dir);
        try
        {
            int done=0;
            foreach(var entry in archive.Entries)
            {
                token.ThrowIfCancellationRequested();
                done++;
                string name=entry.Name;
                if(!(name==item.Exe || name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase) || name.StartsWith("LICENSE",StringComparison.OrdinalIgnoreCase)))continue;
                if(!name.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') || name.StartsWith('.') || entry.Length is <1 or >134217728)
                    throw new InvalidDataException("Unexpected file in runtime archive.");
                await using var source=entry.Open();
                await using var target=new FileStream(Path.Combine(dir,name),FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,true);
                await source.CopyToAsync(target,token).ConfigureAwait(false);
                progress?.Report(80+20d*done/archive.Entries.Count);
            }
            var exe=Path.Combine(dir,item.Exe);
            if(!File.Exists(exe))throw new InvalidDataException("Runtime executable missing.");
            await File.WriteAllTextAsync(Path.Combine(dir,".lumen-runtime"),item.Hash,token).ConfigureAwait(false);
            progress?.Report(100);
            return exe;
        }
        catch
        {
            DeleteFiles(parent,dir);
            throw;
        }
    }
    static void DeleteFiles(string parent,string dir)
    {
        if(!StringComparer.OrdinalIgnoreCase.Equals(Path.GetDirectoryName(Path.GetFullPath(dir)),Path.GetFullPath(parent)) ||
            !Guid.TryParseExact(Path.GetFileName(dir),"N",out _) || File.GetAttributes(parent).HasFlag(FileAttributes.ReparsePoint) ||
            File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException("Unexpected runtime directory.");
        foreach(var file in Directory.EnumerateFiles(dir))
        {
            string name=Path.GetFileName(file);
            if((name==".lumen-runtime" || name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase) || name==Llama.Exe || name==Whisper.Exe ||
                name.StartsWith("LICENSE",StringComparison.OrdinalIgnoreCase)) && !File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint))File.Delete(file);
        }
        if(!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir);
    }
    public static bool Managed(string home,string exe,EnginePackage item)
    {
        if(string.IsNullOrEmpty(exe) || !Path.IsPathFullyQualified(exe))return false;
        string parent=Path.Combine(Path.GetFullPath(home),"runtimes");
        var dir=Path.GetDirectoryName(Path.GetFullPath(exe));
        return dir!=null && Path.GetFileName(exe)==item.Exe && StringComparer.OrdinalIgnoreCase.Equals(Path.GetDirectoryName(dir),parent) &&
            Guid.TryParseExact(Path.GetFileName(dir),"N",out _);
    }
    public static void Remove(string home,string exe,EnginePackage item)
    {
        Check(item);
        if(!Managed(home,exe,item))return;
        string dir=Path.GetDirectoryName(Path.GetFullPath(exe))!;
        if(!Directory.Exists(dir))return;
        var marker=Path.Combine(dir,".lumen-runtime");
        if(!File.Exists(marker) || new FileInfo(marker).Length!=64 || File.ReadAllText(marker)!=item.Hash)return;
        DeleteFiles(Path.Combine(Path.GetFullPath(home),"runtimes"),dir);
    }
}
