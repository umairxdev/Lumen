using Lumen.Core;
using Lumen.Windows;

if (args.FirstOrDefault() == "bench")
{
    if(args.ElementAtOrDefault(1)=="clipboard"){ClipBench.Run(int.Parse(args.ElementAtOrDefault(2)??"2500"));return;}
    Bench.Run(int.Parse(args.ElementAtOrDefault(1) ?? "100000"));
    return;
}
int passed = 0;
void Check(bool ok, string label)
{
    if (!ok) throw new Exception(label);
    Console.WriteLine("PASS " + label);
    passed++;
}
if(args.FirstOrDefault()=="notes"){
    ScheduleChecks.Run(Check);
    Console.WriteLine($"{passed} passed.");
    return;
}
if(args.FirstOrDefault()=="clipboard"){
    ProtectedChecks.Run(Check);
    Console.WriteLine($"{passed} passed.");
    return;
}
if(args.FirstOrDefault()=="media"){
    await ToolChecks.Run(Check,args.Contains("local"),args.ElementAtOrDefault(1));
    Console.WriteLine($"{passed} passed.");
    return;
}
if(args.FirstOrDefault()=="verify-release"){await ReleaseChecks.Files(args[1]);return;}
if(!args.Contains("tool-policy") && !args.Contains("exchange"))await ReleaseChecks.Run(Check);
if(args.Contains("releases")){Console.WriteLine($"{passed} passed.");return;}
if(!args.Contains("tool-policy"))ExchangeChecks.Run(Check);
if(args.Contains("exchange")){Console.WriteLine($"{passed} passed.");return;}
await AgentChecks.Run(Check);
if(args.Contains("tool-policy")){Console.WriteLine($"{passed} passed.");return;}
Check(Hotkeys.Parse("Alt+Space", out var mods, out var key) && mods == 1 && key == 32, "Alt+Space");
Check(!Hotkeys.Parse("Win+R", out _, out _) && !Hotkeys.Parse("A", out _, out _), "reserved and bare keys rejected");
using var sta = new Sta("integration");
var fixtureLink=Path.Combine(Path.GetTempPath(),"Lumen-"+Guid.NewGuid().ToString("N")+".lnk");
try
{
    var link=await sta.Run(()=>{Apps.WriteLoginLink(fixtureLink,Environment.ProcessPath!);return Apps.ReadLink(fixtureLink);});
    Check(link.Path.Equals(Environment.ProcessPath,StringComparison.OrdinalIgnoreCase) && link.Args=="--hidden","round trip sign-in link outside Startup");
}
finally{File.Delete(fixtureLink);}
var catalog = await sta.Run(Apps.Discover);
Console.WriteLine($"{catalog.Length} apps, {catalog.Count(x => x.Source == "package")} packages");
Check(catalog.Length > 0 && catalog.DistinctBy(x => x.Id).Count() == catalog.Length, "distinct Windows applications");
if (args.Contains("local"))
{
    foreach (string name in new[] { "Calculator", "Visual Studio Code" })
        Check(catalog.Any(x => x.Title == name), name);
}
Check(Search.Rank(catalog, "a", new(), default).Length > 0, "partial search");
try { Apps.Launch(new("missing", Kind.App, "missing", Guid.NewGuid() + ".lnk"), Operation.Open); Check(false,"missing shortcut"); }
catch (FileNotFoundException) { Check(true,"missing shortcut"); }
var fixture = new[] { "Google Chrome", "Visual Studio Code", "Calculator", "Chrome Settings", "Vascular", "Café Noir", "東京駅", "C++ Builder", "Visual Studio Community", "Clack Board" }
    .Select((x,i) => new Entry(i.ToString(),Kind.App,x,x)).ToArray();
void Expect(string q, string expected, Preferences? prefs = null)
{
    var results = Search.Rank(fixture,q,prefs ?? new(),default);
    Check(results.FirstOrDefault()?.Item.Title == expected, $"ranking {q} → {expected}");
}
Expect("vsc","Visual Studio Code");
Expect("chr","Chrome Settings");
Expect("clac","Clack Board");
Check(Search.Rank(fixture.Take(3),"clac",new(),default)[0].Item.Title == "Calculator","transposed prefix");
Check(Search.Rank(fixture.Take(3),"chr",new(),default)[0].Item.Title == "Google Chrome","word boundary");
Expect("cafe","Café Noir");
Expect("東京","東京駅");
Expect("c++ b","C++ Builder");
Expect("vslcd","Visual Studio Code");
var prefs = new Preferences().Update(fixture[4],new("chr","",true));
Expect("chr","Vascular",prefs);
Expect("","Vascular",prefs);
var usage = new Preferences().Success(fixture[0],DateTimeOffset.UtcNow.ToUnixTimeSeconds());
Expect("","Google Chrome",usage);
Expect("chr","Chrome Settings",usage);
Check(usage.ClearUsage().Bindings.Count == 0 && prefs.ClearUsage().For(fixture[4]).Pinned,"reset preserves pins");
Check(!((new Preferences { Personalize = false }).Success(fixture[0],0)).Bindings.Any(),"personalization off");
Check(new[]{new Entry("ai-prompt",Kind.Command,"Ask","private request"), new Entry("capture",Kind.Note,"Capture","private note"),
    new Entry("link:search",Kind.Link,"Search","private query",Source:"web")}.All(x=>ReferenceEquals(usage,usage.Success(x,1))),"private actions never enter recents");
var defaultCatalog=Builtins.Catalog(true,false).ToArray();
Check(defaultCatalog.Select(e=>e.Id).Distinct().Count()==defaultCatalog.Length && defaultCatalog.Any(e=>e.Id=="write:quick") &&
    !defaultCatalog.Any(e=>e.Id is "packages" or "github"),"offline command catalog");
var clipsCommand=defaultCatalog.Single(e=>e.Id=="clips");
Check(Search.Rank(defaultCatalog,"",new Preferences().Success(clipsCommand,DateTimeOffset.UtcNow.ToUnixTimeSeconds()),default)[0].Item.Id=="clips","recent command is promoted");
Check(Search.Merge([new(fixture[0],1,[]),new(fixture[0],2,[])]).Single().Score == 2,"deduplication");
try { Search.Rank(fixture,"chr",new(),new CancellationToken(true)); Check(false,"cancel"); }
catch (OperationCanceledException) { Check(true,"stale query cancellation"); }
await sta.Run(() =>
{
    using var first = new Hotkeys(0);
    using var second = new Hotkeys(0);
    Check(first.Add("Ctrl+Alt+Shift+F22",() => {}) && !second.Add("Ctrl+Alt+Shift+F22",() => {}),"hotkey conflict");
    first.Dispose();
    Check(second.Add("Ctrl+Alt+Shift+F22",() => {}),"hotkey released");
    return true;
});
Check(Hotkeys.Resolve("Hyper+R","Off")=="" && Hotkeys.Resolve("Ctrl+R","Off")=="Ctrl+R","Hyper opt-out preserves regular shortcuts");
Check(Hotkeys.Parse(Hotkeys.Resolve("hyper+K","Ctrl+Shift+Alt"),out var hyperMods,out int hyperKey) && hyperMods==7 && hyperKey==75,"Hyper remaps only declared shortcuts");
Check(Hotkeys.Resolve("Hyper+Ctrl+S","Alt+Shift")=="" && Hotkeys.Resolve("Hyper+S","Win")=="","invalid Hyper chord rejected");
var sample = fixture.Concat(Enumerable.Range(0,1490).Select(i => new Entry("test"+i,i < 490 ? Kind.App : Kind.Command, "Example tool " + i,""))).ToArray();
var times = new List<double>();
string[] queries = ["vsc","chr","clac","v","cafe","東京","nonesuch","example","xt","vslcd"];
for (int i = 0; i < 1010; i++)
{
    var start = System.Diagnostics.Stopwatch.GetTimestamp();
    var hits = Search.Rank(sample,queries[i%queries.Length],new(),default);
    var ms = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    if(i>=10) times.Add(ms);
}
times.Sort();
Console.WriteLine($"Ranking only 1500 x 1000: p50={times[499]:F3}, p95={times[949]:F3}, p99={times[989]:F3}, worst={times[^1]:F3} ms");
await Files.Run(Check);
await UtilityChecks.Run(Check);
ProtectedChecks.Run(Check);
ScheduleChecks.Run(Check);
WindowChecks.Run(Check);
await ToolChecks.Run(Check,args.Contains("local"));
await CommandChecks.Run(Check);
await ConnectorChecks.Run(Check);
await LanguageChecks.Run(Check,args.Contains("language"));
await ChatChecks.Run(Check,args.Contains("inference"));
Console.WriteLine($"{passed} passed.");
