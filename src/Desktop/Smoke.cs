namespace Lumen;

public partial class Palette
{
    internal async Task Smoke()
    {
        var results=new List<string>();
        void Check(bool condition,string label)
        {
            if(!condition)throw new InvalidOperationException(label);
            results.Add("PASS "+label);
        }
        try
        {
            if(!app.Config.Offline)throw new InvalidOperationException("The smoke test requires an offline fixture.");
            measuringVisible=true;Open();
            await Task.Delay(100);
            Check(IsVisible && Input.IsVisible,"offline palette");
            if(Environment.GetCommandLineArgs().Contains("--safe-mode"))
                Check(app.Commands.SafeMode && !app.Commands.Catalog(true).Any(),"safe mode blocks extension commands");
            foreach(var (query,id) in new[]{("arrange window","arrange"),("calculator history","calc-history"),("clipboard history","clips"),("search notes","notes"),("manage snippets","snippets"),("note buy milk","capture"),("ai hello","ai-prompt"),("AI tools and skills","ai-tools"),("ai chat","chat"),("ai settings","ai-settings"),("ai tool","ai-tools"),("ai chat in a sentence","ai-prompt"),("backup and sync","data"),("local usage","usage"),("check for updates","updates")})
            {
                Input.Text=query;
                for(int i=0;i<180 && (ready!=generation || selected?.Item.Id!=id);i++)await Task.Delay(20);
                Check(ready==generation && selected?.Item.Id==id,"query "+query);
            }
            Input.Text="clipboard history";
            for(int i=0;i<120 && (ready!=generation || selected?.Item.Id!="clips");i++)await Task.Delay(20);
            Actions();
            Check(paletteActions?.Opened==true && paletteActions.ItemCount>1,"open actions without replacing results");
            paletteActions!.FilterText="alias";
            Check(paletteActions.ItemCount==1 && selected?.Item.Id=="clips","filter actions");
            paletteActions.Hide();
            Check(!paletteActions.Opened && selected?.Item.Id=="clips" && Input.Text=="clipboard history" && Input.IsKeyboardFocused,"return to same selection and query");
            modal=true;
            foreach(Window child in new Window[]{new Settings(),new ClipboardSettings(),new NoteWindow(),new ScheduleWindow(),new ClockWindow(),new EventEditor(DateTime.Today),new SnippetsWindow(),new WritingWindow(0),new ToolOptions(),new SkillEditor(),new Settings("data"),new TransferWindow(TransferMode.Backup),new UsageWindow(),new UpdatesWindow()})
            {
                child.Owner=this;child.Show();await Task.Delay(75);
                Check(child.IsVisible && child.ActualWidth>300 && child.ActualHeight>200,child.GetType().Name+" visible");
                child.Close();
            }
            Check(File.Exists(MediaClient.Executable),"media worker available");
            using var testImage=new System.Drawing.Bitmap(8,8);
            using var imageBytes=new MemoryStream();
            testImage.SetPixel(2,1,System.Drawing.Color.SkyBlue);
            testImage.Save(imageBytes,System.Drawing.Imaging.ImageFormat.Png);
            var decoded=await MediaClient.Run("image",imageBytes.ToArray(),default);
            Check(decoded.Length>24 && decoded[1]=='P' && decoded[19]==8 && decoded[23]==8,"decode with the installed image worker");
            if(File.Exists(Path.Combine(AppContext.BaseDirectory,"coreclr.dll")))
            {
                using var browser=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    Path.Combine(AppContext.BaseDirectory,"Lumen.Browser.exe")){UseShellExecute=false,CreateNoWindow=true});
                if(browser==null)throw new InvalidOperationException("Missing browser worker");
                using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await browser.WaitForExitAsync(deadline.Token);
                Check(browser.ExitCode==2,"browser worker starts and rejects a missing origin");
            }
            Check(app.Config.Offline && !app.Config.Browser && !app.Config.Expand,"strict offline defaults");
            Check(!app.Permissions().Enabled && app.Assistant.Schedule.Length==0,"no tools or schedules on a clean install");
            Check(!app.Clips.Enabled,"no capture on a clean install");
        }
        catch(Exception e){Environment.ExitCode=1;results.Add("FAIL "+e.Message);}
        await File.WriteAllLinesAsync(Path.Combine(app.Root,"smoke.txt"),results);
        app.Quit();
    }
}
