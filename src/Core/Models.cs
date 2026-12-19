using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumen.Core;

public static class Brand
{
    public const string Name = "Lumen";
    public static string Home => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Name);
}

public enum Kind { App, File, Folder, Command, Answer, Symbol, Link, Note, Clip, Snippet, Window, Process }
public enum Operation { Open, Reveal, CopyPath, Pin, Edit, Elevate, CopyFile, Properties, Copy, Execute, Paste, Remove, Preview }
public record Entry(string Id, Kind Type, string Title, string Target, string Subtitle = "", string? Icon = null, string Source = "local", string? Resolved = null)
{
    static readonly Operation[] ActExecute = [Operation.Execute];
    static readonly Operation[] ActSnippet = [Operation.Paste, Operation.Copy, Operation.Pin, Operation.Edit];
    static readonly Operation[] ActAnswer = [Operation.Copy];
    static readonly Operation[] ActSymbol = [Operation.Copy, Operation.Pin, Operation.Edit];
    static readonly Operation[] ActOpen = [Operation.Open];
    static readonly Operation[] ActWebLink = [Operation.Open, Operation.CopyPath];
    static readonly Operation[] ActLink = [Operation.Open, Operation.CopyPath, Operation.Pin, Operation.Edit];
    static readonly Operation[] ActPackage = [Operation.Open, Operation.Pin, Operation.Edit];
    static readonly Operation[] ActApp = [Operation.Open, Operation.Reveal, Operation.CopyPath, Operation.Pin, Operation.Edit, Operation.Elevate];
    static readonly Operation[] ActFile = [Operation.Open, Operation.Preview, Operation.Reveal, Operation.CopyFile, Operation.CopyPath, Operation.Properties, Operation.Pin, Operation.Edit];
    static readonly Operation[] ActFolder = [Operation.Open, Operation.Reveal, Operation.CopyFile, Operation.CopyPath, Operation.Properties, Operation.Pin, Operation.Edit];
    static readonly Operation[] ActCommand = [Operation.Execute, Operation.Pin, Operation.Edit];

    Lexeme? key;
    [JsonIgnore] public Lexeme Key => key ??= new(Title);
    [JsonIgnore] public Operation[] Actions => Type switch
    {
        Kind.Command when Id is "start-timer" or "kill" or "ai-prompt" => ActExecute,
        Kind.Note => ActExecute,
        Kind.Snippet => ActSnippet,
        Kind.Answer => ActAnswer,
        Kind.Symbol => ActSymbol,
        Kind.Link when Source.StartsWith("browser:") => ActOpen,
        Kind.Link when Source == "web" => ActWebLink,
        Kind.Link => ActLink,
        Kind.App when Source == "package" => ActPackage,
        Kind.App => ActApp,
        Kind.File => ActFile,
        Kind.Folder => ActFolder,
        _ => ActCommand
    };
}
public record Match(Entry Item, int Score, int[] Hits);
public record Batch(long Generation, IReadOnlyList<Match> Rows);
public record Binding(string Alias = "", string Shortcut = "", bool Pinned = false, int Count = 0, long Last = 0, string? File = null);
public record Preferences
{
    public Appearance Style { get; init; } = new();
    public bool AgendaWidget { get; init; }
    public bool ClockWidget { get; init; }
    public bool Browser { get; init; }
    public string Hyper { get; init; }="Off";
    public bool Expand { get; init; }
    public int NoteSize { get; init; } = 15;
    public bool NoteTop { get; init; } = true;
    public bool NotePreview { get; init; } = true;
    public bool NoteSpelling { get; init; }
    public Rates? Rates { get; init; }
    public Link[] Links { get; init; } = [];
    public string[]? Roots { get; init; }
    public string[] Exclude { get; init; } = [".git","node_modules","$RECYCLE.BIN","System Volume Information","*.tmp"];
    public bool Paused { get; init; }
    public bool Journal { get; init; }
    public string Shortcut { get; init; } = "Alt+Space";
    public string Theme { get; init; } = "Dark";
    public bool Personalize { get; init; } = true;
    public bool Offline { get; init; } = true;
    public string Distractions { get; init; } = "";
    public Dictionary<string, Binding> Bindings { get; init; } = new();
    public Preferences Update(Entry entry, Binding binding)
    {
        var map = new Dictionary<string, Binding>(Bindings);
        if (entry.Type is Kind.File or Kind.Folder)
            binding = binding with { File = binding.Pinned || binding.Shortcut != "" || binding.Alias != "" || binding.Count > 0 ? entry.Target : null };
        if (binding == new Binding()) map.Remove(entry.Id);
        else map[entry.Id] = binding;
        return this with { Bindings = map };
    }
    public IEnumerable<Entry> SavedFiles() => Bindings.Where(p => p.Value.File != null)
        .Select(p => IndexedPath.Entry(p.Value.File!,p.Key.StartsWith("dir:",StringComparison.Ordinal)));
    public Preferences Success(Entry entry, long time)
    {
        // Dynamic prompts, clipboard items, note bodies and online queries never become usage records.
        if (!Personalize || entry.Type is Kind.Note or Kind.Clip or Kind.Answer or Kind.Process or Kind.Snippet ||
            entry.Id is "ai-prompt" or "kill" or "start-timer" || entry.Source=="web" || entry.Source.StartsWith("browser:")) return this;
        var old = For(entry);
        return Update(entry, old with { Count = Math.Min(old.Count, 9999) + 1, Last = time });
    }
    public Preferences ClearUsage() => this with { Bindings = Bindings.Where(x => x.Value.Pinned || x.Value.Alias != "" || x.Value.Shortcut != "")
        .ToDictionary(x => x.Key,x => x.Value with { Count = 0, Last = 0 }) };
    public Binding For(Entry entry) => Bindings.GetValueOrDefault(entry.Id) ?? new();
}

public static class Disk
{
    static readonly JsonSerializerOptions Format = new() { WriteIndented = true };
    public static T? Load<T>(string file,bool allowBackup=true) where T : class
    {
        foreach (var path in allowBackup ? new[] { file, file + ".bak" } : new[] { file })
            try { if (File.Exists(path) && JsonSerializer.Deserialize<T>(File.ReadAllBytes(path), Format) is T value) return value; }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { }
        return null;
    }
    public static void Save<T>(string file, T data, bool backup = true)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, data, Format);
                stream.Flush(true);
            }
            if (backup && File.Exists(file)) File.Replace(temp, file, file + ".bak");
            else File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }
}

