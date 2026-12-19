using System.Globalization;
using System.Text;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Lumen.Core;

// Extension protocol v1. None of these records contains executable command lines.
public record Argument(string Name, string Label, string Type="text", string Default="", bool Required=false, string[]? Options=null)
{
    public void Validate()
    {
        if(!Manifest.Key(Name) || !Manifest.Title(Label) || Default is null or {Length:>4096} ||
           Type is not ("text" or "integer" or "flag" or "choice" or "file") ||
           Type=="choice" && (Options is not {Length:>0 and <=64} || Options.Any(x=>!Manifest.Title(x))))
            throw new FormatException("Invalid input definition.");
        if(Default.Length>0) Read(Default);
    }
    public string Read(string? value)
    {
        var text=value??Default;
        if(text is null || text.Length>16384 || text.Contains('\0') || Required && string.IsNullOrWhiteSpace(text))
            throw new FormatException("Check "+Label+".");
        if(text=="")return text;
        return Type switch
        {
            "integer" when long.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out var n)=>n.ToString(CultureInfo.InvariantCulture),
            "flag" when bool.TryParse(text,out var b)=>b?"true":"false",
            "choice" when Options?.Contains(text)==true=>text,
            "file" when Path.IsPathFullyQualified(text) && !text.StartsWith(@"\\")=>text,
            "text"=>text,
            _=>throw new FormatException("Invalid value for "+Label+".")
        };
    }
}
public record AddonCommand(string Id,string Name,string File,string Runtime,Argument[] Inputs,int Timeout=15,
    string Output="text",string Icon="terminal",string[]? Actions=null)
{
    public void Validate()
    {
        string ext=Runtime switch { "powershell"=>".ps1","cmd"=>".cmd","python"=>".py","native"=>".exe",_=>"" };
        if(!Manifest.Key(Id) || !Manifest.Title(Name) || !Manifest.SafeName(File) || ext=="" || !File.EndsWith(ext,StringComparison.OrdinalIgnoreCase) ||
           Timeout is <1 or >300 || Output is not ("text" or "list") || Icon is not ("terminal" or "game" or "text" or "tools") ||
           Actions is { Length:>2 } || Actions?.Any(x=>x is not ("copy" or "paste"))==true)
            throw new FormatException("Unsupported command, interpreter or output format.");
        Manifest.Fields(Inputs);
    }
}
public record Manifest(int Api,string Id,string Name,string Version,string MinimumApp,string[] Permissions,AddonCommand[] Commands,Argument[]? Settings=null)
{
    public static readonly JsonSerializerOptions Json = new() { UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,MaxDepth=16 };
    public static bool Key(string? s)=>s is { Length:>=1 and <=64 } && char.IsAsciiLetter(s[0]) && s.All(x=>char.IsAsciiLetterOrDigit(x) || x is '-' or '_');
    public static bool Title(string? s)=> !string.IsNullOrWhiteSpace(s) && s.Length<=120 && !s.Any(char.IsControl);
    public static bool SafeName(string? s)
    {
        if(s==null || !Title(s) || !Key(Path.GetFileNameWithoutExtension(s)) || s.Count(c=>c=='.')!=1 || !s.All(c=>char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'))return false;
        return !Regex.IsMatch(s,@"^(con|prn|aux|nul|lpt[0-9]|com[0-9])\.",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    }
    public static void Fields(Argument[] inputs)
    {
        if(inputs==null || inputs.Length>16 || inputs.Any(x=>x==null) || inputs.DistinctBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).Count()!=inputs.Length)
            throw new FormatException("Input names must be unique.");
        foreach(var field in inputs)field.Validate();
    }
    public void Validate()
    {
        if(Api!=1 || !Key(Id) || !Title(Name) || !System.Version.TryParse(Version,out _) ||
          !System.Version.TryParse(MinimumApp,out var min) || min>typeof(Manifest).Assembly.GetName().Version)
            throw new FormatException("Unsupported extension format or minimum app version.");
        if(Permissions is not {Length:>0 and <=12} || !Permissions.Contains("unrestricted") ||
            Permissions.Any(x=>x is not ("unrestricted" or "network" or "files" or "clipboard" or "tools")))
            throw new FormatException("Executable packages must declare unrestricted access.");
        if(Commands is not {Length:>0 and <=64} || Commands.Any(c=>c==null) || Commands.DistinctBy(c=>c.Id,StringComparer.OrdinalIgnoreCase).Count()!=Commands.Length)
            throw new FormatException("Provide unique command names.");
        foreach(var command in Commands)command.Validate();
        Fields(Settings??[]);
    }
    public static Dictionary<string,string> Read(Argument[] fields,IReadOnlyDictionary<string,string> values)
    {
        if(values.Keys.Except(fields.Select(x=>x.Name)).Any())throw new FormatException("Unrecognized argument.");
        var result=fields.ToDictionary(x=>x.Name,x=>x.Read(values.GetValueOrDefault(x.Name)));
        if(result.Values.Sum(x=>x.Length)>24576)throw new FormatException("Reduce the combined input size.");
        return result;
    }
}
public record Addon(Manifest Package,string Folder,Dictionary<string,string> Hashes,bool Enabled,Dictionary<string,string> Values,
    string Python="",bool InheritEnvironment=false)
{
    [JsonIgnore] public string Label=>Package.Name+"    "+Package.Version+(Enabled?"":"    ·    Disabled");
    public Dictionary<string,string> CompatibleSettings(Manifest next)
    {
        var keep=new Dictionary<string,string>();
        if(Package.Id!=next.Id)return keep;
        foreach(var field in next.Settings??[])
        {
            if(!Values.TryGetValue(field.Name,out var value) ||
               Package.Settings?.Any(old=>old.Name==field.Name && old.Type==field.Type)!=true)continue;
            try{keep[field.Name]=field.Read(value);}
            catch(FormatException){ /* The new version changed its accepted values. */ }
        }
        return keep;
    }
    public string DirectoryPath(string root)
    {
        if(!Guid.TryParseExact(Folder,"N",out _))throw new InvalidDataException("Invalid installation.");
        return Path.Combine(root,"extensions",Folder);
    }
    public void Validate()
    {
        Package.Validate();
        if(!Guid.TryParseExact(Folder,"N",out _) || Hashes==null || Values==null || Hashes.Count>64 ||
            Hashes.Any(x=>!Manifest.SafeName(x.Key) || x.Value is not {Length:64} || !x.Value.All(char.IsAsciiHexDigit)) ||
            Package.Commands.Any(c=>!Hashes.ContainsKey(c.File)))throw new InvalidDataException("Invalid extension inventory.");
    }
    public void Verify(string root)
    {
        Validate();
        string dir=DirectoryPath(root);
        if(!Directory.Exists(dir) || (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new IOException("Extension is missing.");
        foreach(var file in Directory.EnumerateFileSystemEntries(dir))
        {
            if(!Hashes.ContainsKey(Path.GetFileName(file)) || (File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Unexpected extension file. Reinstall after reviewing the source.");
        }
        foreach(var (name,hash) in Hashes)
        {
            using var stream=File.OpenRead(Path.Combine(dir,name));
            if(stream.Length>AddonPackage.MaxBytes || Convert.ToHexString(SHA256.HashData(stream))!=hash)
                throw new IOException("Extension integrity check failed. Reinstall after reviewing the source.");
        }
    }
    public void RemoveFiles(string root)
    {
        string dir=DirectoryPath(root);
        if(!Directory.Exists(dir) || (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return;
        foreach(var name in Hashes.Keys.Where(Manifest.SafeName))
        {
            var file=Path.Combine(dir,name);
            if(File.Exists(file) && (File.GetAttributes(file)&FileAttributes.ReparsePoint)==0)File.Delete(file);
        }
        if(!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir);
    }
}

public sealed class AddonPackage
{
    public const int MaxBytes=16*1024*1024;
    public Manifest Info {get;}
    public string Digest {get;}
    readonly Dictionary<string,byte[]> files;
    AddonPackage(Manifest info, Dictionary<string,byte[]> files,string digest)
    {
        info.Validate();
        if(!info.Commands.Select(c=>c.File).ToHashSet().SetEquals(files.Keys))throw new FormatException("Only referenced command files can be installed.");
        Info=info;this.files=files;Digest=digest;
    }
    public static AddonPackage Read(byte[] archive)
    {
        if(archive.Length>MaxBytes)throw new InvalidDataException("Extension exceeds 16 MiB.");
        using var zip=new ZipArchive(new MemoryStream(archive,false),ZipArchiveMode.Read);
        if(zip.Entries.Count is <2 or >65)throw new InvalidDataException("Invalid extension contents.");
        Dictionary<string,byte[]> files=new(StringComparer.OrdinalIgnoreCase);
        long remaining=MaxBytes;
        foreach(var e in zip.Entries)
        {
            if(!Manifest.SafeName(e.FullName) || e.Length<=0 || e.Length>remaining || e.FullName=="lumen.json" && e.Length>131072)
                throw new InvalidDataException("Invalid extension path or size.");
            using var stream=e.Open();
            byte[] data=new byte[(int)e.Length];
            stream.ReadExactly(data);
            if(stream.ReadByte()!=-1 || !files.TryAdd(e.FullName,data))throw new InvalidDataException("Duplicate or invalid file.");
            remaining-=data.Length;
        }
        if(!files.Remove("lumen.json",out var json))throw new InvalidDataException("Missing lumen.json.");
        var manifest=JsonSerializer.Deserialize<Manifest>(json,Manifest.Json)??throw new FormatException("Empty manifest.");
        return new(manifest,files,Convert.ToHexString(SHA256.HashData(archive)));
    }
    public static AddonPackage Script(string name,string runtime,Argument[] fields,int timeout,byte[] data,string? id=null)
    {
        if(data.Length is 0 or >MaxBytes)throw new InvalidDataException("Script must be 1 byte to 16 MiB.");
        string file=runtime switch {"powershell"=>"main.ps1","cmd"=>"main.cmd","python"=>"main.py",_=>throw new FormatException("Select an interpreter.")};
        return new(new(1,id??("user"+Guid.NewGuid().ToString("N")),name,"1.0","0.1.0",["unrestricted"],
            [new("run",name,file,runtime,fields,timeout)]),new(){{file,data}},Convert.ToHexString(SHA256.HashData(data)));
    }
    public string Preview(string file)
    {
        if(!files.TryGetValue(file,out var content) || Info.Commands.All(c=>c.File!=file))
            throw new InvalidOperationException("Choose a command in this package.");
        return ReadSource(file,content);
    }
    public static string ReadSource(string file,byte[] content)
    {
        if(Path.GetExtension(file).ToLowerInvariant() is not (".py" or ".ps1" or ".cmd"))
            throw new InvalidOperationException("This program is compiled. Review the original source separately.");
        if(content.Length>256*1024)throw new InvalidOperationException("This script exceeds the 256 KB preview limit. Review it before installing.");
        try
        {
            string source=new UTF8Encoding(false,true).GetString(content).TrimStart('\uFEFF');
            if(source.Any(c=>char.IsControl(c) && c is not ('\t' or '\r' or '\n') || c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069'))
                throw new InvalidOperationException("Unusual text controls can disguise code. Inspect the original file before installing.");
            return source;
        }
        catch(DecoderFallbackException){throw new InvalidOperationException("This file is not UTF-8. Review it in your preferred editor.");}
    }
    public Addon Install(string root,bool trusted,string python="",bool inherit=false)
    {
        if(!trusted)throw new InvalidOperationException("Explicit trust required.");
        var addon=new Addon(Info,Guid.NewGuid().ToString("N"),files.ToDictionary(x=>x.Key,x=>Convert.ToHexString(SHA256.HashData(x.Value))),true,new(),python,inherit);
        string dir=addon.DirectoryPath(root);
        Directory.CreateDirectory(dir);
        try
        {
            foreach(var (name,data) in files)
            {
                using var output=new FileStream(Path.Combine(dir,name),FileMode.CreateNew,FileAccess.Write,FileShare.None);
                output.Write(data);
            }
            addon.Verify(root);
            return addon;
        }
        catch {addon.RemoveFiles(root);throw;}
    }
}
