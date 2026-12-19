using System.Runtime.InteropServices;
using System.Windows.Documents;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Automation.Peers;
using System.Windows.Automation;

namespace Lumen;

public partial class Palette : Window
{
    readonly App app = App.Current;
    readonly Sta icons = new("Shell icons");
    readonly Lazy<Sta> actionsHost = new(() => new("Shell actions"));
    Sta actions => actionsHost.Value;
    readonly Dictionary<string, BitmapSource> cache = new();
    readonly HashSet<string> pendingIcons = [];
    nint previous;
    bool modal, editing, composing, executing, manual;
    long generation;
    long lastEditStamp;
    string lastQuery = "";
    CancellationTokenSource search = new();
    Row? actionTarget;
    ActionShelf? paletteActions;
    string? restoreId;
    readonly System.Collections.ObjectModel.ObservableCollection<ResultSlot> slots=new();
    Row? selected => (Results.SelectedItem as ResultSlot)?.Current;
    IEnumerable<Row> Rows => slots.Select(x=>x.Current);
    Row? pressed;
    double topOffset;
    public Palette()
    {
        InitializeComponent();
        Results.ItemsSource=slots;
        widgetTimer.Tick+=(_,_)=>UpdateWidgets();
        app.AgendaChanged+=UpdateWidgets;
        IsVisibleChanged+=(_,_)=>UpdateWidgets();
        IsVisibleChanged+=(_,_)=> { if (!IsVisible)glass?.Hide(); };
        LocationChanged+=(_,_)=>{ if(IsVisible)glass?.Show(); };
        DpiChanged+=(_,_)=>Dispatcher.InvokeAsync(()=>{ if(IsVisible){ Fit(Results.Items.Count,Rows.Take(lines).Count(r=>r.Section!="")); glass?.Show(); } });
        TextCompositionManager.AddPreviewTextInputStartHandler(Input, (_, _) => composing = true);
        TextCompositionManager.AddPreviewTextInputHandler(Input, (_, _) => composing = false);
        Input.LostKeyboardFocus += (_, _) => composing = false;
        Results.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) => {topOffset=e.VerticalOffset;FetchIcons();}));
    }
    public void Toggle() { if (modal) return; if (IsVisible) Dismiss(true); else Open(); }
    Entry[]? warmCatalog, warmEmptyCatalog;
    Preferences? warmPreferences, warmEmptyPreferences;
    Match[]? warmEmptyRows;
    double warmWidth;
    internal Action<string>? Stage;
    public void Open()
    {
        if (modal || app.Exiting) return;
        if (!IsVisible)
        {
            previous = Native.GetForegroundWindow();
            Stage?.Invoke("start");
            Position();
            ApplyShadow();
            Stage?.Invoke("position");
            editing = true;
            actionTarget = null;
            restoreId = null;
            Input.Clear();
            editing = false;
            Prompt.Text = "Search apps and commands…";
            var snap = app.SearchSnapshot();
            if (warmCatalog == snap && warmPreferences == app.Config && Width == warmWidth && Results.SelectedIndex == 0)
            {
                search = new();
                Fit(Results.Items.Count, Rows.Take(lines).Count(row=>row.Section!=""));
                UpdateStatus(false);
                ready=generation;
                FetchIcons();
            }
            else if (warmEmptyRows != null && warmEmptyCatalog == snap && warmEmptyPreferences == app.Config)
            {
                search = new();
                var current = ++generation;
                Prompt.Visibility = Visibility.Visible;
                warmCatalog = snap;
                warmPreferences = app.Config;
                warmWidth = Width;
                UpdateStatus(false);
                ShowRows(warmEmptyRows);
                completeGeneration = current;
            }
            else UpdateResults(true);
            Stage?.Invoke("results");
            Show();
            glass?.Show();
            Stage?.Invoke("show");
        }
        Native.SetForegroundWindow(new WindowInteropHelper(this).Handle);
        Activate();
        Keyboard.Focus(Input);
        Input.Focus();
        Stage?.Invoke("focus");
    }
    public void Position()
    {
        nint monitor = Native.MonitorFromWindow(previous, 2);
        var info = new Native.Monitor { Size = Marshal.SizeOf<Native.Monitor>() };
        if (!Native.GetMonitorInfo(monitor, ref info)) return;
        double scale = Native.GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
        var work = info.Work;
        int w = work.Right - work.Left, h = work.Bottom - work.Top;
        Width = Math.Min(708, w / scale);
        int rowHeight=Theme.Current.RowHeight;
        var extra=WidgetHeight;
        lines = (int)Math.Clamp(Math.Floor((h / scale - 191 - extra) / rowHeight), 1, 8);
        Results.MaxHeight = lines*rowHeight+56;
        Height = 134 + Results.MaxHeight + extra;
        int x = work.Left + (int)((w - Width * scale) / 2);
        int y = work.Top + (int)Math.Max(0, Math.Min(h * Theme.Current.Position / 100.0, h - (Results.MaxHeight + 135 + extra) * scale));
        Studio.PositionPhysical(this, x, y, scale);
    }
    void Dismiss(bool restore)
    {
        if(paletteActions?.Opened==true)paletteActions.Hide(false);
        generation++;
        search.Cancel();
        Hide();
        if (restore && Native.IsWindow(previous)) Native.SetForegroundWindow(previous);
        if (!app.Exiting) _ = Dispatcher.InvokeAsync(PrewarmEmpty, DispatcherPriority.Background);
    }
    void PrewarmEmpty()
    {
        if (IsVisible || modal || app.Exiting) return;
        var snap = app.SearchSnapshot();
        var prefs = app.Config;
        if (warmEmptyCatalog == snap && warmEmptyPreferences == prefs && warmEmptyRows != null) return;
        _ = Task.Run(() =>
        {
            var rows = Search.Rank(snap.Concat(Utilities.Symbols).Concat(prefs.Links.Select(l => l.Build("", prefs.Offline)).OfType<Entry>()), "", prefs, default, 12);
            Dispatcher.InvokeAsync(() =>
            {
                if (app.Exiting) return;
                if (app.SearchSnapshot() == snap && app.Config == prefs)
                {
                    warmEmptyCatalog = snap;
                    warmEmptyPreferences = prefs;
                    warmEmptyRows = rows;
                }
            }, DispatcherPriority.Background);
        });
    }
    void OnBlur(object? sender, EventArgs e) { if (IsVisible && !modal && !app.Exiting && !measuringVisible) Dismiss(false); }
    void OnClose(object? sender, System.ComponentModel.CancelEventArgs e) { if (!app.Exiting) { e.Cancel = true; Dismiss(true); } }
    void OnEdit(object sender, TextChangedEventArgs e)
    {
        if (!editing && IsVisible){if(WidgetStrip.IsVisible && Input.Text.Length>0)UpdateWidgets();UpdateResults();}
    }
    long ready, completeGeneration;
    int lines=8;
    Glass? glass;
    bool? usingGlass;
    void ActionsClick(object sender,MouseButtonEventArgs e) { e.Handled=true;Actions(); }
    void Fit(int count,int sections=0)
    {
        UpdateWidgets();
        Body.Height = 106 + (WidgetStrip.Visibility==Visibility.Visible?64:0) + Math.Clamp(count,1,lines)*Theme.Current.RowHeight + sections*28;
        glass??=new(new WindowInteropHelper(this).Handle);
        bool enabled=Theme.Current.Glass && app.Transparency && !SystemParameters.HighContrast && !SystemParameters.IsRemoteSession;
        double scale=VisualTreeHelper.GetDpi(this).DpiScaleX;
        int Px(double n)=>(int)Math.Round(n*scale);
        bool frosted=glass.Apply(enabled,Px(Width-28),Px(Body.Height),Px(14),Px(16));
        if(usingGlass!=frosted)
        {
            Surface.SetResourceReference(BackgroundProperty,frosted?"SurfaceBrush":"Panel");
            usingGlass=frosted;
        }
        HotkeyBadge.Visibility = Width>500 && Input.Text.Length==0 && actionTarget==null && app.Shortcut!="" ? Visibility.Visible : Visibility.Collapsed;
        if(HotkeyBadge.IsVisible || Input.Text.Length==0) HotkeyText.Text = app.Shortcut.Replace("+"," + ");
    }
    internal void UpdateStatus(bool? scoped = null)
    {
        if (actionTarget != null) return;
        Status.Text = app.IndexState != "" ? app.IndexState : Input.Text.Trim().Length == 0 ? Brand.Name : (scoped ?? FileQuery.Parse(Input.Text).Scoped) ? "Files" : Brand.Name;
    }
    internal void RefreshFiles()
    {
        if (IsVisible && actionTarget == null && !modal && !app.Exiting && Input.Text.Trim().Length > 0)
            UpdateResults(refresh:true);
    }
    public async void UpdateResults(bool opening = false, bool refresh = false)
    {
        if (!opening && (!IsVisible || modal || paletteActions?.Opened==true)) return;
        var oldSearch = search;
        search = new();
        try { oldSearch.Cancel(); } catch { }
        var token = search.Token;
        var current = ++generation;
        ready=-1;
        if (!refresh) manual = false;
        else restoreId = selected?.Item.Id;
        string q = Input.Text.Trim();
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        bool typingBurst = !opening && !refresh && q.Length > 1 && lastQuery.Length > 0 &&
            (q.StartsWith(lastQuery, StringComparison.OrdinalIgnoreCase) || lastQuery.StartsWith(q, StringComparison.OrdinalIgnoreCase)) &&
            System.Diagnostics.Stopwatch.GetElapsedTime(lastEditStamp, now).TotalMilliseconds < 120;
        lastEditStamp = now;
        lastQuery = q;
        Prompt.Visibility = Input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        warmCatalog = q.Length == 0 ? app.SearchSnapshot() : null;
        warmPreferences = app.Config;
        warmWidth = Width;
        Empty.Text="No matches. Try a shorter name.";
        if (app.Config.Browser && Companion.Parse(Input.Text,out var scope,out var terms))
        {
            ready=-1;
            slots.Clear();
            Status.Text="Browser";
            Empty.Text="Connecting to companion…";
            Empty.Visibility=Visibility.Visible;
            try
            {
                if (!opening && !refresh) await Task.Delay(80, token);
                var browser=await Companion.Query(scope,terms,null,token);
                if(generation!=current || token.IsCancellationRequested)return;
                Empty.Text="No matching browser items.";
                ShowRows(browser);
            }
            catch(OperationCanceledException) { return; }
            catch(Exception e)
            {
                if(generation!=current || token.IsCancellationRequested)return;
                Empty.Text=e is InvalidOperationException ? e.Message:"Open the browser companion and reconnect.";
                ShowRows([]);
            }
            return;
        }
        var files = FileQuery.Parse(Input.Text);
        var items = app.SearchSnapshot();
        var snippets = app.Snippets;
        var prefs = app.Config;
        UpdateStatus(files.Scoped);
        try
        {
            if (q.Length == 0)
            {
                var emptyRows = Search.Rank(items.Concat(Utilities.Symbols).Concat(prefs.Links.Select(l=>l.Build("",prefs.Offline)).OfType<Entry>()), "", prefs, token, 12);
                warmEmptyCatalog = items;
                warmEmptyPreferences = prefs;
                warmEmptyRows = emptyRows;
                ShowRows(emptyRows);
                return;
            }
            var index = app.Files.Index;
            bool capture = q.StartsWith("note ",StringComparison.OrdinalIgnoreCase) || q.StartsWith("ai ",StringComparison.OrdinalIgnoreCase);
            bool symbols = Input.Text.StartsWith("emoji ",StringComparison.OrdinalIgnoreCase) || Input.Text.StartsWith("symbol ",StringComparison.OrdinalIgnoreCase);
            if (symbols) q = Input.Text;
            var fileTask = symbols || capture || index==null ? Task.FromResult(new Batch(current,[])) : Task.Run(async () =>
            {
                if (typingBurst) await Task.Delay(25, token);
                try { return new Batch(current,index.Query(files,prefs,token)); }
                catch (Microsoft.Data.Sqlite.SqliteException) { return new Batch(current,[]); }
            },token);
            var batch = files.Scoped && !capture ? new Batch(current, []) :
                await Task.Run(() => new Batch(current,LocalResults(items,q,prefs,snippets,token)),token);
            if (batch.Generation != generation || token.IsCancellationRequested) return;
            if (!fileTask.IsCompleted && !typingBurst && batch.Rows.Count > 0 && !refresh && batch.Rows[0].Score >= 1000)
                await Task.WhenAny(fileTask, Task.Delay(8, token));
            if (generation != current || token.IsCancellationRequested) return;
            bool early = !fileTask.IsCompleted && batch.Rows.Count > 0 && !refresh && batch.Rows[0].Score >= 1000;
            if (early) ShowRows(batch.Rows);
            var matches = await fileTask;
            if (matches.Generation != generation || token.IsCancellationRequested) return;
            if (batch.Rows.FirstOrDefault()?.Item.Type == Kind.Answer || Input.Text.StartsWith("emoji ",StringComparison.OrdinalIgnoreCase) || Input.Text.StartsWith("symbol ",StringComparison.OrdinalIgnoreCase))
                matches = new Batch(current, []);
            Stage?.Invoke("merged");
            if (!early || matches.Rows.Count > 0) ShowRows(Search.Merge(batch.Rows.Concat(matches.Rows)));
            completeGeneration=current;
            Stage?.Invoke("bound");
        }
        catch (OperationCanceledException) { }
        catch (Exception) { if (generation == current && !token.IsCancellationRequested) ShowRows([]); }
    }
    void ShowRows(IEnumerable<Match> rows)
    {
        var id = restoreId ?? (manual ? selected?.Item.Id : null);
        restoreId = null;
        var list = rows.Select(x =>
        {
            var b=app.Config.Bindings.GetValueOrDefault(x.Item.Id);
            return new Row(x,b?.Pinned==true,Width) { Alias=b?.Alias??"",Shortcut=b?.Shortcut??"" };
        }).ToArray();
        if(list.Length>0 && Input.Text.Length==0)
        {
            int pins=Array.FindIndex(list,x=>x.Star=="");
            if(pins!=0) list[0].Section="Favorites";
            if(pins>=0)list[pins].Section="Suggestions";
        }
        Stage?.Invoke("rows");
        Fit(list.Length,list.Take(lines).Count(x=>x.Section!=""));
        Stage?.Invoke("fit");
        // Rebinding ItemsSource discards all realized controls on every keystroke.
        // Replace data in place and let the virtualizing panel recycle the tail.
        var previousIndex=Results.SelectedIndex;
        bool resetScroll=previousIndex>0 || topOffset>0;
        while(slots.Count>list.Length)slots.RemoveAt(slots.Count-1);
        for(int i=0;i<list.Length;i++)
        {
            if(i<slots.Count)slots[i].Replace(list[i]);
            else slots.Add(new(list[i]));
        }
        Results.SelectedIndex = list.Length == 0 ? -1 : Math.Max(0, Array.FindIndex(list, x => x.Item.Id == id));
        ready=generation;
        if (selected!=null && (resetScroll || Results.SelectedIndex>0)) Results.ScrollIntoView(Results.SelectedItem);
        Empty.Visibility = list.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if(Results.SelectedIndex==previousIndex) OnSelection(null,null);
        FetchIcons();

    }
    async void FetchIcons()
    {
        if (search.IsCancellationRequested || !Theme.Current.Icons) return;
        long current = generation;
        var token = search.Token;
        int size = (int)Math.Ceiling(21 * VisualTreeHelper.GetDpi(this).DpiScaleX);
        // Scrolling and the initial results pass can overlap while a Shell icon is loading.
        var visible=Rows.Select((row,index)=>(row,index))
            .Where(pair=>pair.row.Image==null && pair.row.Item.Icon!=null && pair.row.Op==null &&
                (pair.index<9 || Results.ItemContainerGenerator.ContainerFromIndex(pair.index)!=null))
            .Select(pair=>pair.row).ToArray();
        foreach (var row in visible)
        {
            if (row.Image != null || row.Op != null || row.Item.Icon is not string path) continue;
            string key = size + "|" + path;
            if (!cache.TryGetValue(key, out var icon))
            {
                if (!pendingIcons.Add(key)) continue;
                try { icon = await icons.Run(() => Native.Icon(path, size), token); }
                catch (Exception) { if (token.IsCancellationRequested) return; continue; }
                finally { pendingIcons.Remove(key); }
                if (generation != current || token.IsCancellationRequested) return;
                if (icon == null) continue;
                if (cache.Count >= 128) cache.Remove(cache.Keys.First());
                cache[key] = icon;
            }
            row.SetImage(icon);
        }
    }
    void OnSelection(object? sender, SelectionChangedEventArgs? e)
    {
        PreviewHint.Visibility=selected?.Item.Type==Kind.File && actionTarget==null && Width>525 ? Visibility.Visible:Visibility.Collapsed;
        Primary.Text = selected==null ? "" : selected.Op!=null ? "Choose" : selected.Item.Type switch
        {
            Kind.App when Width>480 => "Open Application", Kind.Command when Width>480 && selected.Item.Id!="settings" => "Run Command",
            Kind.File when Width>560 => "Open File", _=>Label(selected.Item.Actions[0],selected.Item)
        };
        ActionHint.Visibility = selected != null && actionTarget == null && selected.Item.Actions.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        EnterCap.Visibility = selected == null ? Visibility.Collapsed : Visibility.Visible;
        if (selected != null)
        {
            if (manual && Theme.Current.Motion && SystemParameters.ClientAreaAnimation)
                Primary.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(.65,1,TimeSpan.FromMilliseconds(75)));
            AutomationProperties.SetHelpText(Input, selected.Accessible);
            if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            {
                LiveSelection.Text = selected.Accessible;
                UIElementAutomationPeer.CreatePeerForElement(LiveSelection)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        }
    }
    async void OnKey(object sender, KeyEventArgs e)
    {
        if (paletteActions?.Opened==true || composing || e.Key == Key.ImeProcessed) return;
        var mods = Keyboard.Modifiers;
        if (mods==(ModifierKeys.Control|ModifierKeys.Shift) && e.Key==Key.OemComma)
        {
            e.Handled=true;
            string page=selected?.Item.Id switch
            {
                "clips" or "sequence" or "sequence-reset"=>"clips",
                "daily" or "new-note" or "notes"=>"notes","snippets" or "links"=>"text",
                "data"=>"data","usage"=>"privacy","updates" or "settings"=>"general",
                "models" or "chat" or "ai-settings" or "ai-tools" or "dictation" or "translate"=>"models",
                "extensions" or "run-command"=>"extensions","folders"=>"files",
                _=>selected?.Item.Type is Kind.File or Kind.Folder?"files":"shortcuts"
            };
            Settings(page,page=="shortcuts"?selected?.Item.Id:null);return;
        }
        if (mods == ModifierKeys.Control)
        {
            if (e.Key == Key.K) { e.Handled=true;if(!e.IsRepeat)Actions();return; }
            if(e.Key==Key.OemPeriod && selected is Row item && item.Item.Actions.Contains(Operation.Pin))
            {e.Handled=true;if(!e.IsRepeat)await Execute(new Row(item.Match,false,Width,"Pin",Operation.Pin));return;}
            if (e.Key == Key.C && Input.SelectionLength == 0 && selected?.Item.Actions.Contains(Operation.CopyPath) == true)
            {
                e.Handled = true;
                await Execute(new Row(selected.Match,false,Width,"Copy path", Operation.CopyPath));
            }
            if (e.Key == Key.OemComma) { e.Handled = true; Settings(); }
            if (e.Key is Key.Home or Key.End && Results.Items.Count > 0)
            {
                e.Handled = true;
                manual = true;
                Results.SelectedIndex = e.Key == Key.Home ? 0 : Results.Items.Count - 1;
                Results.ScrollIntoView(Results.SelectedItem);
                return;
            }
            if (e.Key is >= Key.D1 and <= Key.D9)
            {
                e.Handled = true;
                var visible = slots.Where(x => Results.ItemContainerGenerator.ContainerFromItem(x) is ListBoxItem c &&
                    c.TranslatePoint(new(), Results).Y >= 0 && c.TranslatePoint(new(), Results).Y < Results.ActualHeight).ToArray();
                if (visible.ElementAtOrDefault(e.Key - Key.D1) is ResultSlot slot) await Execute(slot.Current);
            }
            return;
        }
        if (mods != ModifierKeys.None) return;
        if (e.Key == Key.Space && app.Config.Expand && actionTarget == null && Input.Text.StartsWith('!') && !e.IsRepeat &&
            app.Snippets.FirstOrDefault(s=>s.Alias.Equals(Input.Text,StringComparison.OrdinalIgnoreCase)) is Snippet snippet)
        {
            e.Handled=true;
            await Insert(snippet,false);
            return;
        }
        switch (e.Key)
        {
            case Key.F3:
                if (selected?.Item.Type == Kind.File && ready == generation)
                {
                    e.Handled=true;
                    Own(new PreviewWindow(selected.Item.Target));
                }
                break;
            case Key.Up: case Key.Down:
                e.Handled = true;
                if (Results.Items.Count == 0) return;
                manual = true;
                Results.SelectedIndex = (Results.SelectedIndex + (e.Key == Key.Down ? 1 : -1) + Results.Items.Count) % Results.Items.Count;
                Results.ScrollIntoView(Results.SelectedItem);
                break;
            case Key.PageUp: case Key.PageDown:
                e.Handled = true;
                if (Results.Items.Count == 0) return;
                manual = true;
                Results.SelectedIndex = Math.Clamp(Results.SelectedIndex + (e.Key == Key.PageDown ? Math.Max(1, lines - 1) : -Math.Max(1, lines - 1)), 0, Results.Items.Count - 1);
                Results.ScrollIntoView(Results.SelectedItem);
                break;
            case Key.Escape: e.Handled = true; if (actionTarget != null) Back(); else Dismiss(true); break;
            case Key.Enter:
                if (Keyboard.FocusedElement is Button focused && focused != Gear) return;
                e.Handled = true; if (selected != null && !e.IsRepeat) await Execute(selected); break;
        }
    }
    void ArmPick(object sender, MouseButtonEventArgs e)
    {
        pressed=ready==generation ? (((ListBoxItem)sender).DataContext as ResultSlot)?.Current : null;
    }
    async void Pick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var click=pressed;
        pressed=null;
        if (click!=null && ((ListBoxItem)sender).DataContext is ResultSlot slot && ReferenceEquals(click,slot.Current))
            await Execute(click);
    }
    void SettingsClick(object sender, RoutedEventArgs e) => Settings();
    public void Settings(string page="general",string? itemId=null)
    {
        if (modal) return;
        bool restore=IsVisible;
        modal = true;
        try
        {
            if(restore)Hide();
            var window = new Settings(page,itemId) { Topmost = true };
            window.ShowDialog();
            warmCatalog=null;
        }
        finally
        {
            modal=false;
            if(restore && !app.Exiting)
            {
                Position();Show();Activate();Input.Focus();UpdateResults();glass?.Show();
            }
        }
    }
    public void Release()
    {
        search.Cancel();
        glass?.Dispose();
        icons.Dispose();
        if (actionsHost.IsValueCreated) actionsHost.Value.Dispose();
    }
}
