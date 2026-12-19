using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Lumen.Core;

namespace Lumen.Windows;

/// <summary>On-demand exchange through user-managed local folders. One encrypted file per device.</summary>
public sealed record FolderExchange(string Folder,string StateName,ExchangePlan Plan,byte[] Envelope,Dictionary<string,string> Files)
{
    const string Prefix="Lumen-";
    const string Suffix=".lumensync";
    public string Destination=>Path.Combine(Folder,Prefix+Plan.Result.Source+Suffix);

    static string[] Paths(string folder)
    {
        var paths=Directory.EnumerateFiles(folder,Prefix+"*"+Suffix,SearchOption.TopDirectoryOnly).Take(65).ToArray();
        if(paths.Length>64)throw new InvalidDataException("Too many snapshot files. Review the sync folder.");
        return paths;
    }
    static string Hash(ReadOnlySpan<byte> data)=>Convert.ToHexString(SHA256.HashData(data));
    static byte[] ReadFile(string path)
    {
        var file=new FileInfo(path);
        if((file.Attributes&FileAttributes.Offline)!=0 || file.LinkTarget!=null)throw new IOException("Choose a local snapshot without links or online-only placeholders.");
        return Archive.Read(path);
    }

    public static ExchangeDocument FreshState()
    {
        // Defaults have a common ancestor. A new installation must not compete with a deliberate change on another PC.
        const string genesis="00000000000000000000000000000001";
        var defaults=new ProfileData(new(),[],[],[],new(),new(),new()).Export().Items;
        var entries=defaults.Select(x=>x with{Clock=new(){{genesis,1}}}).ToArray();
        return new(1,"sync",Guid.NewGuid().ToString("N"),entries);
    }

    public static FolderExchange Prepare(string root,ExchangeDocument current,string folder,string password,CancellationToken token)
    {
        if(string.IsNullOrWhiteSpace(password) || password.Length is <12 or >1024)throw new ArgumentException("Use a passphrase of 12 to 1,024 characters.");
        if(!Apps.Local(folder) || !Directory.Exists(folder))throw new IOException("Choose an available local sync folder.");
        var path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        string top=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if(path.Equals(top,StringComparison.OrdinalIgnoreCase) || path.StartsWith(top+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Choose a folder outside the live Lumen profile.");
        string name="sync-"+Hash(Encoding.UTF8.GetBytes(path.ToUpperInvariant()))+".dat";
        string state=Path.Combine(root,name);
        var previous=File.Exists(state)?ExchangeDocument.Parse(ProfileFiles.ReadProtected(state)):
            FreshState();
        ProfileData.Validate(previous);
        var files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        List<ExchangeDocument> peers=[];
        long bytes=0;
        foreach(var source in Paths(path))
        {
            token.ThrowIfCancellationRequested();
            var data=ReadFile(source);
            bytes+=data.Length;
            if(bytes>134217728)throw new InvalidDataException("This folder contains more than 128 MiB of snapshots.");
            files[source]=Hash(data);
            var remote=ExchangeDocument.Decode(data,password);
            if(remote.Purpose!="sync")throw new InvalidDataException("Expected encrypted sync files.");
            ProfileData.Validate(remote);
            peers.Add(remote);
        }
        token.ThrowIfCancellationRequested();
        var local=Sync.Observe(current,previous);
        var plan=Sync.Merge(local,peers,ProfileData.Copy);
        ProfileData.Validate(plan.Result);
        var encoded=plan.Result.Encode(password);
        token.ThrowIfCancellationRequested();
        return new(path,name,plan,encoded,files);
    }

    public void Check()
    {
        var paths=Paths(Folder);
        if(paths.Length!=Files.Count || paths.Any(s=>!Files.TryGetValue(s,out var digest) || Hash(ReadFile(s))!=digest))
            throw new IOException("Another device updated this folder. Preview the changes again.");
    }
    public void Publish()
    {
        Check();
        Archive.AtomicWrite(Destination,Envelope);
    }
}
