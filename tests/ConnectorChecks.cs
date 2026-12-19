using Lumen.Core;
using System.Text;
using System.Text.Json;
using System.Net;

static class ConnectorChecks
{
    internal sealed class Fake(string payload,HttpStatusCode status=HttpStatusCode.OK):HttpMessageHandler
    {
        internal int Calls;
        internal Uri? Uri;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Uri=request.RequestUri;Calls++;
            return Task.FromResult(new HttpResponseMessage(status){Content=new StringContent(payload,Encoding.UTF8,"application/json")});
        }
    }
    public static async Task Run(Action<bool,string> check)
    {
        const string url="https://raw.githubusercontent.com/test/community/main/index.json";
        var mock=new Fake("""{"items":[{"full_name":"example/one","html_url":"https://github.com/example/one","stargazers_count":123},{"full_name":"example/two","html_url":"https://example.org/redirect","stargazers_count":1}]}""");
        var results=await Connectors.Repositories("C# & ok",false,default,mock);
        check(results.Single().Stars==123 && mock.Uri!.Query.Contains("%23%20%26"),"GitHub request encoding and URL check");
        const string tickets="""{"items":[{"title":"Bug","html_url":"https://github.com/org/repo/issues/17"},{"title":"Fix","html_url":"https://github.com/org/repo/pull/18","pull_request":{}},{"title":"Invalid","html_url":"https://github.com/org/repo/issues/17?next=other"}]}""";
        var issues=new Fake(tickets);
        check((await Connectors.Search("repo:org/repo","Issues",false,default,issues)).Single().Display.Contains("#17") &&
            issues.Uri!.Query.Contains("is%3Aissue"),"GitHub issue filtering and URL check");
        check((await Connectors.Search("tools","Pull requests",false,default,new Fake(tickets))).Single().Url.EndsWith("/pull/18"),"GitHub PR filtering");
        var noCall=new Fake("");
        try{await Connectors.Offers(url,true,default,noCall);check(false,"offline catalog");}
        catch(InvalidOperationException){check(noCall.Calls==0,"no GitHub request in offline mode");}
        var offer=new PackageOffer("local","Demo","1.0","MIT",url,new string('0',64));
        check((await Connectors.Offers(url,false,default,new Fake(JsonSerializer.Serialize(new ExtensionFeed(1,[offer]))))).Single()==offer,"catalog format");
        try{await Connectors.Download(offer,false,default,new Fake("invalid"));check(false,"tamper");}
        catch(InvalidDataException){check(true,"catalog integrity failure");}
        try{await Connectors.Repositories("test",false,default,new Fake("",HttpStatusCode.TooManyRequests));check(false,"throttle");}
        catch(InvalidOperationException e){check(e.Message.Contains("rate limit"),"rate limit reported");}
        try{Connectors.GitHubFile("https://raw.githubusercontent.com.example.org/a/b/c/d");check(false,"domain");}
        catch(FormatException){check(true,"catalog host validation");}
    }
}
