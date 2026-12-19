using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Lumen;

public partial class Palette
{
    [DllImport("user32")] static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
    [DllImport("user32")] static extern bool PostMessage(nint h, int msg, nint w, nint l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(nint h, System.Text.StringBuilder title, int size);

    internal async Task Demo()
    {
        List<string> report = [];
        var hwnd = new WindowInteropHelper(this).Handle;
        async Task Until(Func<bool> test, string label)
        {
            var sw = Stopwatch.StartNew();
            while (!test())
            {
                if (sw.ElapsedMilliseconds > 10000) throw new TimeoutException(label);
                await Task.Delay(30);
            }
            report.Add("PASS " + label);
        }
        void Shortcut()
        {
            if (!Hotkeys.Parse(app.Shortcut, out var mods, out var key)) throw new Exception("No shortcut registered");
            if ((mods & 2) != 0) keybd_event(17,0,0,0);
            if ((mods & 1) != 0) keybd_event(18,0,0,0);
            keybd_event((byte)key,0,0,0);
            keybd_event((byte)key,0,2,0);
            if ((mods & 1) != 0) keybd_event(18,0,2,0);
            if ((mods & 2) != 0) keybd_event(17,0,2,0);
        }
        void Press(int code)
        {
            PostMessage(hwnd, 0x100, code, 1);
            PostMessage(hwnd, 0x101, code, 0);
        }
        try
        {
            await Until(() => app.Catalog.Any(x => x.Title == "Calculator"), "Calculator discovered");
            report.Add("Shortcut " + app.Shortcut);
            Shortcut();
            await Until(() => IsVisible && Input.IsKeyboardFocused && selected != null, "Hotkey opened focused results");
            using (var duplicate = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false })!)
            {
                await duplicate.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));
                if (duplicate.ExitCode != 0 || !IsVisible) throw new Exception("Duplicate instance");
                report.Add("PASS duplicate activation");
            }
            foreach (var s in new[] { "vsc", "no-match-0987654321", "ca", "", "vsc", "vs", "vsc" }) Input.Text = s;
            await Until(() => selected?.Item.Title == "Visual Studio Code", "Rapid edits selected Visual Studio Code");
            Actions();
            await Until(() => paletteActions?.Opened==true && paletteActions.ItemCount>=4 && selected?.Item.Title=="Visual Studio Code", "Action menu");
            await Snapshot("actions.png");
            Press(27);
            await Until(() => selected?.Item.Title == "Visual Studio Code" && actionTarget == null, "Escape returned to the result");
            Input.Clear();
            foreach (char c in "calc")
            {
                if (Native.GetForegroundWindow()!=hwnd || !Input.IsKeyboardFocused) throw new Exception("Typing focus lost");
                var key = (byte)char.ToUpperInvariant(c);
                keybd_event(key,0,0,0);
                keybd_event(key,0,2,0);
                await Task.Delay(70);
            }
            await Until(() => Input.Text.Equals("calc",StringComparison.OrdinalIgnoreCase) && selected?.Item.Title == "Calculator", "calc selected Calculator");
            await Task.Delay(450);
            await Snapshot("palette.png");
            var titles = Descendants<ResultLine>(Results).ToArray();
            report.Add("Visible titles: " + string.Join(",", titles.Select(h => $"{h.DrawnTitle} {h.ActualWidth}")));
            if (!titles.Any(h => h.DrawnTitle == "Calculator" && h.ActualWidth > 20))
                throw new Exception("Missing visible title");
            report.Add("PASS visible title");
            if (!IsVisible || selected?.Item.Title != "Calculator") throw new Exception("Selection changed");
            Press(13);
            await Until(() => !IsVisible, "Enter dismissed launcher");
            await Until(() => {
                var text = new System.Text.StringBuilder(256);
                GetWindowText(Native.GetForegroundWindow(), text, 256);
                return text.ToString().Contains("Calculator",StringComparison.OrdinalIgnoreCase);
            }, "Calculator in foreground");
            Shortcut();
            await Until(() => IsVisible && Input.IsKeyboardFocused, "Hotkey reopened launcher");
            Press(27);
            await Until(() => !IsVisible, "Escape hid launcher");
            await Task.Delay(1500);
            var p = Process.GetCurrentProcess();
            report.Add($"Early working set {p.WorkingSet64}, private bytes {p.PrivateMemorySize64}, handles {p.HandleCount}");
        }
        catch (Exception e)
        {
            report.Add($"FAIL {e} Visible={IsVisible}, focused={Input.IsKeyboardFocused}, text={Input.Text}, selected={selected?.Item.Title}");
            Environment.ExitCode = 1;
        }
        await File.WriteAllLinesAsync(Path.Combine(app.Root,"demo.txt"), report);
        app.Quit();
    }
    static IEnumerable<T> Descendants<T>(DependencyObject node) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node,i);
            if (child is T t) yield return t;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }
    internal async Task Gallery()
    {
        try
        {
            for(int i=0;i<100 && app.Catalog.Length==0;i++) await Task.Delay(100);
            Open();
            await Task.Delay(650);
            await Snapshot("home.png");
            var originalPrefs=app.Config;
            var savedEvents=app.Events;
            app.Config=app.Config with{ClockWidget=true,AgendaWidget=true};
            app.Events=[new("demo","Design review",DateTimeOffset.Now.AddMinutes(20),"UTC")];
            RefreshAppearance();
            await Task.Delay(160);
            if(Widgets.Children.Count!=2 || !widgetTimer.IsEnabled)throw new Exception("Launcher widget layout");
            await Snapshot("Widgets.png");
            Input.Text="calc";
            if(widgetTimer.IsEnabled || WidgetStrip.IsVisible)throw new Exception("Hidden widgets should be idle");
            app.Config=originalPrefs;app.Events=savedEvents;Input.Clear();RefreshAppearance();
            await Task.Delay(200);
            await MaterialTest();
            foreach(var pair in new[] { ("Pine","vsc"),("Dusk","250 * 18%"),("Porcelain","emoji arrow"),("Graphite","window") })
            {
                Theme.Apply(pair.Item1,false);
                RefreshAppearance();
                Input.Text=pair.Item2;
                await Task.Delay(450);
                await Snapshot(pair.Item1+".png");
                if (pair.Item1=="Pine")
                {
                    await MaterialTest("one.png",true);
                    if(selected?.Item.Actions.Length>1)
                    {
                        Actions();
                        await Task.Delay(80);
                        await Snapshot("Launcher-Actions.png");
                        paletteActions?.Hide();
                    }
                }
            }
            Theme.Apply("Dark",false);
            Input.Text="";
            modal=true;
            await CalculationGallery();
            await ClipboardGallery();
            await LibraryGallery();
            await ScheduleGallery();
            var priorModels=app.Models;
            try
            {
                app.Models=priorModels with{Translation="fixture",Whisper="fixture",Installed=[
                    new("1","English","Translation",1,"","","en","es"),
                    new("2","Spanish","Translation",1,"","","es","en"),
                    new("3","French","Translation",1,"","","fr","en"),
                    new("4","Whisper English","Whisper",1,"","")]};
                var translate=new TranslationWindow(0){Owner=this};translate.Show();
                try{translate.VerifyPairs!();await DrawSurface(translate,"Translate-Pairs",app.Root);}
                finally{translate.Close();}
                var speech=new DictationWindow{Owner=this};speech.Show();
                try{await DrawSurface(speech,"Dictation-Ready",app.Root);}
                finally{speech.Close();}
            }
            finally{app.Models=priorModels;}
            await ChatGallery();
            app.Snippets=[new(Guid.NewGuid().ToString("N"),"Project follow-up","!follow","Work","meetings, email","Hi {ask:Name},\r\n\r\nThanks for joining today. I’ll send the updated plan by {date}.\r\n\r\n{cursor}"),
                new(Guid.NewGuid().ToString("N"),"Meeting agenda","!agenda","Work","planning","Agenda\r\n\r\n{cursor}"),
                new(Guid.NewGuid().ToString("N"),"Email signature","!sig","Work","email","Kind regards,\r\nAlex")];
            app.Config=app.Config with{Links=[new(Guid.NewGuid().ToString("N"),"Search documentation","docs","https://example.org/search?q={query}")]};
            await TransferGallery();
            await BindingGallery();
            await ExtensionGallery();
            await DeveloperGallery();
            var appearance=new Settings();appearance.SelectTab(1);
            foreach(var dialog in new Window[] {new Settings(),appearance,new Settings("shortcuts"),new Settings("files"),new Settings("notes"),new ExclusionsDialog(app.Clips.Exclusions.Split(';')),new AssistantOptions(),new AttachmentWindow(0),new WritingWindow(0),new ModelsWindow(),new EngineWindow("AI chat  ·  llama.cpp","",EnginePackages.Llama),new DictationWindow(),new TranslationWindow(0),new SnapWindow("Project brief · Editor"),new GitHubWindow(),new ExtensionsWindow(),new ScriptImport(),new ThemeEditor(new(1,"Dark",new())),new SnippetsWindow(),new ClipboardSettings(),new LinksWindow(),new DeveloperWindow("Format JSON",0) })
            {
                dialog.Owner=this;
                dialog.Show();
                await Task.Delay(200);
                var element=(FrameworkElement)dialog.Content;
                if(element is Control control)control.Background=dialog.Background;
                var bitmap=new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth*2),(int)Math.Ceiling(element.ActualHeight*2),192,192,PixelFormats.Pbgra32);
                if(dialog.AllowsTransparency)
                {
                    var visual=new DrawingVisual();
                    using(var dc=visual.RenderOpen())
                    {
                        var bounds=new Rect(0,0,element.ActualWidth,element.ActualHeight);
                        dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(28,80,100),Color.FromRgb(33,25,44),50),null,bounds);
                        dc.DrawRectangle(new VisualBrush(element),null,bounds);
                    }
                    bitmap.Render(visual);
                }
                else bitmap.Render(element);
                bitmap.Freeze();
                var path=Path.Combine(app.Root,(dialog==appearance?"Appearance":dialog is Settings {CurrentSection:not ("general" or "clips")} tab?"Settings-"+tab.CurrentSection:dialog.GetType().Name)+".png");
                await Task.Run(() =>
                {
                    var encoder=new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var stream=File.Create(path);
                    encoder.Save(stream);
                });
                dialog.Close();
            }
        }
        catch(Exception e) {Environment.ExitCode=1;await File.WriteAllTextAsync(Path.Combine(app.Root,"error.txt"),e.ToString());}
        app.Quit();
    }
    async Task Snapshot(string file)
    {
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var bitmap = new RenderTargetBitmap((int)ActualWidth * 2, (int)(Body.ActualHeight+28) * 2, 192,192,PixelFormats.Pbgra32);
        bitmap.Render(this);
        bitmap.Freeze();
        await Task.Run(() =>
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(app.Root,file));
            encoder.Save(stream);
        });
    }
}
