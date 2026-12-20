using Lumen.Core;
using System.Globalization;

static class UtilityChecks
{
    public static async Task Run(Action<bool,string> check)
    {
        string? MathResult(string q) => Calculator.Evaluate(q,culture:CultureInfo.InvariantCulture)?.Target;
        check(MathResult("250 * 18%")=="45" && MathResult("18% of 250")=="45","percentages");
        check(MathResult("sqrt(36) + (2^3^2)")== "518" && MathResult("-2^2")=="-4","precedence");
        check(MathResult("10 km to miles")?.StartsWith("6.213") == true,"length");
        check(MathResult("32 f to c")=="0" && MathResult("0 c to f")=="32","temperature");
        check(MathResult("1 kg to g")=="1000" && MathResult("1 KiB to bytes")=="1024" && MathResult("36 km/h in m/s")=="10","mass storage and speed");
        check(MathResult("2024-02-28 + 1 day")=="2024-02-29","calendar math");
        check(MathResult("10:00 utc to karachi")?.EndsWith("15:00")==true,"time zone");
        check(Calculator.Evaluate("1,5+1",culture:CultureInfo.GetCultureInfo("de-DE"))?.Target=="2,5","locale");
        check(new[] { "1/0","1)","shell(7)","sqrt(-1)","5 km in kg",new string('(',70)+"2"+new string(')',70), "10 aaa to xyz", "vs-code", "my-app" }.All(q=>MathResult(q)==null),"invalid input rejected");
        var rates=Rates.Read("2020-01-01\nXXX,1\nYYY,2");
        check(Calculator.Evaluate("3 xxx to yyy",rates) is { Target: "6" } r && r.Subtitle.Contains("stale"),"synthetic stale rate");
        check(Rates.Read("<Data><Day time='2020-01-01'><Rate currency='TST' rate='1.2'/></Day></Data>").Values.Count==2,"rate XML");
        try { await Rates.Refresh(true,default); check(false,"offline"); }
        catch(InvalidOperationException) { check(true,"offline refresh blocked"); }
        var link = new Link("t","Search","s","https://example.org/?q={query}");
        check(link.Build("s test & %",false)?.Target=="https://example.org/?q=test%20%26%20%25" && link.Build("s test",true)==null,"encoded explicit web link");
        check(!(link with { Template = "javascript:alert(1)" }).Valid(),"unsafe link refused");
        check(Utilities.Results("emoji coffee",[],new(),default).First().Item.Target=="☕","emoji keyword");
    }
}
