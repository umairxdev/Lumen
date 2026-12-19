using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumen.Core;

/// <summary>Bounded, versioned interchange. No runtime type names or executable payloads.</summary>
public static class Archive
{
    public const int MaxBytes=64*1024*1024;
    public static readonly JsonSerializerOptions Format=new()
    {
        MaxDepth=24,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,AllowDuplicateProperties=false,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,IgnoreReadOnlyProperties=true
    };
    static ReadOnlySpan<byte> Header=>"LUMEN-A1"u8;
    const int Salt=16, Nonce=12, Tag=16, Cost=600000;
    // File layout: header, random salt, nonce, tag and ciphertext. Schema v1 fixes the KDF parameters.
    public static bool Encrypted(ReadOnlySpan<byte> data)=>data.StartsWith(Header);
    public static byte[] Seal(ReadOnlySpan<byte> clear,string password)
    {
        if(clear.Length>MaxBytes || password.Length is <12 or >1024 || string.IsNullOrWhiteSpace(password))
            throw new ArgumentException("Use a passphrase of 12 to 1,024 characters and a snapshot up to 64 MiB.");
        int start=Header.Length+Salt+Nonce;
        byte[] file=new byte[start+Tag+clear.Length];
        Header.CopyTo(file);
        var salt=file.AsSpan(Header.Length,Salt);
        var nonce=file.AsSpan(Header.Length+Salt,Nonce);
        RandomNumberGenerator.Fill(salt);
        RandomNumberGenerator.Fill(nonce);
        Span<byte> key=stackalloc byte[32];
        try
        {
            Rfc2898DeriveBytes.Pbkdf2(password,salt,key,Cost,HashAlgorithmName.SHA256);
            using var cipher=new AesGcm(key,Tag);
            cipher.Encrypt(nonce,clear,file.AsSpan(start+Tag),file.AsSpan(start,Tag),file.AsSpan(0,start));
            return file;
        }
        finally{CryptographicOperations.ZeroMemory(key);}
    }
    public static byte[] Open(ReadOnlySpan<byte> file,string password)
    {
        int start=Header.Length+Salt+Nonce;
        if(!Encrypted(file) || file.Length<=start+Tag || file.Length-start-Tag>MaxBytes || password.Length is <12 or >1024)
            throw new InvalidDataException("Check the passphrase and archive format.");
        Span<byte> key=stackalloc byte[32];
        try
        {
            Rfc2898DeriveBytes.Pbkdf2(password,file.Slice(Header.Length,Salt),key,Cost,HashAlgorithmName.SHA256);
            using var cipher=new AesGcm(key,Tag);
            var data=new byte[file.Length-start-Tag];
            cipher.Decrypt(file.Slice(Header.Length+Salt,Nonce),file[(start+Tag)..],file.Slice(start,Tag),data,file[..start]);
            return data;
        }
        catch(CryptographicException){throw new InvalidDataException("Wrong passphrase or changed archive. Nothing was imported.");}
        finally{CryptographicOperations.ZeroMemory(key);}
    }
    public static byte[] Read(string path,int limit=MaxBytes+128)
    {
        using var file=File.OpenRead(path);
        if(file.Length is <1 || file.Length>limit)throw new InvalidDataException("File is empty or too large.");
        byte[] bytes=new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }
    public static void AtomicWrite(string path,ReadOnlySpan<byte> bytes)
    {
        string destination=Path.GetFullPath(path);
        string folder=Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(folder);
        string temp=Path.Combine(folder,".lumen-"+Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                output.Write(bytes);
                output.Flush(true);
            }
            File.Move(temp,destination,true);
        }
        finally{File.Delete(temp);}
    }
}

public sealed record ExchangeItem(string Kind,string Id,JsonElement? Value,Dictionary<string,long>? Clock=null)
{
    [JsonIgnore] public string Key=>Kind+"/"+Id;
    [JsonIgnore] public string Digest=>Value.HasValue?Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(Value.Value,Archive.Format))):"-";
    public T Get<T>() where T:class=>Value?.Deserialize<T>(Archive.Format)??throw new FormatException("Missing item data.");
    public static ExchangeItem From<T>(string kind,string id,T value) where T:class=>new(kind,id,JsonSerializer.SerializeToElement(value,Archive.Format));
}

public sealed record ExchangeDocument(int Version,string Purpose,string Source,ExchangeItem[] Items)
{
    public static bool Device(string? value)=>Guid.TryParseExact(value,"N",out var id) && id!=Guid.Empty && id.ToString("N")==value;
    public void Validate()
    {
        if(Version!=1 || Purpose is not ("backup" or "pack" or "sync") || (Purpose=="sync"?!Device(Source):Source!="") ||
            Items is not {Length:<=100000} || Items.Any(i=>i==null) || Items.DistinctBy(x=>x.Key).Count()!=Items.Length)
            throw new InvalidDataException("Invalid, duplicate or unsupported archive entries.");
        foreach(var item in Items)
        {
            if(!Manifest.Key(item.Kind) || string.IsNullOrWhiteSpace(item.Id) || item.Id.Length>1024 || item.Id.Any(char.IsControl) ||
                item.Value is JsonElement e && e.ValueKind!=JsonValueKind.Object)throw new FormatException("Invalid item.");
            if(Purpose=="sync")
            {
                if(item.Clock is not {Count:>=1 and <=256} || item.Clock.Any(kv=>!Device(kv.Key) || kv.Value is <=0 or >=long.MaxValue))
                    throw new FormatException("Invalid synchronization metadata.");
            }
            else if(item.Clock!=null || item.Value==null)throw new FormatException("Unexpected deletion or clock.");
        }
    }
    public byte[] Encode(string? password)
    {
        Validate();
        if(password==null && Purpose!="pack")throw new InvalidOperationException("Personal snapshots require encryption.");
        var data=Serialize();
        if(password==null)return data;
        try{return Archive.Seal(data,password);}
        finally{CryptographicOperations.ZeroMemory(data);}
    }
    public byte[] Serialize()
    {
        var data=JsonSerializer.SerializeToUtf8Bytes(this,Archive.Format);
        if(data.Length>Archive.MaxBytes)throw new InvalidDataException("Select less content. The snapshot limit is 64 MiB.");
        return data;
    }
    public static ExchangeDocument Parse(ReadOnlySpan<byte> data)
    {
        if(data.Length>Archive.MaxBytes)throw new InvalidDataException("Snapshot too large.");
        var result=JsonSerializer.Deserialize<ExchangeDocument>(data,Archive.Format)??throw new InvalidDataException("Empty document.");
        result.Validate();
        return result;
    }
    public static ExchangeDocument Decode(byte[] bytes,string? password)
    {
        bool encrypted=Archive.Encrypted(bytes);
        if(encrypted)
        {
            var clear=Archive.Open(bytes,password??"");
            try{return Parse(clear);}
            finally{CryptographicOperations.ZeroMemory(clear);}
        }
        var pack=Parse(bytes);
        if(pack.Purpose!="pack")throw new InvalidDataException("Expected an encrypted profile.");
        return pack;
    }
}
