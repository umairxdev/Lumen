using System.Diagnostics;
using System.Globalization;
using Lumen.Windows;

static class ClipBench
{
    // Independent synthetic profile. No clipboard notifications, UI or real copied data.
    public static void Run(int size)
    {
        if(size is <500 or >50_000)throw new ArgumentOutOfRangeException(nameof(size));
        var sandbox=Directory.CreateTempSubdirectory("Lumen-clipboard-bench-");
        string report=Path.GetFullPath($"artifacts/clipboard-{size}-{DateTime.UtcNow:yyyyMMdd-HHmmss}.csv");
        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        try
        {
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long sampled=0;
            using(var seed=new Vault(sandbox.FullName))
                for(int i=0;i<size;i++)
                {
                    seed.Put(Clip.FromText(i%5==0?$"https://example.org/field/{i}":$"Card {i:D6} for this project with notes in 東京"),now-(size-i)*59,i%5==0?"Edge":"Studio Code");
                    if(i%25==0 || i==size-1)sampled=Math.Max(sampled,new FileInfo(Path.Combine(sandbox.FullName,"clipboard.db-wal")).Length);
                }
            Console.WriteLine($"Peak WAL sampled every 25 copies: {sampled} bytes");
            Console.WriteLine($"Synthetic encrypted clipboard profile, {size} entries");
            using var vault=new Vault(sandbox.FullName);
            using var log=new StreamWriter(report);
            log.WriteLine("query,iteration,ms,rows");
            void Measure(string label,string query,int n,int expected,int offset=0)
            {
                var times=new List<double>();
                for(int i=0;i<n;i++)
                {
                    long start=Stopwatch.GetTimestamp();
                    var rows=vault.Search(query,default,offset,limit:101,cache:true);
                    double ms=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    if(rows.Count!=expected)throw new InvalidOperationException($"Expected {expected}, got {rows.Count} in {label}");
                    times.Add(ms);
                    log.WriteLine(FormattableString.Invariant($"{label},{i},{ms:F3},{rows.Count}"));
                }
                times.Sort();
                Console.WriteLine($"{label}  n={n}  median={times[(n-1)/2]:F2} ms  p95={times[(int)Math.Ceiling(n*.95)-1]:F2} ms");
            }
            Measure("open","",1,101);
            Measure("next","",1,101,100);
            Measure("links","type:links",1,Math.Min(101,(size+4)/5));
            Measure("cold-query","Card 000001",1,1);
            vault.ForgetPreviews();
            long preparation=Stopwatch.GetTimestamp();
            int batches=1;
            while(vault.PrepareSearch(default))batches++;
            Console.WriteLine($"Browser preparation: {Stopwatch.GetElapsedTime(preparation).TotalMilliseconds:F2} ms in {batches} batches.");
            Measure("warm-no-match","zz-unmatched",20,0);
            Measure("warm-query","Card 000001",20,1);
            Measure("recent-app","from:\"Studio Code\"",20,101);
            Console.WriteLine(report);
        }
        finally{sandbox.Delete(true);}
    }
}
