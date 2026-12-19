namespace Lumen;

public partial class Palette
{
    async Task TransferGallery()
    {
        if(app.Root==Brand.Home || !Path.GetFileName(app.Root).StartsWith("gallery",StringComparison.OrdinalIgnoreCase))return;
        var results=new List<string>();
        void Check(bool condition,string label)
        {
            if(!condition)throw new InvalidOperationException(label);
            results.Add("PASS "+label);
        }
        var data=await app.ReadProfile(default);
        var local=await Task.Run(data.Export);
        var remote=data with{Notes=[..data.Notes,new Note("project-focus","# Research questions\nWhich tasks need a shorter keyboard flow?",false,1730000000)],
            Config=data.Config with{Theme="Midnight"},Snippets=[..data.Snippets,new(Guid.NewGuid().ToString("N"),"Weekly update","!week","Writing","weekly","Highlights for this week")]};
        var plan=await Task.Run(()=>Sync.Import(local,remote.Export(),ProfileData.Copy));
        var page=new Settings("data"){Owner=this};page.Show();
        try
        {
            page.FindSettings("backup");
            Check(page.CurrentSection=="data","settings search finds backup");
            page.FindSettings("");
            await DrawSurface(page,"Settings-data",app.Root);
        }
        finally{page.Close();}
        foreach(var (window,title) in new (Window,string)[]{
            (new UpdatesWindow(),"Updates"),(new TransferWindow(TransferMode.Backup),"EncryptedBackup"),(new TransferWindow(TransferMode.Share),"SharePack"),
            (new TransferPreview(plan,TransferMode.Import),"ImportPreview")})
        {
            window.Owner=this;window.Show();
            try
            {
                if(title=="SharePack")
                {
                    var list=Descendants<ListBox>(window).First();
                    for(int i=0;i<100 && list.Items.Count==0;i++)await Task.Delay(30);
                    Check(list.Items.Count>4 && list.Items.Cast<TransferWindow.ShareChoice>().All(x=>!x.Include && x.Item.Kind!="note"),
                        "share picker excludes notes and starts empty");
                }
                if(title=="ImportPreview")
                    Check(Descendants<ListBox>(window).First().Items.Count==3,"preview shows each local change");
                await DrawSurface(window,title,app.Root);
            }
            finally{window.Close();}
        }
        var clone=await app.ApplyProfile(data,plan,null);
        Check(app.Config.Theme=="Midnight" && app.Snippets.Length==4 && clone.Backup!=null,"apply from preview and store recovery copy");
        var prior=await Task.Run(()=>ProfileFiles.Restore(clone.Backup!));
        var rollback=Sync.Diff(clone.Data.Export(),prior,[]);
        await app.ApplyProfile(clone.Data,rollback,null);
        Check(app.Config.Theme=="Dark" && app.Snippets.Length==3 && await Task.Run(()=>app.Book.Value.IsTrashed("project-focus")),"recover from protected copy with removed note in Trash");
        await File.WriteAllLinesAsync(Path.Combine(app.Root,"transfer-checks.txt"),results);
    }
}
