using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;
using System.Text;
using System.Drawing;
using Microsoft.Win32;

namespace Lumen;

public partial class App : Application
{
    Mutex? instance;
    EventWaitHandle? activate;
    RegisteredWaitHandle? listener;
    MemoryMappedFile? pid;
    Forms.NotifyIcon? tray;
    Icon? mark;
    Apps? apps;
    internal FileService Files = null!;
    internal string IndexState = "";
    internal string[] Roots = [];
    Hotkeys? keys;
    internal int PrimaryId => keys?.FirstId ?? 0;
    HwndSource? source;
    internal Palette Palette = null!;
    internal Entry[] Catalog = [];
    internal Preferences Config = new();
    internal bool Login, Light, Transparency;
    internal string Root = Brand.Home;
    internal string Shortcut = "";
    internal bool Exiting;
    Task writes = Task.CompletedTask;
    public static new App Current => (App)Application.Current;
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Studio.InstallSmoothScroll();
        if (Environment.GetEnvironmentVariable("LUMEN_TEST_HOME") is { Length: > 0 } test) Root = Path.GetFullPath(test);
        string name = @"Local\" + Brand.Name + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Root.ToUpperInvariant())))[..16];
        instance = new Mutex(false, name, out bool first);
        activate = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Show");
        pid = MemoryMappedFile.CreateOrOpen(name + ".Pid", 4);
        using (var map = pid.CreateViewAccessor())
        {
            if (!first)
            {
                int owner = map.ReadInt32(0);
                if (!e.Args.Contains("--hidden"))
                {
                    if (owner > 0) Native.AllowSetForegroundWindow(owner);
                    activate.Set();
                }
                Shutdown();
                return;
            }
            map.Write(0, Environment.ProcessId);
        }
        bool recovered=await Task.Run(() =>
        {
            try { ProfileFiles.RecoverIfNeeded(Root); }
            catch {return false;}
            bool safeMode = e.Args.Contains("--safe-mode");
            Parallel.Invoke(
                LoadPersonalTools,
                LoadModels,
                LoadAssistant,
                () => LoadCommands(safeMode),
                () => Rules=Disk.Load<CloseRule[]>(Path.Combine(Root,"autoquit.json"))??[],
                () => HasWinget=SystemTools.Winget!=null,
                () => Layouts=Disk.Load<Layout[]>(Path.Combine(Root,"layouts.json"))??[],
                () => Events=Disk.Load<Appointment[]>(Path.Combine(Root,"calendar.json")) ?? [],
                () =>
                {
                    Config = Disk.Load<Preferences>(Path.Combine(Root, "settings.json")) ?? new();
                    if(Config.Style==null || !Config.Style.Valid() || !Appearance.Presets.Contains(Config.Theme)) Config=Config with { Style=new(),Theme="Dark" };
                    Roots = Config.Roots ?? (Root == Brand.Home ? FileService.DefaultRoots() : []);
                    Distractions = Config.Distractions ?? "";
                },
                () => Login = Apps.AtLogin(),
                () => Light = Theme.SystemLight(),
                () => Transparency = Glass.EnabledBySystem(),
                () => Catalog = Disk.Load<Entry[]>(Path.Combine(Root, "apps.json")) ?? []
            );
            return true;
        });
        if(!recovered)
        {
            if(Root==Brand.Home)MessageBox.Show("A previous import couldn’t be recovered. Keep the Lumen profile folder intact. Check permissions and disk space before restarting.",Brand.Name,MessageBoxButton.OK,MessageBoxImage.Error);
            Shutdown(1);return;
        }
        Book = new(()=>new Notebook(Root));
        Theme.Apply(Config.Theme, Light);
        Palette = new Palette { Title = Brand.Name };
        MainWindow = Palette;
        nint hwnd = new WindowInteropHelper(Palette).EnsureHandle();
        source = HwndSource.FromHwnd(hwnd);
        source.AddHook(Messages);
        keys = new(hwnd);
        SetupTray();
        ClipboardService = new(Root);
        ClipboardService.RecognitionUnavailable+=()=>Notify("Image saved. Text recognition is unavailable for this image.");
        ClipboardService.Failed += () => Notify("A clipboard item could not be saved.");
        try { ClipboardService.Configure(hwnd, Clips); } catch (Exception e1) { Notify(e1.Message); }
        Files = new(Root);
        Files.Progress += state => Dispatcher.InvokeAsync(() => { IndexState = state; Palette.UpdateStatus(); });
        Files.Changed += () => Dispatcher.InvokeAsync(Palette.RefreshFiles);
        bool fixture = testMode() && e.Args.FirstOrDefault() == "--probe" && e.Args.Length >= 4;
        _ = Files.Configure(Config with { Roots = Roots, Paused = fixture || Config.Paused });
        if (testMode() && (e.Args.Contains("--probe") || e.Args.Contains("--smoke"))) Config=Config with {Shortcut="Ctrl+Alt+Shift+F23"};
        Register();
        try { Auto=new(Rules); } catch(Exception){Notify("Auto quit could not be started.");}
        Schedule();
        PlanDaily();
        listener = ThreadPool.RegisterWaitForSingleObject(activate, (_, _) => Dispatcher.InvokeAsync(() => Palette.Open()), null, -1, false);
        apps = new Apps(Root);
        apps.Changed += list => Dispatcher.InvokeAsync(() => { Catalog = list; if (Config.Bindings.Any(x => x.Value.Shortcut.Length > 0)) Register(); Palette.UpdateResults(); });
        apps.Error += msg => Dispatcher.InvokeAsync(() => Notify(msg));
        if (!fixture) _ = Task.Run(apps.Start);
        SystemEvents.PowerModeChanged += Power;
        SystemEvents.DisplaySettingsChanged += Display;
        SystemEvents.UserPreferenceChanged += Preference;
        if (testMode() && e.Args.Contains("--smoke")) await Palette.Smoke();
        else if (testMode() && e.Args.Contains("--gallery")) await Palette.Gallery();
        else if (testMode() && e.Args.FirstOrDefault() == "--probe") await Palette.Probe(e.Args);
        else if (testMode() && e.Args.Contains("--demo")) await Palette.Demo();
        else if (!e.Args.Contains("--hidden")) Palette.Open();
        bool testMode() => Root != Brand.Home;
    }
    void Power(object sender,PowerModeChangedEventArgs args)
    {
        if (args.Mode == PowerModes.Resume) { Files.Rescan(); apps?.Refresh(); Dispatcher.InvokeAsync(() => { Deliver(); PlanDaily(); }); }
    }
    void Display(object? sender, EventArgs e) => Dispatcher.InvokeAsync(() => { if (Palette.IsVisible) Palette.Position(); });
    int prefVersion;
    async void Preference(object sender, UserPreferenceChangedEventArgs args)
    {
        if (Exiting) return;
        if (args.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Accessibility or UserPreferenceCategory.Color)) return;
        int ticket = Interlocked.Increment(ref prefVersion);
        try
        {
            var light = await Task.Run(Theme.SystemLight);
            var transparency = await Task.Run(Glass.EnabledBySystem);
            if (Exiting || ticket != Volatile.Read(ref prefVersion)) return;
            if (light == Light && transparency == Transparency && !SystemParameters.HighContrast) return;
            await Dispatcher.InvokeAsync(() =>
            {
                if (Exiting) return;
                Light = light;
                Transparency = transparency;
                Theme.Apply(Config.Theme, Light);
                Palette.RefreshAppearance();
                StudioFrame.RefreshAll();
                foreach (Window w in Windows) if (w is ClipWindow clip) clip.RefreshGlass();
            });
        }
        catch { }
    }
    nint Messages(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0x31D && !Exiting) ClipboardService?.Capture();
        if (msg == 0x219 && w is 0x8000 or 0x8004) Files?.Rescan();
        if(msg==0x312 && !Exiting)
        {
            handled=true;
            if(Keyboard.FocusedElement is TextBox{Tag:ShortcutField field,IsKeyboardFocused:true} &&
                Window.GetWindow(field)?.IsActive==true && keys!.Lookup((int)w) is string value)
                field.Capture(value);
            else keys!.Invoke((int)w);
        }
        return 0;
    }
    internal IEnumerable<Entry> Bindable()=>LocalCatalog().Concat(Config.SavedFiles()).Concat(Utilities.Symbols)
        .Concat(Config.Links.Select(l=>l.Build("",Config.Offline)).OfType<Entry>()).Where(x=>x.Actions.Contains(Operation.Edit)).DistinctBy(x=>x.Id);
    internal string? BindingTitle(string id)=>Bindable().FirstOrDefault(e=>e.Id==id)?.Title;
    internal bool Register(string? validating = null)
    {
        keys!.Dispose();
        Shortcut = Hotkeys.Resolve(Config.Shortcut,Config.Hyper);
        if (!keys.Add(Shortcut, Palette.Toggle))
        {
            var preferred = Shortcut;
            Shortcut = preferred != "Ctrl+Alt+Space" && keys.Add("Ctrl+Alt+Space", Palette.Toggle) ? "Ctrl+Alt+Space" : "";
            Notify($"{preferred} is unavailable. " + (Shortcut == "" ? "Open from the tray." : $"Using {Shortcut} for now.") + " Change the shortcut in Settings.");
        }
        bool ok = true;
        if (!Config.Bindings.Values.Any(b => b.Shortcut.Length > 0)) return ok;
        foreach (var item in Bindable())
        {
            var shortcut = Hotkeys.Resolve(Config.For(item).Shortcut,Config.Hyper);
            if (shortcut == "") continue;
            if (!keys.Add(shortcut, () => Palette.Direct(item)))
            {
                if (item.Id == validating) ok = false;
                else Notify($"Shortcut unavailable for {item.Title}.");
            }
        }
        return ok;
    }
    internal void Save()
    {
        var data = Config;
        writes = writes.ContinueWith(_ =>
        {
            try { Disk.Save(Path.Combine(Root, "settings.json"), data); }
            catch (Exception) { Dispatcher.InvokeAsync(() => Notify("Settings could not be saved. Check disk space and permissions.")); }
        }, TaskScheduler.Default);
    }
    internal async void Quit()
    {
        if (Exiting) return;
        if(applying!=null)
        {
            try{await applying;}catch{}
            await System.Windows.Threading.Dispatcher.Yield();
            if(Exiting)return;
        }
        Exiting = true;
        try { await FlushNotes(); } catch { Exiting=false; Notify("Could not save a note. Export it before closing.");return; }
        try
        {
            try { CommandStop.Cancel(); } catch { }
            try { ToolStop.Cancel(); } catch { }
            try { toolAlarm?.Dispose(); } catch { }
            try { Palette.Hide(); } catch { }
            try { keys?.Dispose(); } catch { }
            try { Auto?.Dispose(); } catch { }
            try { guard?.Dispose(); } catch { }
            try { alarm?.Dispose(); } catch { }
            try { if (ClipboardService != null) await ClipboardService.DisposeAsync(); } catch { }
            try { if (Files != null) await Files.DisposeAsync(); } catch { }
            try { await writes; } catch { }
        }
        finally { Shutdown(); }
    }
    void SetupTray()
    {
        using var resource=GetResourceStream(new Uri("Lumen.ico",UriKind.Relative)).Stream;
        mark=new Icon(resource,32,32);
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open " + Brand.Name, null, (_, _) => Palette.Open());
        menu.Items.Add("Settings", null, (_, _) => Palette.Settings());
        menu.Items.Add("Timers and focus",null,(_,_)=>ShowClock());
        var endFocus=menu.Items.Add("End focus",null,(_,_)=>EndFocus());
        menu.Opening+=(_,_)=>endFocus.Visible=ActiveFocus!=null;
        var stopTools=menu.Items.Add("Disable AI tools",null,(_,_)=>ShutOffTools());
        menu.Opening+=(_,_)=>stopTools.Visible=Assistant.Tools;
        menu.Items.Add("Disable extensions",null,(_,_)=>DisableCommands());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => Quit());
        tray = new Forms.NotifyIcon { Text = Brand.Name, Icon = mark, ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (_, a) => { if (a.Button == Forms.MouseButtons.Left) Palette.Toggle(); };
    }
    internal void Notify(string text) => tray?.ShowBalloonTip(3500, Brand.Name, text, Forms.ToolTipIcon.Info);
    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.PowerModeChanged -= Power;
        SystemEvents.DisplaySettingsChanged -= Display;
        SystemEvents.UserPreferenceChanged -= Preference;
        source?.RemoveHook(Messages);
        keys?.Dispose();
        apps?.Dispose();
        Palette?.Release();
        listener?.Unregister(null);
        activate?.Dispose();
        pid?.Dispose();
        instance?.Dispose();
        tray?.ContextMenuStrip?.Dispose();
        tray?.Dispose();
        mark?.Dispose();
        base.OnExit(e);
    }
}
