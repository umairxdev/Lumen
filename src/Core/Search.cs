using System.Globalization;
using System.Text;

namespace Lumen.Core;

public sealed class Lexeme
{
    public string Text { get; }
    public string Initials { get; }
    public int[] Map { get; }
    public int[] Starts { get; }
    public Lexeme(string value)
    {
        var text = new StringBuilder(value.Length);
        var initials = new StringBuilder();
        List<int> positions = [], starts = [];
        bool start = true, lower = false;
        for (int i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (!char.IsLetterOrDigit(c) && !char.IsSurrogate(c)) { start = true; lower = false; continue; }
            var normalized = char.ToUpperInvariant(c);
            if (normalized is >= '\u00C0' and <= '\u024F') normalized = normalized.ToString().Normalize(NormalizationForm.FormD)[0];
            if (start || lower && char.IsUpper(c))
            {
                starts.Add(text.Length);
                initials.Append(normalized);
            }
            positions.Add(i);
            text.Append(normalized);
            start = false;
            lower = char.IsLower(c);
        }
        if (text.Length == 0)
        {
            text.Append(value.ToUpperInvariant());
            positions.AddRange(Enumerable.Range(0,value.Length));
        }
        Text = text.ToString();
        Map = positions.ToArray();
        Starts = starts.ToArray();
        Initials = initials.ToString();
    }
}

public static class Search
{
    public static Match[] Rank(IEnumerable<Entry> source, string query, Preferences prefs, CancellationToken token, int limit = 48)
    {
        var needle = new Lexeme(query.Trim()).Text;
        var queue = new PriorityQueue<Match, int>();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        foreach (var e in source)
        {
            token.ThrowIfCancellationRequested();
            var setting = prefs.Bindings.GetValueOrDefault(e.Id);
            int score = 0;
            int matchKind = 0, matchPos = 0;
            if (needle.Length > 0)
            {
                if (needle.Length > 512) continue;
                if (setting?.Alias is { Length: > 0 } alias && new Lexeme(alias).Text == needle) score = 1500;
                else
                {
                    score = LexicalScore(e.Key, needle, out matchKind, out matchPos);
                    if (score == 0) continue;
                }
                score -= Math.Min(e.Title.Length, 36);
                if (e.Type == Kind.App) score += 18;
            }
            else score += e.Title switch
            {
                "Calculator"=>10,"Notepad"=>9,"Visual Studio Code"=>8,"Clipboard History"=>7,
                "Search Notes"=>6,"Timers and Focus"=>5,"Capture Region"=>4,"Switch Windows"=>3,
                "WiFi Settings"=>2,"Open Settings"=>1,_=>0
            };
            if (setting != null)
            {
                if (setting.Pinned) score += needle.Length == 0 ? 500 : 35;
                if (prefs.Personalize && setting.Count > 0)
                    score += Math.Min(20, setting.Count * 2) + Math.Clamp(30 - (int)((now - setting.Last)/86400), 0, 30);
            }
            if (queue.Count == limit && queue.TryPeek(out _, out var floor) && floor >= score) continue;
            int[] hits = matchKind == 0 ? [] : BuildHits(e.Key, needle, matchKind, matchPos);
            queue.Enqueue(new(e, score, hits), score);
            if (queue.Count > limit) queue.Dequeue();
        }
        var ranked = Merge(queue.UnorderedItems.Select(x => x.Element), limit);
        if (needle.Length>=3 && ranked.Length>0 && ranked[0].Score>=950)
            return ranked.Where(x=>x.Score>=765).ToArray();
        return ranked;
    }
    public static Match[] Merge(IEnumerable<Match> rows, int limit = 48) =>
        rows.OrderByDescending(x => x.Score).ThenBy(x => x.Item.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Item.Id,StringComparer.Ordinal).DistinctBy(x => x.Item.Id).Take(limit).ToArray();

    static int LexicalScore(Lexeme key, string needle, out int kind, out int pos)
    {
        kind = 0;
        var text = key.Text;
        int length = needle.Length;
        pos = text.IndexOf(needle, StringComparison.Ordinal);
        if (pos >= 0)
        {
            kind = 1;
            if (pos == 0) return length == text.Length ? 1300 : 1150;
            return (Array.IndexOf(key.Starts, pos) >= 0 ? 1020 : 805) - Math.Min(pos, 24);
        }
        if (length < 2) return 0;
        if (key.Initials.StartsWith(needle, StringComparison.Ordinal))
        {
            kind = 2;
            return key.Initials.Length == length ? 1100 : 975;
        }
        if (length is >= 3 and <= 32 && text.Length >= length - 1 && OneEdit(needle, text.AsSpan(0, Math.Min(text.Length, length))))
        {
            kind = 3;
            return 710;
        }
        if (length > text.Length) return 0;
        int next = 0;
        for (int i = 0; i < length; i++)
        {
            int p = text.IndexOf(needle[i], next);
            if (p < 0) return 0;
            next = p + 1;
        }
        kind = 4;
        return 525 - Math.Min(120, next - length);
    }
    static int[] BuildHits(Lexeme key, string needle, int kind, int pos)
    {
        int length = needle.Length;
        if (kind == 1) return key.Map[pos..(pos + length)];
        if (kind == 2)
        {
            var hits = new int[length];
            for (int i = 0; i < length; i++) hits[i] = key.Map[key.Starts[i]];
            return hits;
        }
        if (kind == 3) return key.Map[..Math.Min(key.Text.Length, length)];
        var seq = new int[length];
        int next = 0;
        for (int i = 0; i < length; i++)
        {
            int p = key.Text.IndexOf(needle[i], next);
            seq[i] = key.Map[p];
            next = p + 1;
        }
        return seq;
    }
    static bool OneEdit(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        int i = 0;
        while (i < b.Length && a[i] == b[i]) i++;
        if (a.Length != b.Length) return a[(i+1)..].SequenceEqual(b[i..]);
        if (i == a.Length || a[(i+1)..].SequenceEqual(b[(i+1)..])) return true;
        return i+1 < b.Length && a[i] == b[i+1] && a[i+1] == b[i] && a[(i+2)..].SequenceEqual(b[(i+2)..]);
    }
}
