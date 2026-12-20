using System.Diagnostics;
using System.Text.Json;
using System.IO;
using System.IO.Enumeration;
using System.Threading.Channels;
using Lumen.Core;
using Microsoft.Data.Sqlite;

namespace Lumen.Windows;

/// <summary>One writer, one reconfigurable watch session. Full scans reconcile events missed while stopped.</summary>
public sealed class FileService(string home) : IAsyncDisposable
{
    public event Action<string>? Progress;
    public event Action? Changed;
    public volatile FileIndex? Index;
    readonly SemaphoreSlim gate = new(1);
    readonly CancellationTokenSource lifetime = new();
    CancellationTokenSource? session;
    Task worker = Task.CompletedTask;
    Channel<(string Path, bool Recursive)>? updates;
    const string Overflow = "";
    const FileAttributes Skip = FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.System |
        (FileAttributes)0x00400000 | (FileAttributes)0x00040000;
    public static string[] DefaultRoots() => [Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads")];

    public async Task Configure(Preferences config, bool rebuild = false)
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            session?.Cancel();
            await worker.ConfigureAwait(false);
            session?.Dispose();
            if (lifetime.IsCancellationRequested) return;
            session = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            var token = session.Token;
            worker = Task.Run(async () =>
            {
                try
                {
                    Index ??= new FileIndex(Path.Combine(home,"index.db"));
                    if (rebuild) { Index.SetCheckpoint("",null); Index.Remove(null); }
                    if (config.Paused) { Progress?.Invoke("Index paused"); Changed?.Invoke(); return; }
                    await Watch(config,token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException or ArgumentException or InvalidDataException)
                { Progress?.Invoke("Index unavailable · check Settings"); }
            });
        }
        finally { gate.Release(); }
    }

    public void Rescan() => updates?.Writer.TryWrite((Overflow, true));
    async Task Watch(Preferences config,CancellationToken token)
    {
        var index = Index!;
        var roots = (config.Roots ?? DefaultRoots()).Where(p => !string.IsNullOrWhiteSpace(p) && Apps.Local(p))
            .Select(Path.GetFullPath).Select(Path.TrimEndingDirectorySeparator).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var exclude = config.Exclude.Where(p => p.Length > 0).ToArray();
        List<FileSystemWatcher> watchers = [];
        var channel = Channel.CreateBounded<(string Path, bool Recursive)>(new BoundedChannelOptions(4096) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
        updates = channel;
        int overflow = 0;
        void Queue(string path, bool recursive)
        {
            if (!channel.Writer.TryWrite((path, recursive))) Interlocked.Exchange(ref overflow,1);
        }
        void Update(object sender, FileSystemEventArgs e)
        {
            if (e is RenamedEventArgs moved) Queue(moved.OldFullPath, false);
            bool recursive = e.ChangeType is WatcherChangeTypes.Created or WatcherChangeTypes.Renamed;
            Queue(e.FullPath, recursive);
        }
        bool Excluded(string path)
        {
            if (path.Equals(home,StringComparison.OrdinalIgnoreCase) || path.StartsWith(home + "\\",StringComparison.OrdinalIgnoreCase)) return true;
            var fileName = Path.GetFileName(path.AsSpan());
            foreach (string pattern in exclude)
            {
                if (FileSystemName.MatchesSimpleExpression(pattern,fileName,true) ||
                    FileSystemName.MatchesSimpleExpression(pattern,path,true)) return true;
            }
            return false;
        }
        int unavailable = 0;
        void Subscribe()
        {
            foreach (var w in watchers) w.Dispose();
            watchers.Clear();
            unavailable = 0;
            foreach (string root in roots)
            {
                try
                {
                    if (!Directory.Exists(root) || (File.GetAttributes(root) & Skip) != 0) { unavailable++; continue; }
                    var w = new FileSystemWatcher(root) { IncludeSubdirectories = true, InternalBufferSize = 32768,
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Attributes };
                    watchers.Add(w);
                    w.Created += Update;
                    w.Deleted += Update;
                    w.Changed += Update;
                    w.Renamed += Update;
                    w.Error += (_,_) => Queue(Overflow, true);
                    w.EnableRaisingEvents = true;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { unavailable++; }
            }
        }
        long stamp = 0;
        int total = 0;
        var batch = new List<IndexedPath>(2048);
        Stopwatch feedback = Stopwatch.StartNew();
        void Flush()
        {
            if (batch.Count == 0) return;
            index.Put(batch, stamp,token);
            total += batch.Count;
            batch.Clear();
            if (feedback.ElapsedMilliseconds > 750)
            {
                Progress?.Invoke($"Indexing · {total:N0} items");
                Changed?.Invoke();
                feedback.Restart();
            }
        }
        Journal.Snapshot? recording = null;
        bool completeMap = true;
        void Scan(string path,bool includeRoot)
        {
            var stack = new Stack<string>();
            stack.Push(path);
            var enumOptions = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = Skip };
            while (stack.TryPop(out string? folder))
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if (!Directory.Exists(folder)) continue;
                    var attrs = File.GetAttributes(folder);
                    if ((attrs & Skip) != 0 || Excluded(folder)) continue;
                    if (recording != null)
                    {
                        var id = Journal.DirectoryId(folder);
                        if (id == 0 || recording.Directories.Count > 100000) completeMap = false;
                        else recording.Directories.Add(id);
                    }
                    if (includeRoot && folder == path) batch.Add(new(folder,true,new DateTimeOffset(Directory.GetLastWriteTimeUtc(folder)).ToUnixTimeSeconds()));
                    var entries = new FileSystemEnumerable<IndexedPath>(folder, (ref FileSystemEntry entry) =>
                        new IndexedPath(entry.ToFullPath(), entry.IsDirectory, entry.LastWriteTimeUtc.ToUnixTimeSeconds()), enumOptions)
                    {
                        ShouldIncludePredicate = (ref FileSystemEntry entry) => (entry.Attributes & Skip) == 0
                    };
                    foreach (var item in entries)
                    {
                        token.ThrowIfCancellationRequested();
                        if (Excluded(item.Path)) continue;
                        if (item.Folder) stack.Push(item.Path);
                        batch.Add(item);
                        if (batch.Count >= 2048) Flush();
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { unavailable++; }
            }
        }
        string profile = JsonSerializer.Serialize(new { roots,exclude });
        void Full(bool force = false)
        {
            Subscribe();
            stamp = DateTime.UtcNow.Ticks;
            total = 0;
            Progress?.Invoke("Indexing files");
            Dictionary<string,Journal.Snapshot> prior = [], current = [];
            if (config.Journal && !force && index.Checkpoint(profile) is string json)
                try { prior = JsonSerializer.Deserialize<Dictionary<string,Journal.Snapshot>>(json) ?? []; }
                catch (JsonException) { }
            index.SetCheckpoint("",null);
            bool partial = prior.Count > 0;
            foreach (var root in roots)
            {
                token.ThrowIfCancellationRequested();
                var journal = config.Journal ? Journal.Read(root) : null;
                if (journal != null && prior.TryGetValue(root,out var previous) && Journal.Unchanged(journal,previous,token))
                {
                    current[root] = journal with { Directories = previous.Directories };
                    continue;
                }
                completeMap = true;
                recording = journal;
                Scan(root,false);
                recording = null;
                Flush();
                token.ThrowIfCancellationRequested();
                if (partial) index.Remove(root,stamp);
                if (journal != null && completeMap) current[root] = journal;
            }
            if (!partial) index.Remove(null,stamp);
            if (current.Count > 0 && unavailable == 0) index.SetCheckpoint(profile,JsonSerializer.Serialize(current));
            Progress?.Invoke(unavailable > 0 ? "Some folders unavailable" : "");
            Changed?.Invoke();
        }
        try
        {
            Full();
            while (await channel.Reader.WaitToReadAsync(token).ConfigureAwait(false))
            {
                await Task.Delay(65,token).ConfigureAwait(false);
                var paths = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                while (paths.Count < 4096 && channel.Reader.TryRead(out var ev))
                {
                    paths[ev.Path] = paths.TryGetValue(ev.Path, out bool prev) ? prev || ev.Recursive : ev.Recursive;
                }
                if (Interlocked.Exchange(ref overflow,0) != 0 || paths.ContainsKey(Overflow))
                {
                    Full(true);
                    continue;
                }
                foreach (var (path, recursive) in paths)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        if (Excluded(path)) continue;
                        bool skip = false;
                        for (string? p = Path.GetDirectoryName(path); p != null && !roots.Contains(p,StringComparer.OrdinalIgnoreCase); p = Path.GetDirectoryName(p))
                            if (Excluded(p) || Directory.Exists(p) && (File.GetAttributes(p) & Skip) != 0) { skip = true; break; }
                        if (skip) continue;
                        if (!Path.Exists(path) || (File.GetAttributes(path) & Skip) != 0) index.Remove(path);
                        else if (Directory.Exists(path))
                        {
                            if (recursive) Scan(path,true);
                            else batch.Add(new(path,true,new DateTimeOffset(Directory.GetLastWriteTimeUtc(path)).ToUnixTimeSeconds()));
                        }
                        else batch.Add(new(path,false,new DateTimeOffset(File.GetLastWriteTimeUtc(path)).ToUnixTimeSeconds()));
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { index.Remove(path); }
                }
                Flush();
                Changed?.Invoke();
            }
        }
        finally
        {
            updates = null;
            foreach (var watcher in watchers) watcher.Dispose();
        }
    }
    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel();
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await worker.ConfigureAwait(false);
            session?.Dispose();
            await Task.Run(() => Index?.Dispose()).ConfigureAwait(false);
            Index = null;
        }
        finally { gate.Release(); }
    }
}
