using System.Globalization;

namespace Lumen.Core;

public record FileQuery(bool Scoped, int Kind, string Name, string Parent, string Extension, long? After, long? Before, bool Recent, bool Valid)
{
    public static FileQuery Parse(string input)
    {
        int kind = -1;
        bool scoped = false, recent = false, valid = input.Length <= 512;
        string ext = "", parent = "";
        long? after = null, before = null;
        List<string> name = [];
        var parts = input.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            string p = parts[i], low = p.ToLowerInvariant();
            if (i == 0 && input.Contains(' ') && low is "file" or "folder")
            {
                kind = low == "folder" ? 1 : 0;
                scoped = true;
            }
            else if (low.StartsWith("ext:")) { ext = low[4..].TrimStart('.'); scoped = true; }
            else if (low.StartsWith("in:")) { parent = p[3..]; scoped = true; }
            else if (low == "recent" && (scoped || i == 0 && parts.Length == 1)) { recent = scoped = true; }
            else if (low.StartsWith("after:") || low.StartsWith("before:") || low.StartsWith("modified:"))
            {
                scoped = true;
                string value = low[(low.IndexOf(':')+1)..];
                if (value == "today") after = new DateTimeOffset(DateTime.Today).ToUnixTimeSeconds();
                else if (value.EndsWith('d') && int.TryParse(value[..^1],out int days) && days is >= 0 and < 50000)
                    after = DateTimeOffset.Now.AddDays(-days).ToUnixTimeSeconds();
                else if (DateTime.TryParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out var date))
                {
                    if (low.StartsWith("before:")) before = new DateTimeOffset(date).ToUnixTimeSeconds();
                    else after = new DateTimeOffset(date).ToUnixTimeSeconds();
                }
                else valid = false;
            }
            else name.Add(p);
        }
        string text = string.Join(" ",name).Replace('/','\\');
        int slash = text.LastIndexOf('\\');
        if (slash >= 0)
        {
            parent = text[..slash];
            text = text[(slash+1)..];
            scoped = true;
        }
        return new(scoped, kind, text, parent.Replace('/','\\'), ext, after,before,recent,valid);
    }
}

public record IndexedPath(string Path, bool Folder, long Modified)
{
    public static Entry Entry(string path, bool folder)
    {
        string id = (folder ? "dir:" : "file:") + path.ToUpperInvariant();
        return new(id,folder ? Kind.Folder : Kind.File,System.IO.Path.GetFileName(path),path,System.IO.Path.GetDirectoryName(path) ?? "",null,"index");
    }
}
