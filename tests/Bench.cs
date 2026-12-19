using System.Diagnostics;
using Lumen.Core;

static class Bench
{
    const int Seed = 73291;
    static string Title(int i) => (i % 11) switch
    {
        0 => "Quarterly report.pdf",
        1 => $"概要東京{i:D7}.md",
        2 => $"Résumé {i:D7}.docx",
        3 => $"تفصیل{i:D7}.txt",
        4 => $"notes {i:D7} 京都.txt",
        5 => $"Invoice Q3-{i:D7}.pdf",
        6 => $"Книга{i:D7}.xls",
        7 => $"image_{i:D7}.png",
        8 => $"sunrise-{i:D7}.jpg",
        9 => $"budget-{i:D7}.csv",
        _ => $"Atlas{i:D7}.txt"
    };
    static IndexedPath FileAt(int i)
    {
        var folder = @"C:\Dataset\" + (i % 3 == 0 ? @"Paris\team\" : i % 3 == 1 ? @"東京\" : @"Lahore\design\archive\") + (i / 11) + @"\";
        return new(folder + Title(i),false,1700000000L+i);
    }
    public static void Run(int count)
    {
        string root = Path.GetFullPath($"artifacts/fixture-{count}");
        Directory.CreateDirectory(root);
        string path = Path.Combine(root, "index.db");
        using var index = new FileIndex(path);
        Console.WriteLine($"Dataset {count}, seed {Seed}, {Environment.OSVersion}, {Environment.ProcessorCount} logical processors");
        if (index.Count() != count)
        {
            index.Remove(null);
            var start = Stopwatch.StartNew();
            foreach (var chunk in Enumerable.Range(0,count).Chunk(2000))
            {
                index.Put(chunk.Select(FileAt),1,default);
                if (chunk[^1] % 100000 == 99999) Console.WriteLine($"Indexed {chunk[^1]+1} @ {start.Elapsed.TotalSeconds:F2} s");
            }
            Console.WriteLine($"Index build {start.Elapsed.TotalSeconds:F2} s, {new FileInfo(path).Length} bytes excluding WAL");
        }
        if (index.Count() != count) throw new InvalidOperationException("Index count");
        var apps = new[] {"Visual Studio Code","Google Chrome","Calculator"}.Concat(Enumerable.Range(3,1497).Select(i => $"Example tool {i}"))
            .Select((x,i) => new Entry("app"+i, i < 500 ? Kind.App : Kind.Command,x,"")).ToArray();
        // Include the built-in launcher commands in both oracles, including the
        // competing single-character prefix "a". Keep all 1,500 synthetic items.
        Disk.Save(Path.Combine(root,"apps.json"),apps,false);
        var candidates = apps.Concat(Lumen.Windows.Builtins.Catalog(true,false)).ToArray();
        var prefs = new Preferences();
        // Equal scores and titles break ties by stable ID in the bounded top 48.
        var duplicateId = Enumerable.Range(0,48).Select(i => IndexedPath.Entry(FileAt(i*11).Path,false).Id).Min(StringComparer.Ordinal)!;
        for (int run = 1; run <= 3; run++)
        {
            var rand = new Random(Seed + run);
            var report = new List<string> { "edit,group,query,ms,valid,expected,actual" };
            Dictionary<string,List<double>> times = new();
            int failed = 0;
            for (int i = 0; i < 1000; i++)
            {
                int id = rand.Next(0,count/11-1)*11+rand.Next(1,11);
                var f = FileAt(id);
                string fid = IndexedPath.Entry(f.Path,false).Id;
                (string group,string query,string expected) = (i % 16) switch
                {
                    0 => ("mixed","vsc","app0"),
                    1 => ("mixed","clac","app2"),
                    2 => ("mixed","chr","app1"),
                    3 => ("mixed","unmatchedzzz"+i,""),
                    4 => ("mixed",Title(id),fid),
                    5 => ("file","file "+Title(id),fid),
                    6 => ("file","file "+id.ToString("D7"),fid),
                    7 => ("file","file "+Path.GetFileNameWithoutExtension(Title(id))+" ext:"+Path.GetExtension(Title(id)),fid),
                    8 => ("file","file recent",IndexedPath.Entry(FileAt(count-1).Path,false).Id),
                    9 => ("file","file missingneedle"+id,""),
                    // AI Chat wins the shared A prefix over About Windows by its shorter title.
                    10 => ("mixed","a","chat"),
                    11 => ("mixed","at",IndexedPath.Entry(FileAt(10).Path,false).Id),
                    12 => ("mixed","atl",IndexedPath.Entry(FileAt(10).Path,false).Id),
                    13 => ("file","file 概要東京"+(id/11*11+1).ToString("D7"),IndexedPath.Entry(FileAt(id/11*11+1).Path,false).Id),
                    14 => ("file","file quarterly report",duplicateId),
                    _ => ("mixed","example tool 499","app499")
                };
                long start = Stopwatch.GetTimestamp();
                var q = FileQuery.Parse(query);
                var local = q.Scoped ? [] : Utilities.Results(query,candidates,prefs,default);
                var rows = Search.Merge(local.Concat(index.Query(q,prefs,default)));
                var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                var actual = rows.FirstOrDefault()?.Item.Id ?? "";
                bool valid = actual == expected;
                if (!valid)
                {
                    if (failed < 4) Console.WriteLine($"{query} expected {expected}, got {actual}");
                    failed++;
                }
                if (!times.TryGetValue(group, out var list)) times[group] = list = [];
                list.Add(ms);
                report.Add(FormattableString.Invariant($"{i},{group},{query},{ms:F4},{valid},{expected},{actual}"));
            }
            File.WriteAllLines(Path.Combine(root,$"run{run}.csv"),report);
            foreach (var (group,list) in times)
            {
                list.Sort();
                double P(double p) => list[(int)Math.Ceiling(list.Count*p)-1];
                Console.WriteLine($"run {run} {group} n={list.Count} p50={P(.50):F3} p95={P(.95):F3} p99={P(.99):F3} max={P(1):F3} ms");
            }
            Console.WriteLine($"{failed} failures");
            if (failed != 0) Environment.ExitCode = 1;
        }
    }
}
