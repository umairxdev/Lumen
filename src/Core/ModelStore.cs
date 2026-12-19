using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Lumen.Core;

public sealed record LocalModel(string Id,string Name,string Kind,long Size,string Digest,string License,string From="",string To="")
{
    [JsonIgnore] public string Label=>Name+"    ·    "+Kind+(Kind=="Translation"?" "+From+" → "+To:"")+"    ·    "+(Size/1048576d).ToString("N1")+" MiB";
    public void Validate()
    {
        if(!Guid.TryParseExact(Id,"N",out _) || !Manifest.Title(Name) || Size<=0 || !Manifest.Title(License) ||
           Kind is not ("Whisper" or "Translation" or "GGUF") || Digest is not {Length:64} || !Digest.All(char.IsAsciiHexDigit) ||
           Kind=="Translation" && (!Language(From) || !Language(To) || From==To))
               throw new InvalidDataException("Invalid model metadata.");
    }
    public static bool Language(string? code)=>code is {Length:>=2 and <=12} && code.All(c=>char.IsAsciiLetter(c) || c is '-' or '_');
    public string Location(string root)
    {
        Validate();
        return Path.Combine(root,"models",Id);
    }
    public string PathTo(string root)=>Kind=="Translation"?Location(root):Path.Combine(Location(root),Kind=="Whisper"?"model.bin":"model.gguf");
}
public sealed record ModelSource(string Name,string Kind,string Url,string License,long Size,string Sha256,string Requirements);
public sealed record VoiceStyle(string Id,string Name,string Prefix,string Suffix,string Corrections,bool Punctuation)
{
    public static readonly VoiceStyle Original=new("original","As spoken","","","",false);
    public static readonly VoiceStyle Sentence=new("sentence","Sentence","","","",true);
    public string Apply(string input)
    {
        string text=input.Trim();
        if(text.Length==0)return "";
        var replacements=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(string line in Corrections.Split(['\n','\r'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries))
        {
            var pair=line.Split('=',2,StringSplitOptions.TrimEntries);
            if(pair.Length!=2 || pair[0].Length is 0 or >128 || pair[1].Length>256 || replacements.Count>=200)
                throw new FormatException("Enter one correction per line as spoken=preferred.");
            replacements[pair[0]]=pair[1];
        }
        if(replacements.Count!=0)
        {
            var pattern=@"(?<![\p{L}\d])(?:"+string.Join("|",replacements.Keys.OrderByDescending(x=>x.Length).Select(Regex.Escape))+@")(?![\p{L}\d])";
            text=Regex.Replace(text,pattern,m=>replacements.GetValueOrDefault(m.Value,m.Value),RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(800));
        }
        text=text.Trim();
        if(text.Length==0)return "";
        if(Punctuation)
        {
            text=char.ToUpper(text[0])+text[1..];
            if(!char.IsPunctuation(text[^1]))text+=".";
        }
        return Prefix+text+Suffix;
    }
}
public sealed record ModelSettings
{
    public LocalModel[] Installed {get;init;}=[];
    public VoiceStyle[] Styles {get;init;}=[VoiceStyle.Original,VoiceStyle.Sentence];
    public string Whisper {get;init;}="";
    public string Translation {get;init;}="";
    public string Llama {get;init;}="";
    public bool PreciseReplies {get;init;}
}
public static class ModelStore
{
    public static readonly ModelSource[] Options=[
        new("SmolLM2 135M Instruct Q4","GGUF","https://huggingface.co/bartowski/SmolLM2-135M-Instruct-GGUF/resolve/main/SmolLM2-135M-Instruct-Q4_K_M.gguf",
            "Apache-2.0 · Hugging Face / bartowski",105454432,"2e8040ceae7815abe0dcb3540b9995eaa1fa0d2ca9e797d0a635ae4433c68c2d","Small test model · x64 CPU · llama-server.exe"),
        new("Qwen2.5 0.5B Instruct Q4","GGUF","https://huggingface.co/Qwen/Qwen2.5-0.5B-Instruct-GGUF/resolve/main/qwen2.5-0.5b-instruct-q4_k_m.gguf",
            "Apache-2.0 · Qwen",491400032,"74a4da8c9fdbcd15bd1f6d01d621410d31c6fc00986f5eb687824e7b93d7a9db","x64 CPU · llama-server.exe · allow memory beyond file size"),
        new("Qwen2.5 1.5B Instruct Q4","GGUF","https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/resolve/main/qwen2.5-1.5b-instruct-q4_k_m.gguf",
            "Apache-2.0 · Qwen",1117320736,"6a1a2eb6d15622bf3c96857206351ba97e1af16c30d7a74ee38970e434e9407e","x64 CPU · llama-server.exe · allow memory beyond file size"),
        new("Whisper Tiny English Q5","Whisper","https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-tiny.en-q5_1.bin",
            "MIT · OpenAI Whisper",32166155,"c77c5766f1cef09b6b7d47f21b546cbddd4157886b3b5d6d4f709e91e66c7c2b","English only · CPU · whisper-cli.exe"),
        new("Whisper Tiny Multilingual","Whisper","https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-tiny.bin",
            "MIT · OpenAI Whisper",77691713,"be07e048e1e599ad46341c8d2a135645097a538221678b7acdd1b1919c6e1b21","Multilingual · CPU · whisper-cli.exe"),
        new("Argos English to Spanish","Translation","https://argos-net.com/v1/translate-en_es-1_0.argosmodel",
            "Training sources in pack README · check model terms before use",87503191,"d698d0ef87ad70d5d184b7fa6965905bf4368f09a2bb9ffb165a79bac96af0c4","CPU · Python with CTranslate2 and SentencePiece")
    ];
    static readonly string[] TranslationFiles=["sentencepiece.model","metadata.json","README.md","model/model.bin","model/config.json",
        "model/shared_vocabulary.txt","model/shared_vocabulary.json","model/source_vocabulary.txt","model/target_vocabulary.txt",
        "model/source_vocabulary.json","model/target_vocabulary.json"];
    public static async Task<LocalModel> Download(string root,ModelSource item,bool offline,IProgress<double>? progress,CancellationToken token)
    {
        if(offline || !Options.Contains(item))throw new InvalidOperationException("Downloads require network access and a known package.");
        using var client=new HttpClient(new HttpClientHandler{MaxAutomaticRedirections=6}){Timeout=TimeSpan.FromSeconds(60)};
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(token);
        linked.CancelAfter(TimeSpan.FromMinutes(30));
        using var result=await client.GetAsync(item.Url,HttpCompletionOption.ResponseHeadersRead,linked.Token).ConfigureAwait(false);
        result.EnsureSuccessStatusCode();
        if(result.RequestMessage?.RequestUri?.Scheme!="https" || result.Content.Headers.ContentLength is long n && n!=item.Size)
            throw new InvalidDataException("Unexpected model response.");
        await using var stream=await result.Content.ReadAsStreamAsync(linked.Token).ConfigureAwait(false);
        return await Import(root,item.Name,item.Kind,item.License,stream,item.Size,item.Sha256,progress,linked.Token).ConfigureAwait(false);
    }
    public static async Task<LocalModel> Import(string root,string name,string kind,string license,Stream stream,long size,string expected,IProgress<double>? progress,CancellationToken token)
    {
        if(kind is not ("Translation" or "Whisper" or "GGUF") || !Manifest.Title(name) || !Manifest.Title(license) || size<=0 ||
          expected!="" && (expected.Length!=64 || !expected.All(char.IsAsciiHexDigit)))throw new InvalidDataException("Check model name, license and optional SHA-256.");
        if(new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root))!).AvailableFreeSpace<=size)throw new IOException("Insufficient disk space.");
        string id=Guid.NewGuid().ToString("N");
        string parent=Path.Combine(root,"models"),dir=Path.Combine(parent,id);
        Directory.CreateDirectory(dir);
        string file=Path.Combine(dir,kind=="Translation"?"pack.zip":kind=="GGUF"?"model.gguf":"model.bin");
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            long copied=0;
            int percent=-1;
            await using(var dest=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,true))
            {
                byte[] buffer=new byte[131072];
                int n;
                while((n=await stream.ReadAsync(buffer,token).ConfigureAwait(false))>0)
                {
                    copied+=n;
                    if(copied>size)throw new InvalidDataException("Unexpected package size.");
                    hash.AppendData(buffer,0,n);
                    await dest.WriteAsync(buffer.AsMemory(0,n),token).ConfigureAwait(false);
                    int current=(int)(copied*100d/size);
                    if(current!=percent){progress?.Report(current);percent=current;}
                }
                if(copied!=size)throw new InvalidDataException("Incomplete package.");
            }
            var digest=Convert.ToHexString(hash.GetHashAndReset());
            if(expected!="" && !string.Equals(digest,expected,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("The model checksum does not match. No model was installed.");
            token.ThrowIfCancellationRequested();
            string from="",to="";
            if(kind=="Translation")
            {
                (from,to)=await Unpack(dir,file,token).ConfigureAwait(false);
                File.Delete(file);
            }
            else
            {
                using var header=File.OpenRead(file);
                byte[] magic=new byte[4];header.ReadExactly(magic);
                if(!magic.AsSpan().SequenceEqual(kind=="GGUF"?"GGUF"u8:"lmgg"u8))throw new FormatException("Unsupported model file header.");
            }
            var model=new LocalModel(id,name,kind,size,digest,license,from,to);
            model.Validate();
            return model;
        }
        catch{RemoveFolder(dir);throw;}
    }
    static async Task<(string From,string To)> Unpack(string dir,string path,CancellationToken token)
    {
        using var package=ZipFile.OpenRead(path);
        if(package.Entries.Count>4000)throw new InvalidDataException("Unexpected pack size.");
        var meta=package.Entries.SingleOrDefault(x=>x.Name=="metadata.json")??throw new InvalidDataException("Missing Argos metadata.");
        if(meta.Length>65536)throw new InvalidDataException("Invalid translation metadata.");
        string prefix=meta.FullName[..^meta.Name.Length];
        using var reader=meta.Open();
        using var json=await JsonDocument.ParseAsync(reader,cancellationToken:token).ConfigureAwait(false);
        string from=json.RootElement.GetProperty("from_code").GetString()!,to=json.RootElement.GetProperty("to_code").GetString()!;
        if(!LocalModel.Language(from)||!LocalModel.Language(to))throw new InvalidDataException("Unsupported translation language.");
        Directory.CreateDirectory(Path.Combine(dir,"model"));
        long total=0;
        foreach(string logical in TranslationFiles)
        {
            var item=package.GetEntry(prefix+logical);
            if(item==null)continue;
            if(item.Length<0 || item.Length>2_147_483_648L || (total+=item.Length)>3_221_225_472L)throw new InvalidDataException("Translation model unpacking exceeds the limit.");
            await using var source=item.Open();
            await using var dest=new FileStream(Path.Combine(dir,logical),FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true);
            byte[] buffer=new byte[65536];
            long length=0;
            int n;
            while((n=await source.ReadAsync(buffer,token).ConfigureAwait(false))>0)
            {
                if((length+=n)>item.Length)throw new InvalidDataException("Unexpected archive length.");
                await dest.WriteAsync(buffer.AsMemory(0,n),token).ConfigureAwait(false);
            }
            if(length!=item.Length)throw new InvalidDataException("Incomplete archive.");
        }
        if(!File.Exists(Path.Combine(dir,"sentencepiece.model")) || !File.Exists(Path.Combine(dir,"model","model.bin")))
            throw new InvalidDataException("Choose an Argos pack with SentencePiece and a CTranslate2 model.");
        return(from,to);
    }
    public static void Remove(string root,LocalModel model)=>RemoveFolder(model.Location(root));
    static void RemoveFolder(string dir)
    {
        if(!Directory.Exists(dir) || File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint))return;
        string sub=Path.Combine(dir,"model");
        if(Directory.Exists(sub) && File.GetAttributes(sub).HasFlag(FileAttributes.ReparsePoint))throw new IOException("Refusing to traverse a linked folder.");
        foreach(var file in TranslationFiles.Concat(["pack.zip","model.gguf","model.bin"]))if(File.Exists(Path.Combine(dir,file)))File.Delete(Path.Combine(dir,file));
        if(Directory.Exists(sub) && !Directory.EnumerateFileSystemEntries(sub).Any())Directory.Delete(sub);
        if(!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir);
    }
}
