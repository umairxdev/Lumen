using Lumen.Core;
using System.Net;
using System.Text;
using System.Security.Cryptography;
using System.Text.Json;

internal static class ReleaseChecks
{
    sealed class Fixture(HttpStatusCode code,byte[] body):HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            ++Calls;
            if(request.Method!=HttpMethod.Get || request.RequestUri?.AbsoluteUri!=Source ||
                request.Headers.Authorization!=null || request.Headers.Contains("Cookie"))throw new InvalidOperationException("Unexpected request");
            return Task.FromResult(new HttpResponseMessage(code){Content=new ByteArrayContent(body)});
        }
    }
    const string Source="https://updates.example.org/lumen/release.json";
    public static async Task Run(Action<bool,string> check)
    {
        const string rid="win-x64";
        string first="Lumen-0.2.0-win-x64.zip",second="Lumen-0.2.0-win-x64.msi";
        byte[] sample=Encoding.UTF8.GetBytes("test fixture");
        var digest=Convert.ToHexString(SHA256.HashData(sample));
        var json=JsonSerializer.SerializeToUtf8Bytes(new {schema=1,app="Lumen",version="0.2.0",architecture=rid,
            files=new[]{new{name=first,bytes=sample.Length,sha256=digest},new{name=second,bytes=sample.Length,sha256=digest}}});
        var release=ReleaseInfo.Parse(json,rid);
        check(release.Number==new Version(0,2,0) && release.Files.Length==2,"release version and package list");
        void Reject(string pattern,string replacement,string label)
        {
            var changed=Encoding.UTF8.GetString(json).Replace(pattern,replacement);
            try{ReleaseInfo.Parse(Encoding.UTF8.GetBytes(changed),rid);check(false,label);}
            catch(InvalidDataException){check(true,label);}
        }
        Reject("win-x64","win-arm64","reject mismatched platform");
        Reject("\"schema\":1","\"schema\":1,\"schema\":1","reject repeated manifest fields");
        Reject(second,first,"reject repeated filenames");
        Reject(first,"../"+first,"reject parent path");
        Reject(digest,digest[..60],"reject short digest");
        Reject("0.2.0","0.2.0.1","reject ambiguous version");
        Reject("\"schema\":1","\"schema\":1,\"command\":\"run\"","reject executable manifest fields");
        try{await ReleaseInfo.Read(new MemoryStream(new byte[65537]),rid,default);check(false,"bounded manifest");}
        catch(InvalidDataException){check(true,"bounded manifest");}
        foreach(var url in new[]{"http://updates.example.org/release.json","https://user:pw@updates.example.org/release.json",
            "https://updates.example.org/file.msi","https://updates.example.org/release.json?account=private","file:///C:/release.json"})
        {
            try {ReleaseInfo.CheckAddress(url);check(false,"remote URL policy");}
            catch(InvalidDataException){check(true,"unsafe update URL declined");}
        }
        using var offline=new Fixture(HttpStatusCode.OK,json);
        try {await ReleaseInfo.Fetch(Source,rid,true,default,offline);check(false,"strict offline");}
        catch(InvalidOperationException){check(offline.Calls==0,"strict offline prevents update requests");}
        using var ok=new Fixture(HttpStatusCode.OK,json);
        var remote=await ReleaseInfo.Fetch(Source,rid,false,default,ok);
        check(ok.Calls==1 && remote.Files.SequenceEqual(release.Files),"one explicit update request");
        using var redirect=new Fixture(HttpStatusCode.Redirect,json);
        try {await ReleaseInfo.Fetch(Source,rid,false,default,redirect);check(false,"redirect");}
        catch(InvalidDataException){check(redirect.Calls==1,"no redirect following");}
        var temp=Directory.CreateTempSubdirectory("LumenRelease-");
        var zip=Path.Combine(temp.FullName,first);
        try
        {
            await File.WriteAllBytesAsync(zip,sample);
            check((await release.Verify(zip,default)).Name==first,"digest of selected package");
            sample[3]^=1;
            await File.WriteAllBytesAsync(zip,sample);
            try{await release.Verify(zip,default);check(false,"tamper");}
            catch(InvalidDataException){check(true,"changed bytes rejected at the same length");}
            await File.WriteAllBytesAsync(zip,sample[..^1]);
            try{await release.Verify(zip,default);check(false,"truncation");}
            catch(InvalidDataException){check(true,"truncated file refused");}
        }
        finally {File.Delete(zip);temp.Delete();}
    }

    public static async Task Files(string directory)
    {
        await using var stream=File.OpenRead(Path.Combine(directory,"release.json"));
        var info=await ReleaseInfo.Read(stream,"win-x64",default);
        if(info.Version!=ReleaseInfo.Current)throw new InvalidDataException("Version does not match this build.");
        foreach(var item in info.Files)
        {
            await info.Verify(Path.Combine(directory,item.Name),default);
            Console.WriteLine("PASS checksum "+item.Name);
        }
    }
}
