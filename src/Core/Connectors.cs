using System.Text.Json;
using System.Security.Cryptography;

namespace Lumen.Core;

public record PublicRepository(string FullName,string Url,int Stars)
{
    public string Display=>FullName+"    ·    "+Stars.ToString("N0")+" stars";
}
public record GitHubHit(string Display,string Url);
public record PackageOffer(string Id,string Name,string Version,string License,string Url,string Sha256)
{
    public string Label=>Name+"  ·  "+Version+"  ·  "+License;
}
public record ExtensionFeed(int Api,PackageOffer[] Packages);
public static class Connectors
{
    public static Uri GitHubFile(string url)
    {
        if(!Uri.TryCreate(url,UriKind.Absolute,out var uri) || uri.Scheme!="https" || uri.Host!="raw.githubusercontent.com" ||
            uri.UserInfo!="" || !uri.IsDefaultPort || uri.Query!="" || uri.Fragment!="" || uri.Segments.Length<5)
            throw new FormatException("Choose a raw.githubusercontent.com HTTPS file URL.");
        return uri;
    }
    public static async Task<byte[]> Fetch(Uri uri,int bytes,bool offline,CancellationToken token,HttpMessageHandler? mock=null)
    {
        if(offline)throw new InvalidOperationException("Strict offline mode is on.");
        if(uri.Scheme!="https" || uri.UserInfo!="" || !uri.IsDefaultPort || uri.Host is not ("raw.githubusercontent.com" or "api.github.com"))
            throw new InvalidOperationException("Unsupported host.");
        using var http=new HttpClient(mock??new HttpClientHandler{AllowAutoRedirect=false})
            {MaxResponseContentBufferSize=bytes,Timeout=TimeSpan.FromSeconds(25)};
        http.DefaultRequestHeaders.UserAgent.ParseAdd(Brand.Name+"/0.1");
        using var response=await http.GetAsync(uri,token).ConfigureAwait(false);
        if(response.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.TooManyRequests)
            throw new InvalidOperationException("GitHub denied the request or its rate limit was reached. Try again later.");
        response.EnsureSuccessStatusCode();
        var data=await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false);
        if(data.Length>bytes)throw new InvalidDataException("Response too large.");
        return data;
    }
    public static async Task<PackageOffer[]> Offers(string address,bool offline,CancellationToken token,HttpMessageHandler? mock=null)
    {
        var bytes=await Fetch(GitHubFile(address),524288,offline,token,mock).ConfigureAwait(false);
        var feed=JsonSerializer.Deserialize<ExtensionFeed>(bytes,Manifest.Json);
        if(feed?.Api!=1 || feed.Packages is not {Length:<=500} || feed.Packages.Any(x=>x==null || !Manifest.Key(x.Id) ||
            !Manifest.Title(x.Name) || !Manifest.Title(x.License) || !Version.TryParse(x.Version,out _) || x.Sha256 is not {Length:64}
            || !x.Sha256.All(char.IsAsciiHexDigit)))throw new FormatException("Invalid extension catalog.");
        foreach(var package in feed.Packages)GitHubFile(package.Url);
        return feed.Packages;
    }
    public static async Task<AddonPackage> Download(PackageOffer item,bool offline,CancellationToken token,HttpMessageHandler? mock=null)
    {
        var bytes=await Fetch(GitHubFile(item.Url),AddonPackage.MaxBytes,offline,token,mock).ConfigureAwait(false);
        if(!Convert.ToHexString(SHA256.HashData(bytes)).Equals(item.Sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Package checksum mismatch.");
        var package=AddonPackage.Read(bytes);
        if(package.Info.Id!=item.Id || item.Version!=package.Info.Version)throw new InvalidDataException("The downloaded package has an unexpected ID or version.");
        return package;
    }
    public static async Task<GitHubHit[]> Search(string input,string kind,bool offline,CancellationToken token,HttpMessageHandler? mock=null)
    {
        if(kind=="Repositories")return (await Repositories(input,offline,token,mock).ConfigureAwait(false))
            .Select(r=>new GitHubHit(r.Display,r.Url)).ToArray();
        if(kind is not ("Issues" or "Pull requests") || string.IsNullOrWhiteSpace(input) || input.Length>240)
            throw new FormatException("Enter up to 240 characters.");
        bool pr=kind=="Pull requests";
        var query=Uri.EscapeDataString((pr?"is:pr ":"is:issue ")+input);
        var bytes=await Fetch(new Uri("https://api.github.com/search/issues?per_page=25&q="+query),2*1024*1024,offline,token,mock).ConfigureAwait(false);
        using var response=JsonDocument.Parse(bytes);
        List<GitHubHit> hits=[];
        foreach(var item in response.RootElement.GetProperty("items").EnumerateArray().Take(25))
        {
            if(item.TryGetProperty("pull_request",out _)!=pr)continue;
            var url=item.GetProperty("html_url").GetString();
            var title=item.GetProperty("title").GetString();
            if(url==null || !url.StartsWith("https://github.com/",StringComparison.Ordinal) ||
               url["https://github.com/".Length..].Split('/') is not [var owner,var repo,var route,var number] ||
               route!=(pr?"pull":"issues") || number.Length==0 || !number.All(char.IsAsciiDigit) ||
               !new[]{owner,repo}.All(p=>p is not ("" or "." or "..") && p.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) ||
               string.IsNullOrWhiteSpace(title) || title.Any(char.IsControl))continue;
            hits.Add(new($"{owner}/{repo} #{number}   ·   {title}",url));
        }
        return hits.ToArray();
    }
    public static async Task<PublicRepository[]> Repositories(string input,bool offline,CancellationToken token,HttpMessageHandler? mock=null)
    {
        if(string.IsNullOrWhiteSpace(input) || input.Length>240)throw new FormatException("Enter up to 240 characters.");
        var bytes=await Fetch(new Uri("https://api.github.com/search/repositories?per_page=25&q="+Uri.EscapeDataString(input)),2*1024*1024,offline,token,mock).ConfigureAwait(false);
        using var response=JsonDocument.Parse(bytes);
        return response.RootElement.GetProperty("items").EnumerateArray().Take(25)
            .Select(x=>new PublicRepository(x.GetProperty("full_name").GetString()!,x.GetProperty("html_url").GetString()!,x.GetProperty("stargazers_count").GetInt32()))
            .Where(x=>Manifest.Title(x.FullName) && x.FullName.Split('/') is [var org,var repo] && new[]{org,repo}.All(p=>p is not ("" or "." or "..") &&
                p.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) && x.Url=="https://github.com/"+x.FullName).ToArray();
    }
}
