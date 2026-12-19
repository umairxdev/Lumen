using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Lumen.Core;

namespace Lumen.Windows;

public sealed record ImportResult(ProfileData Data,string? Backup,string? DeliveryWarning);
public sealed record TransferJournal(string Transaction,Dictionary<string,byte[]?> Original);

public static class ProfileFiles
{
    const string Journal="pending-import.dat";
    const string Last="sync-folder.dat";
    public static string BackupFolder(string root)=>Path.Combine(root,"recovery");
    public static byte[] Protect(byte[] bytes)=>ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser);
    public static byte[] ReadProtected(string path)=>ProtectedData.Unprotect(Archive.Read(path,160*1024*1024),null,DataProtectionScope.CurrentUser);
    public static string LastFolder(string root)
    {
        var path=Path.Combine(root,Last);
        return File.Exists(path)?Encoding.UTF8.GetString(ReadProtected(path)):"";
    }
    static bool Allowed(string key)=>key is "settings.json" or "models.json" or "layouts.json" or "assistant.json" or
        "commands.json" or "snippets.dat" or Last || key.Length==73 && key.StartsWith("sync-",StringComparison.Ordinal) &&
        key.EndsWith(".dat",StringComparison.Ordinal) && key[5..^4].All(char.IsAsciiHexDigit);

    public static bool RecoverIfNeeded(string root)
    {
        var path=Path.Combine(root,Journal);
        if(!File.Exists(path))return false;
        var record=JsonSerializer.Deserialize<TransferJournal>(ReadProtected(path),Archive.Format);
        if(record==null || !ExchangeDocument.Device(record.Transaction) || record.Original.Keys.Any(k=>!Allowed(k)))
            throw new InvalidDataException("Invalid recovery journal. Keep the profile folder for manual recovery.");
        if(!new Notebook(root).Committed(record.Transaction))
        {
            foreach(var pair in record.Original)
            {
                string file=Path.Combine(root,pair.Key);
                if(pair.Value!=null)Archive.AtomicWrite(file,pair.Value);
                else File.Delete(file);
            }
        }
        File.Delete(path);
        return true;
    }

    static string LocalArchive(string root,string name,ExchangeDocument doc)
    {
        string path=Path.Combine(BackupFolder(root),name+".lumenlocal");
        Archive.AtomicWrite(path,Protect(doc.Serialize()));
        return path;
    }
    public static ExchangeDocument Restore(string path)
    {
        var doc=ExchangeDocument.Parse(ReadProtected(path));
        ProfileData.Validate(doc);
        if(doc.Purpose!="backup")throw new FormatException("Invalid local recovery data.");
        return doc;
    }

    public static ImportResult Commit(string root,Notebook notebook,ProfileData before,ExchangePlan plan,FolderExchange? folder=null,
        Action<string>? onStored=null)
    {
        var pending=Path.Combine(root,Journal);
        if(File.Exists(pending))throw new InvalidOperationException("Restart Lumen to finish recovering the previous import.");
        if(folder!=null && folder.Plan!=plan)throw new InvalidOperationException("This preview is out of date.");
        ProfileData.Validate(plan.Result);
        var original=before.Export();
        var verified=Sync.Diff(original,plan.Result,plan.Conflicts);
        var next=before.Apply(verified);
        var kinds=verified.Changes.Select(x=>x.Item.Kind).ToHashSet();
        var output=new Dictionary<string,byte[]>();
        void Write<T>(string name,T value)=>output.Add(name,JsonSerializer.SerializeToUtf8Bytes(value));
        if(kinds.Overlaps(["theme","settings","alias","link"]))Write("settings.json",next.Config);
        if(kinds.Contains("layout"))Write("layouts.json",next.Layouts);
        if(kinds.Contains("voice"))Write("models.json",next.Models);
        if(kinds.Contains("snippet"))output["snippets.dat"]=Protect(JsonSerializer.SerializeToUtf8Bytes(next.Snippets));
        if(kinds.Overlaps(["skill","prompt"]))Write("assistant.json",next.Assistant);
        if(kinds.Contains("workflow"))Write("commands.json",next.Commands);
        if(folder!=null)
        {
            folder.Check();
            output.Add(folder.StateName,Protect(folder.Plan.Result.Serialize()));
            output.Add(Last,Protect(Encoding.UTF8.GetBytes(folder.Folder)));
        }
        if(output.Keys.Any(key=>!Allowed(key)))throw new InvalidDataException("Unknown profile file.");
        string transaction=Guid.NewGuid().ToString("N");
        string key=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+transaction;
        string? backup=kinds.Count==0?null:LocalArchive(root,key+"-before",original);
        var conflicts=plan.Conflicts.Where(x=>x.Value.HasValue).DistinctBy(x=>x.Key).ToArray();
        if(conflicts.Length!=0)LocalArchive(root,key+"-conflicts",new(1,"backup","",conflicts));

        var originals=new Dictionary<string,byte[]?>();
        foreach(var file in output.Keys)
        {
            var path=Path.Combine(root,file);
            originals.Add(file,File.Exists(path)?Archive.Read(path,Archive.MaxBytes+65536):null);
        }
        var state=JsonSerializer.SerializeToUtf8Bytes(new TransferJournal(transaction,originals),Archive.Format);
        if(state.Length>150*1024*1024)throw new IOException("Not enough room in the recovery journal. Import a smaller selection.");
        Archive.AtomicWrite(pending,Protect(state));
        try
        {
            notebook.Transfer(transaction,before.Notes,next.Notes,()=>{
                foreach(var pair in output)
                {
                    Archive.AtomicWrite(Path.Combine(root,pair.Key),pair.Value);
                    onStored?.Invoke(pair.Key);
                }
            });
        }
        catch
        {
            RecoverIfNeeded(root);
            throw;
        }
        string? warning=null;
        try{File.Delete(pending);}
        catch(IOException){warning="Changes saved. Restart to finish cleaning the local recovery journal.";}
        catch(UnauthorizedAccessException){warning="Changes saved. Check write access to your profile.";}
        if(folder!=null)
        {
            try{folder.Publish();}
            catch(Exception){warning="Local changes saved. The folder could not be updated. Review sync again to publish this device’s changes.";}
        }
        return new(next,backup,warning);
    }
}
