using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumen.Core;

public sealed record ReleaseAsset(string Name, long Bytes, string Sha256);
public sealed record ReleaseInfo(int Schema,string App,string Version,string Architecture,ReleaseAsset[] Files)
{
    const int MaxBytes=64*1024;
    static readonly JsonSerializerOptions Json=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties=false,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
        MaxDepth=5
    };
    public static Version Installed => typeof(Brand).Assembly.GetName().Version!;
    public static string Current => Installed.ToString(3);
    [JsonIgnore] public Version Number=>System.Version.Parse(Version);

    public static ReleaseInfo Parse(ReadOnlySpan<byte> utf8,string architecture)
    {
        if(utf8.Length is 0 or >MaxBytes)throw new InvalidDataException("Choose a Lumen release file under 64 KB.");
        ReleaseInfo? info;
        try { info=JsonSerializer.Deserialize<ReleaseInfo>(utf8,Json); }
        catch(JsonException){throw new InvalidDataException("The release file is malformed.");}
        if(info is not {Schema:1, Files:{Length:2}} || info.App!=Brand.Name)
            throw new InvalidDataException("This is not a supported Lumen release.");
        if(info.Architecture!=architecture || architecture is not ("win-x64" or "win-arm64"))
            throw new InvalidDataException("This release targets a different processor.");
        if(!System.Version.TryParse(info.Version,out var parsed) || parsed.Build<0 || parsed.Revision>=0 ||
            parsed.ToString(3)!=info.Version || parsed.Major>255 || parsed.Minor>255 || parsed.Build>65535)
            throw new InvalidDataException("Invalid release version.");
        string stem=$"{Brand.Name}-{info.Version}-{architecture}";
        var expected=new HashSet<string>(StringComparer.Ordinal){stem+".zip",stem+".msi"};
        foreach(var file in info.Files)
        {
            if(file==null || !expected.Remove(file.Name) || file.Bytes is <1 or >1073741824 ||
                file.Sha256 is not {Length:64} || file.Sha256.Any(c=>!char.IsAsciiHexDigit(c)))
                throw new InvalidDataException("This release has unexpected file information.");
        }
        return info;
    }

    public static async Task<ReleaseInfo> Read(Stream input,string architecture,CancellationToken token)
    {
        var bytes=new byte[MaxBytes+1];
        int count=await input.ReadAtLeastAsync(bytes,bytes.Length,false,token).ConfigureAwait(false);
        return Parse(bytes.AsSpan(0,count),architecture);
    }

    public static Uri CheckAddress(string address)
    {
        if(address.Length>2048 || !Uri.TryCreate(address.Trim(),UriKind.Absolute,out var uri) ||
            uri.Scheme!=Uri.UriSchemeHttps || uri.UserInfo!="" || uri.Fragment!="" ||
            uri.Query!="" || uri.IsLoopback || !uri.IsDefaultPort ||
            uri.HostNameType!=UriHostNameType.Dns || !uri.AbsolutePath.EndsWith("/release.json",StringComparison.Ordinal))
            throw new InvalidDataException("Use a direct HTTPS address ending in /release.json, without a password or query.");
        return uri;
    }
    public static async Task<ReleaseInfo> Fetch(string address,string architecture,bool offline,
        CancellationToken token,HttpMessageHandler? handler=null)
    {
        if(offline)throw new InvalidOperationException("Online checks are disabled in strict offline mode.");
        var uri=CheckAddress(address);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        using var client=new HttpClient(handler??new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false});
        using var response=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,timeout.Token).ConfigureAwait(false);
        if(response.StatusCode!=HttpStatusCode.OK || response.Content.Headers.ContentLength>MaxBytes)
            throw new InvalidDataException("The site did not return a valid release file. Redirects are blocked.");
        await using var stream=await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        return await Read(stream,architecture,timeout.Token).ConfigureAwait(false);
    }

    // Compare bytes only. Checking a digest neither authenticates a publisher nor runs any code.
    public async Task<ReleaseAsset> Verify(string path,CancellationToken token)
    {
        var asset=Files.SingleOrDefault(x=>string.Equals(x.Name,Path.GetFileName(path),StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("Choose the ZIP or installer named in this release.");
        await using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
        if(file.Length!=asset.Bytes)throw new InvalidDataException("File size differs. Do not install this copy.");
        byte[] digest=await SHA256.HashDataAsync(file,token).ConfigureAwait(false);
        if(!CryptographicOperations.FixedTimeEquals(digest,Convert.FromHexString(asset.Sha256)))
            throw new InvalidDataException("Checksum differs. Do not install this copy.");
        return asset;
    }
}
