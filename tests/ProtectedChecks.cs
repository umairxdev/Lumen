using Lumen.Windows;
using System.Text;

static class ProtectedChecks
{
    public static void Run(Action<bool,string> check)
    {
        string temp=Path.Combine(Path.GetTempPath(),"Lumen-vault-"+Guid.NewGuid().ToString("N"));
        const string secret="synthetic-secret-73fe8e1f";
        try
        {
            var privacy=Path.Combine(temp,"privacy.json");
            Lumen.Core.Disk.Save(privacy,new ClipOptions(Enabled:true));
            check(ClipOptions.Load(temp).Enabled,"clipboard honors saved consent");
            Lumen.Core.Disk.Save(privacy,new ClipOptions());
            File.WriteAllText(privacy,"{");
            check(!ClipOptions.Load(temp).Enabled && Lumen.Core.Disk.Load<ClipOptions>(privacy)?.Enabled==true,"damaged privacy settings cannot restore stale consent");
            File.Delete(privacy);
            check(!ClipOptions.Load(temp).Enabled,"missing privacy settings cannot restore stale consent");
            check(!ClipboardAccess.Allowed("KeePassXC",[],"KeePassXC;test") &&
                !ClipboardAccess.Allowed("foo",["ExcludeClipboardContentFromMonitorProcessing"],"") &&
                !ClipboardAccess.Allowed("foo",["CanIncludeInClipboardHistory"],"") &&
                !ClipboardAccess.Allowed("foo",["application/x-kde-passwordManagerHint"],""),"clipboard exclusion flags");
            check(Clip.FromText("#FFAABB").Type=="Color" && Clip.FromText("https://example.org").Type=="Link","color and link");
            long id;
            using(var vault=new Vault(temp))
            {
                id=vault.Put(Clip.FromText(secret),1);
                vault.Pin(id);
                check(vault.Put(Clip.FromText(secret),2)==id && vault.Search("secret",default).Count==1,"protected dedup");
                vault.Put(new("Files","file",null,["file"]),3);
                vault.Retain(1,0,200000);
                check(vault.Search("",default).Single().Pinned,"expiry preserves pins");
            }
            using(var vault=new Vault(temp))
            {
                check(vault.Search("",default).Single().Pinned && vault.Get(id).Text==secret,"DPAPI pin survives restart");
                vault.Clear(true);
                check(vault.Search("",default).Count==0,"clear protected history");
                var stamp=DateTimeOffset.Now.ToUnixTimeSeconds();
                var reviewed=vault.Put(Clip.FromText("First test"),stamp-86401);
                vault.Pin(reviewed);
                vault.Put(Clip.FromText("Second test"),stamp-55);
                var stats=vault.Usage();
                check(stats.Count==2 && stats.Pinned==1 && stats.PinnedBytes>0 && stats.RegularBytes>0,"clipboard usage separates pinned and regular encrypted bytes");
                var plan=vault.PreviewRemoval(stamp-300,false);
                vault.Put(Clip.FromText("New while reviewing"),stamp);
                check(plan.Items.Count==1 && !vault.RemoveReviewed(plan) && vault.Usage().Count==3,"new copy invalidates destructive clipboard preview");
                check(vault.RemoveReviewed(vault.PreviewRemoval(stamp-60,false)) && vault.Usage().Count==1 && vault.Usage().Pinned==1,"reviewed removal keeps older pinned entries");
                check(!vault.RemoveReviewed(vault.PreviewRemoval(long.MinValue,false)) && vault.RemoveReviewed(vault.PreviewRemoval(long.MinValue,true)) && vault.Usage()==ClipUsage.Empty,
                    "delete all requires explicit pin selection");
                long color=vault.Put(Clip.FromText("rgb(12, 48, 100)"),stamp,"DesignTool");
                long mail=vault.Put(Clip.FromText("demo@example.org"),stamp,"MailTool");
                long url=vault.Put(Clip.FromText("https://example.org/path?a=1"),stamp,"Browser");
                vault.Put(new("Image","12 × 10",[1,2,3]),stamp);
                vault.Put(new("Files",@"C:\sample.txt",null,[@"C:\sample.txt"]),stamp);
                vault.Put(Clip.FromText("text containing demo@example.org"),stamp);
                check(new[]{"Text","Email","Files","Link","Image","Color"}.All(kind=>vault.Search("",default,0,kind).Count==1),"all six clipboard type filters");
                check(vault.Search("example",default,0,"Email").Single().Id==mail && vault.Search("example",default,0,"Link").Single().Id==url,"clipboard type and query intersection");
                check(Clip.FromText(" #12F ").Type=="Color" && Clip.FromText("hsl(80, 50%, 20%)").Type=="Color" &&
                  Clip.FromText("rgb(999,1,2)").Type=="Text" && Clip.FromText("https://example.org and text").Type=="Text","whole-entry links and color syntax");
                vault.Pin(mail);
                vault.Rename(mail,secret);
                vault.Put(Clip.FromText("demo@example.org"),stamp+1,"MailTool");
                var renamed=vault.Search(secret,default).Single();
                check(renamed.Pinned && renamed.First==stamp && renamed.Copies==2 && renamed.Name==secret && renamed.Source=="MailTool" &&
                    renamed.Section(DateTime.Now)=="Pinned","encrypted name and metadata after repeat copy");
                vault.Edit(color,"new@example.org");
                check(vault.Search("new@",default,0,"Email").Single().Id==color && vault.Get(color).Text=="new@example.org","edit changes filter and preserves identity");
                vault.DeleteRecent(stamp-3);
                check(vault.Search("",default).Single().Id==mail,"recent deletion preserves pins");
                var rich=Clip.FromText("Heading") with{Html="<p>Heading</p>",Rtf=@"{\rtf1 Heading}"};
                long formatted=vault.Put(rich,stamp+2,"Write");
                long shot=vault.Put(new("Image","12 × 10",[1,2,3]),stamp+3,"Camera");
                vault.Search("",default);
                vault.SaveRecognition(shot,secret+" Meeting notes");
                check(vault.Search("is:pinned from:mail",default).Single().Id==mail &&
                    vault.Search("from:cam meeting type:image",default).Single().Recognized &&
                    vault.RecognizedText(shot).StartsWith(secret),"encrypted OCR and source filters");
                check(vault.Get(formatted)==rich && vault.Search("heading",default).Single().Rich &&
                    !rich.As("plain").Formatted && rich.As("html").Rtf==null && rich.As("rtf").Html==null,"format choices persist without active rendering");
                static Clip Transform(Clip input,string id)=>ClipVariants.Convert(input,id);
                var team=Clip.FromText(" Planning \r\n  \r\nDesign\nDesign");
                check(Transform(team,"single").Text=="Planning Design Design" && Transform(team,"tasks").Text=="- [ ] Planning\r\n- [ ] Design\r\n- [ ] Design" &&
                    Transform(team,"blank").Text==" Planning \r\nDesign\r\nDesign","paste transformations handle mixed newlines");
                check(Transform(Clip.FromText("São 🌐 Paulo 東京!"),"slug").Text=="são-paulo-東京" &&
                    Transform(Clip.FromText("e\u0301cole 2"),"snake").Text=="e\u0301cole_2","transformed identifiers retain Unicode and combining marks");
                var tracked=Clip.FromText("https://example.org/hello?a=a%20b&UTM_source=web&gclid=17&b=a+b&b=2#part?utm_z");
                check(Transform(tracked,"clean").Text=="https://example.org/hello?a=a%20b&b=a+b&b=2#part?utm_z" &&
                    Transform(tracked,"host").Text=="example.org" && !ClipVariants.Choices(Clip.FromText("https://example.org/#?utm_z")).Any(c=>c.Id=="clean"),
                    "clean link retains original unrelated query pairs, encoding and fragment");
                string testFile=Path.Combine(temp,"available.txt");
                File.WriteAllText(testFile,"test");
                check(ClipFiles.Availability([testFile],default)=="Available" &&
                    ClipFiles.Availability([testFile,testFile+".absent"],default)=="1 unavailable" &&
                    ClipFiles.Availability([@"\\example.invalid\share\name"],default)=="Not checked","clipboard checks local file availability and skips network paths");
                var group=new Clip("Files","data",null, [@"C:\Team\plan.md",@"C:\Team\design notes.txt"]);
                check(Transform(group,"names").Text=="plan.md\r\ndesign notes.txt" && Transform(group,"folders").Text==@"C:\Team" &&
                    Transform(group,"stems").Text=="plan\r\ndesign notes" && Transform(group,"names").Files==null && Transform(group,"original")==group,
                    "file names, base names and unique directories without reading files");
                check(Transform(rich,"upper")==Clip.FromText("HEADING") && Transform(rich,"original")==rich && Transform(rich,"html").Rtf==null &&
                    !Transform(rich,"plain").Formatted && vault.Get(formatted)==rich,"formatting a copy preserves encrypted original");
                check(Transform(Clip.FromText("{ \"name\" : 42 }"),"minify").Text=="{\"name\":42}" &&
                    Transform(Clip.FromText("studio@example.org"),"mailhost").Text=="example.org" &&
                    !ClipVariants.Choices(Clip.FromText("#FFAABB22")).Any(c=>c.Id=="rgb"),"structured text and contextual conversion choices");
                bool stopped=false;
                try{ClipVariants.Convert(team,"single",new CancellationToken(true));}catch(OperationCanceledException){stopped=true;}
                bool empty=false;
                try{Transform(Clip.FromText("!"),"snake");}catch(FormatException){empty=true;}
                check(stopped && empty && !ClipVariants.Choices(new("Image","10 × 10",[1])).Any(),"cancelled, empty and image transformations never produce a clipboard payload");
                var separated=ClipSequence.AddLine(rich);
                check(separated.Text=="Heading\r\n" && separated.Html=="<p>Heading</p><br>" && separated.Rtf==@"{\rtf1 Heading\line }" &&
                    ClipSequence.AddLine(separated)==separated && vault.Get(formatted)==rich,"sequential line break preserves stored text and rich formats");
                string Header(int h,int start,int end,int tail)=>$"Version:1.0\r\nStartHTML:{h:D10}\r\nEndHTML:{tail:D10}\r\nStartFragment:{start:D10}\r\nEndFragment:{end:D10}\r\nStartSelection:{start:D10}\r\nEndSelection:{end:D10}\r\n";
                const string begin="<html><body><!--StartFragment-->",finish="<!--EndFragment--></body></html>",body="<b>東京 🌇</b>";
                int length=Header(0,0,0,0).Length,start=length+begin.Length,end=start+Encoding.UTF8.GetByteCount(body);
                var unicode=rich with{Html=Header(length,start,end,end+finish.Length)+begin+body+finish};
                check(ClipSequence.AddLine(unicode).Html==Header(length,start,end+4,end+4+finish.Length)+begin+body+"<br>"+finish,"multibyte HTML byte offsets, fragment and selection stay aligned");
                check(ClipSequence.AddLine(rich with{Html="Version:1.0\r\nEndFragment:91234",Rtf="?"}) is {Html:null,Rtf:null,Text:"Heading\r\n"} &&
                    ClipSequence.AddLine(vault.Get(shot)).Type=="Image" && ClipSequence.AddLine(new("Files","a",null,["a"])).Text=="a","malformed formats fall back to text and non-text items are unchanged");
                var first=vault.Sequential(null,1000,5);
                var second=vault.Sequential(first.Next,2000,5);
                var expired=vault.Sequential(second.Next,8000,5);
                check(first.Item.Type=="Image" && second.Item==rich && expired.Item.Type=="Image","sequential paste ignores pinned order and resets at timeout");
                vault.Put(Clip.FromText("fresh"),stamp+5,"Test app");
                check(vault.Sequential(second.Next,2001,5).Item.Text=="fresh","newest copy resets paste sequence");
                long other=vault.Put(Clip.FromText("another"),stamp+5,"Test app");
                vault.Put(Clip.FromText("fresh"),stamp+5,"Test app");
                check(vault.Sequential(null,5100,5).Item.Text=="fresh" && vault.Search("from:Test",default)[0].Text=="fresh","duplicate copies within one second sort correctly");
                vault.Touch(other,stamp+5);
                check(vault.Sequential(null,5200,5).Item.Text=="another","recopy promoted in same second");
                long one=vault.Put(Clip.FromText("first line"),stamp+10);
                long two=vault.Put(Clip.FromText("last line"),stamp+11);
                check(vault.CollectText([one,two],default).SequenceEqual(["first line","last line"]),"clipboard combine keeps the displayed order");
                try {vault.ChangeSelection([one,long.MaxValue],null);}catch(InvalidOperationException){}
                check(vault.Get(one).Text=="first line","atomic removal with a missing selection");
                vault.ChangeSelection([one,two],true);
                check(vault.Search("line",default,type:"Pinned").Count==2,"pin multiple entries");
                vault.ChangeSelection([one,two],null);
                check(vault.Search("first line",default).Count==0,"remove multiple entries");
                using var sta=new Sta("Clipboard data test");
                var roundTrip=sta.Run(()=>{
                    var data=ClipboardAccess.WriteObject(rich);
                    var plain=ClipboardAccess.WriteObject(rich,true);
                    var group=new Clip("Files","",null,[@"C:\first.txt",@"C:\second.txt"]);
                    return ClipboardAccess.ReadObject(data)==rich && ClipboardAccess.ReadObject(plain)==Clip.FromText("Heading") &&
                        ClipboardAccess.ReadObject(ClipboardAccess.WriteObject(group))?.Files?.SequenceEqual(group.Files!)==true &&
                        !ClipboardAccess.Allowed("Word",data.GetFormats(false),"");
                }).GetAwaiter().GetResult();
                check(roundTrip,"in-memory WPF HTML, RTF, plain text, file group and exclusion flag round trip");
                check(vault.Search("is:rich",default).Single().Id==formatted && vault.Search("is:ocr type:images",default).Single().Id==shot,"OCR and rich filters with plural types");
                check(vault.Search("from:\"Test app\" is:unpinned",default).Count==2 &&
                    vault.Search("is:unpinned",default,type:"Pinned").Count==0,"multi-word sources and incompatible selection");
                long today=new DateTimeOffset(DateTime.Today.AddHours(11)).ToUnixTimeSeconds();
                long yesterday=new DateTimeOffset(DateTime.Today.AddDays(-1).AddHours(11)).ToUnixTimeSeconds();
                long lastWeek=new DateTimeOffset(DateTime.Today.AddDays(-7).AddHours(11)).ToUnixTimeSeconds();
                string source="Studio "+secret;
                vault.Put(Clip.FromText("Q4 notes, first draft"),lastWeek,source);
                vault.Put(Clip.FromText("Q4 notes, second draft"),yesterday,source);
                long latest=vault.Put(Clip.FromText("Q4 notes, final copy"),today,source);
                var week=new ClipScope(source,CopyPeriod.Week);
                check(vault.Search("Q4",default,scope:week).Count==2 && vault.Search("Q4 on:today",default,scope:week).Single().Id==latest,"local day and inclusive seven-day range");
                check(vault.Search("Q4 since:yesterday before:today",default).Single().At==yesterday &&
                    vault.Search("Q4 \"second draft\"",default).Single().At==yesterday,"exclusive date end and quoted text");
                check(vault.Search("Q4 on:"+DateTime.Today.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture),default).Single().Id==latest &&
                    vault.Search("Q4 on:yesterday on:today",default).Count==0,"calendar date and impossible intersection");
                check(vault.Search("Q4",default,scope:new("Studio")).Count==0 && vault.RecentSources(default).Count(x=>x==source)==1,"exact app filter and deduplicated recent list");
                vault.ForgetPreviews();
                var expected=vault.Search("",default,limit:300);
                while(vault.PrepareSearch(default)){}
                check(vault.Search("",default,limit:300,cache:true).SequenceEqual(expected) &&
                    vault.Search("Q4 since:yesterday",default,cache:true,scope:week).Count==2,
                    "in-memory order and combined date filters agree with SQLite");
                vault.Pin(latest);
                check(vault.Search("is:pinned Q4",default,cache:true).Single().Id==latest,"pin updates prepared order");
                vault.Pin(latest);
                while(vault.PrepareSearch(default)){}
                vault.Touch(mail,today+2);
                check(vault.Search("",default,cache:true).First().Id==mail,"recopy invalidates prepared order");
                vault.ForgetPreviews();
                using(var db=new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder{
                    DataSource=Path.Combine(temp,"clipboard.db"),Pooling=false}.ToString()))
                {
                    db.Open();
                    using var cmd=db.CreateCommand();
                    cmd.Parameters.AddWithValue("$id",latest);
                    cmd.CommandText="UPDATE clips SET lookup_v1=X'0001' WHERE id=$id";
                    cmd.ExecuteNonQuery();
                    check(vault.Search("Q4 on:today",default).Single().Id==latest && vault.UnreadableEntries==0,
                        "unreadable optional cache falls back to the original protected data");
                    cmd.CommandText="SELECT length(lookup_v1) FROM clips WHERE id=$id";
                    check((long)cmd.ExecuteScalar()!>28,"protected preview cache rebuilt");
                    cmd.CommandText="UPDATE clips SET summary=X'0001' WHERE id=$id";
                    cmd.ExecuteNonQuery();
                }
                check(vault.Search("Q4",default).Count==2 && vault.UnreadableEntries==1 && vault.Get(latest).Text.Contains("final copy"),
                    "one damaged summary is reported without hiding or removing intact data");
                vault.Delete(latest);
                long refresh=vault.Put(Clip.FromText("older cached content"),today,"Chrome");
                vault.Search("cached",default,cache:true);
                vault.Rename(refresh,secret);
                vault.Put(Clip.FromText("older cached content"),today,"Thunderbird");
                vault.ForgetPreviews();
                check(vault.Search("from:Thunderbird cached",default).Single().Name==secret &&
                    vault.Search("from:Chrome",default).Count==0,"new source and renamed title supersede a cached preview");
                vault.Edit(refresh,"replaced content");
                vault.ForgetPreviews();
                check(vault.Search("cached",default).Count==0 && vault.Search("replaced",default).Single().Id==refresh,
                    "an edited clip cannot return stale search hits");
                vault.Put(Clip.FromText(new string('A',24000)+" trailingmarker"),today,"Long");
                check(vault.Search("trailingmarker",default).Count==1,"large uncached entries stay searchable to the end");
                vault.ForgetPreviews();
                while(vault.PrepareSearch(default)){}
                check(vault.Search("trailingmarker",default,cache:true).Count==1 && vault.Search("",default,cache:true).Count>=2,
                    "large entries preserve the in-memory browse cache and remain searchable");
            }
            using(var db=new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder{
                DataSource=Path.Combine(temp,"clipboard.db"),Pooling=false}.ToString()))
            {
                db.Open();
                using var cmd=db.CreateCommand();
                cmd.CommandText="DELETE FROM secret WHERE id=2";
                cmd.ExecuteNonQuery();
            }
            using(var recovered=new Vault(temp))
            {
                check(recovered.Search("replaced",default).Single().Name==secret && recovered.Search("Q4",default).Count==2,
                    "missing optional preview key retains original content and encrypted titles");
            }
            using(var paged=new Vault(Path.Combine(temp,"pages")))
            {
                for(int i=1;i<=275;i++)
                {
                    long current=paged.Put(Clip.FromText("line "+i),i/9,"Test");
                    if(i%11==0)paged.Pin(current);
                }
                int batches=1;while(paged.PrepareSearch(default))batches++;
                var sql=paged.Search("",default,limit:500);
                check(batches>=3 && paged.Search("",default,limit:500,cache:true).SequenceEqual(sql) &&
                    paged.Search("",default,offset:100,limit:100,cache:true).SequenceEqual(sql.Skip(100).Take(100)),
                    "multi-page preparation handles pins and repeated copy timestamps");
                paged.ChangeSelection([sql[0].Id,sql[1].Id],null);
                check(paged.Search("",default,limit:500,cache:true).SequenceEqual(sql.Skip(2)),"prepared list drops deleted entries");
            }
            var snippet=new Snippet(Guid.NewGuid().ToString("N"),"test","!email","work","tag","{date} {time} {clipboard} {ask:Name}{cursor} ok");
            Snippet.Save(temp,[snippet,snippet with { Body=secret }]);
            var result=Snippet.Load(temp)[0].Expand(new DateTime(2026,12,17,8,30,0),"{date}",new Dictionary<string,string>{{"Name","Test"}});
            check(result.Text=="2026-12-17 08:30 {date} Test ok" && result.Left==3,"single pass snippet expansion");
            check(Directory.EnumerateFiles(temp).All(file=> !Encoding.UTF8.GetString(File.ReadAllBytes(file)).Contains(secret)),"no plaintext synthetic marker");
        }
        finally {if(Directory.Exists(temp)) Directory.Delete(temp,true);}
    }
}
