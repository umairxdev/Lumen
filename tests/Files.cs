using Lumen.Core;
using Lumen.Windows;

static class Files
{
    public static async Task Run(Action<bool,string> check)
    {
        string temp = Path.Combine(Path.GetTempPath(),"Lumen-tests-" + Guid.NewGuid().ToString("N"));
        var checkpoint = new Journal.Snapshot("C:",23,10,30,10,[10]);
        check(!checkpoint.Covers(checkpoint with { Id=24 }) && !checkpoint.Covers(checkpoint with { Next=1 }), "USN reset and expired checkpoint");
        byte[] record = new byte[64];
        record[0]=64; record[4]=2; record[16]=11;
        check(Journal.Unrelated(record,checkpoint.Directories),"USN unrelated directory");
        record[16]=10;
        check(!Journal.Unrelated(record,checkpoint.Directories) && !Journal.Unrelated(record.AsSpan(0,59),checkpoint.Directories),"USN parent match and truncated record");
        var data = Path.Combine(temp,"data");
        var root = Path.Combine(temp,"tree");
        var dir = Path.Combine(root,"東京");
        var original = Path.Combine(root,"Alpha document.txt");
        var clone = Path.Combine(dir,Path.GetFileName(original));
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(data);
        File.WriteAllText(original,"synthetic content");
        File.WriteAllText(clone,"");
        File.WriteAllText(Path.Combine(root,"noise.tmp"),"");
        var config = new Preferences { Roots = [root,Path.Combine(temp,"unavailable")] };
        try
        {
            File.WriteAllText(Path.Combine(data,"index.db"),"not sqlite");
            await using (var service = new FileService(data))
            {
                Match[] Find(string text) => service.Index?.Query(FileQuery.Parse(text),config,default) ?? [];
                async Task Until(Func<bool> condition,string label)
                {
                    for (int i = 0; i < 160 && !condition(); i++) await Task.Delay(50);
                    check(condition(),label);
                }
                await service.Configure(config);
                await Until(() => Find("file document").Length == 2,"corruption recovery and duplicate names");
                check(Find("file synthetic").Length == 0,"metadata only");
                check(Find("folder 東京").Length == 1 && Find("file 東京").Length == 0,"Unicode and kind filter");
                check(Find("file 東京\\alpha ext:txt modified:today").Single().Item.Target == clone,"path and date filters");
                check(Find("file alpha before:2000-01-01").Length == 0 && Find("file alpha after:nope").Length == 0,"before and invalid dates");
                check(Find("file noise").Length == 0,"exclusions");
                string created = Path.Combine(root,"third.pdf");
                string renamed = Path.Combine(root,"fourth.pdf");
                File.WriteAllText(created,"");
                await Until(() => Find("file third").Length == 1,"create event");
                File.Move(created,renamed);
                await Until(() => Find("file third").Length == 0 && Find("file fourth").Length == 1,"rename event");
                var moved = Path.Combine(dir,"fourth.pdf");
                File.Move(renamed,moved);
                await Until(() => Find("file fourth").SingleOrDefault()?.Item.Target == moved,"move event");
                File.Delete(moved);
                await Until(() => Find("file fourth").Length == 0,"delete event");
                await service.Configure(config with { Paused = true });
                File.Delete(original);
                check(Find("file alpha").Length == 2,"paused index preserved");
                await service.Configure(config);
                await Until(() => Find("file alpha").Length == 1,"resume reconciles missed events");
                service.Rescan();
                await Until(() => Find("file alpha").Length == 1,"overflow rescan retains remaining file");
            }
            using (var index = new FileIndex(Path.Combine(data,"index.db")))
            {
                check(index.Count()==2,"durable index restart");
                using var stop = new CancellationTokenSource();
                stop.Cancel();
                try { index.Query(FileQuery.Parse("file alpha"),config,stop.Token); check(false,"query cancel"); }
                catch (OperationCanceledException) { check(true,"query cancel"); }
            }
            File.Delete(clone);
            await using var restarted = new FileService(data);
            await restarted.Configure(config);
            for(int i=0;i<100 && (restarted.Index == null || restarted.Index.Query(FileQuery.Parse("alpha"),config,default).Length > 0);i++) await Task.Delay(30);
            check(restarted.Index?.Query(FileQuery.Parse("alpha"),config,default).Length == 0,"restart removes stale paths");
        }
        finally { Directory.Delete(temp,true); }
    }
}
