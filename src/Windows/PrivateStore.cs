using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Lumen.Core;

namespace Lumen.Windows;

public static class Credentials
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Credential
    {
        public uint Flags,Type;
        public string TargetName;
        public string? Comment;
        public long LastWritten;
        public uint Size;
        public nint Blob;
        public uint Persist,Attributes;
        public nint AttributeList;
        public string? Alias,User;
    }
    [DllImport("advapi32", CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CredRead(string target,int type,int flags,out nint result);
    [DllImport("advapi32", CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CredWrite(ref Credential value,int flags);
    [DllImport("advapi32", CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CredDelete(string target,int type,int flags);
    [DllImport("advapi32")] static extern void CredFree(nint data);
    static string Name(Uri uri)
    {
        if(uri.Scheme!="https" || uri.UserInfo!="" || uri.Query!="" || uri.Fragment!="")throw new InvalidOperationException("Invalid hosted model address.");
        return Brand.Name+"/model/"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(uri.AbsoluteUri)));
    }
    public static void Set(Uri endpoint,string value)
    {
        var name=Name(endpoint);
        if(value.Length==0)
        {
            if(!CredDelete(name,1,0) && Marshal.GetLastWin32Error()!=1168)throw new InvalidOperationException("Credential removal failed.");
            return;
        }
        if(value.Length>1200 || value.Any(char.IsControl))throw new FormatException("Check the provider key.");
        var blob=Marshal.StringToCoTaskMemUni(value);
        try
        {
            var credential=new Credential{Type=1,TargetName=name,Blob=blob,Size=(uint)value.Length*2,Persist=2,User=Brand.Name};
            if(!CredWrite(ref credential,0))throw new InvalidOperationException("Could not save the provider key in Windows Credential Manager.");
        }
        finally {Marshal.ZeroFreeCoTaskMemUnicode(blob);}
    }
    public static string? Get(Uri endpoint)
    {
        if(!CredRead(Name(endpoint),1,0,out var ptr))
        {
            if(Marshal.GetLastWin32Error()==1168)return null;
            throw new InvalidOperationException("Windows Credential Manager is unavailable.");
        }
        try
        {
            var value=Marshal.PtrToStructure<Credential>(ptr);
            if(value.Size==0)return "";
            if(value.Blob==0 || (value.Size&1)!=0 || value.Size>4096)return null;
            return Marshal.PtrToStringUni(value.Blob,(int)value.Size/2);
        }
        finally {CredFree(ptr);}
    }
}

public static class PrivateStore
{
    public static T? Read<T>(string path) where T:class
    {
        if(!File.Exists(path))return null;
        byte[] clear=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
        try{return JsonSerializer.Deserialize<T>(clear)??throw new InvalidDataException("Empty private record.");}
        finally {CryptographicOperations.ZeroMemory(clear);}
    }
    public static void Write<T>(string path,T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        byte[] clear=JsonSerializer.SerializeToUtf8Bytes(value);
        try
        {
            var protectedData=ProtectedData.Protect(clear,null,DataProtectionScope.CurrentUser);
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(protectedData);f.Flush(true);}
            File.Move(temp,path,true);
        }
        finally{CryptographicOperations.ZeroMemory(clear);File.Delete(temp);}
    }
}
public sealed class Conversations(string root)
{
    string Folder=>Path.Combine(root,"chats");
    string MemoryPath=>Path.Combine(root,"profile.dat");
    string ChatPath(string id)=>Guid.TryParseExact(id,"N",out _)?Path.Combine(Folder,id+".dat"):throw new FormatException("Invalid chat identifier.");
    public MemoryProfile Memory()=>PrivateStore.Read<MemoryProfile>(MemoryPath)??new();
    public void Remember(MemoryProfile? memory)
    {
        if(memory==null)File.Delete(MemoryPath);
        else PrivateStore.Write(MemoryPath,memory);
    }
    public void Save(Conversation conversation,bool temporary)
    {
        if(!temporary)PrivateStore.Write(ChatPath(conversation.Id),conversation);
    }
    public void Remove(string id)=>File.Delete(ChatPath(id));
    public Conversation Open(string id)=>PrivateStore.Read<Conversation>(ChatPath(id))??throw new InvalidOperationException("Chat missing.");
    public (List<Conversation> Rows,int Failed) List(CancellationToken token)
    {
        var rows=new List<Conversation>();
        int unreadable=0;
        if(!Directory.Exists(Folder))return (rows,0);
        foreach(string file in Directory.EnumerateFiles(Folder,"*.dat"))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var record=Open(Path.GetFileNameWithoutExtension(file));
                if(record.Id!=Path.GetFileNameWithoutExtension(file))throw new InvalidDataException();
                rows.Add(record with{Messages=[]});
            }
            catch(Exception){unreadable++;}
        }
        return (rows.OrderByDescending(x=>x.Modified).ToList(),unreadable);
    }
}
