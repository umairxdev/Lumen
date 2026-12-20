using System.Buffers;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Lumen.Core;

public static partial class Calculator
{
    static readonly SearchValues<char> MathOperators = SearchValues.Create("+-*/^%(");
    static readonly Dictionary<string,(string Dimension,double Factor,double Offset)> Units = UnitsTable();
    static Dictionary<string,(string,double,double)> UnitsTable()
    {
        Dictionary<string,(string,double,double)> table = new(StringComparer.OrdinalIgnoreCase);
        void Add(string dim, double scale, string names, double offset = 0)
        { foreach (var n in names.Split('|')) table[n] = (dim,scale,offset); }
        Add("length",1,"m|meter|meters|metre|metres");
        Add("length",1000,"km|kilometer|kilometers|kilometre|kilometres");
        Add("length",0.01,"cm|centimeters|centimetres"); Add("length",0.001,"mm|millimeters");
        Add("length",1609.344,"mi|mile|miles"); Add("length",0.3048,"ft|feet|foot");
        Add("length",0.0254,"inch|inches|in"); Add("length",0.9144,"yard|yards|yd");
        Add("mass",1,"kg|kilogram|kilograms"); Add("mass",0.001,"g|gram|grams");
        Add("mass",0.45359237,"lb|lbs|pound|pounds"); Add("mass",0.028349523125,"oz|ounce|ounces");
        Add("temperature",1,"c|°c|celsius"); Add("temperature",1,"k|kelvin",-273.15);
        Add("temperature",5.0/9,"f|°f|fahrenheit",-32*5.0/9);
        Add("storage",1,"byte|bytes|b"); Add("storage",0.125,"bit|bits");
        for (int i=1;i<=5;i++)
        {
            Add("storage",Math.Pow(1000,i),"KMGTE"[i-1]+"B");
            Add("storage",Math.Pow(1024,i),"KMGTE"[i-1]+"iB");
        }
        Add("speed",1,"m/s|mps"); Add("speed",1/3.6,"kph|km/h|kmh"); Add("speed",0.44704,"mph");
        Add("speed",1852.0/3600,"knots|knot|kt");
        Add("time",1,"s|sec|second|seconds"); Add("time",60,"min|minute|minutes"); Add("time",3600,"h|hour|hours");
        Add("time",86400,"day|days"); Add("time",0.001,"ms|milliseconds");
        return table;
    }

    [GeneratedRegex(@"^([+-]?(?:\d+(?:[.,]\d+)?|[.,]\d+))\s*([a-z°/]+)\s+(?:to|in|as)\s+([a-z°/]+)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.NonBacktracking)]
    private static partial Regex ConvertPattern();
    [GeneratedRegex(@"^(today|tomorrow|yesterday|\d{4}-\d\d-\d\d)?\s*([+-]?)\s*(\d{1,5})\s*(days?|weeks?|months?|years?)\s*(ago|from now)?$",RegexOptions.NonBacktracking)]
    private static partial Regex DatePattern();
    [GeneratedRegex(@"^(?:(\d{1,2}(?::\d\d)?\s*(?:am|pm)?)\s+)?(?:time in )?([a-z ]+?)(?: to ([a-z ]+))?$",RegexOptions.NonBacktracking)]
    private static partial Regex ZonePattern();
    static readonly Dictionary<string,string> Zones = new(StringComparer.OrdinalIgnoreCase)
    {
        ["utc"]="UTC",["gmt"]="UTC",["london"]="GMT Standard Time",["new york"]="Eastern Standard Time",
        ["et"]="Eastern Standard Time",["pt"]="Pacific Standard Time",["los angeles"]="Pacific Standard Time",
        ["karachi"]="Pakistan Standard Time",["pkt"]="Pakistan Standard Time",["dubai"]="Arabian Standard Time",
        ["india"]="India Standard Time",["tokyo"]="Tokyo Standard Time",["sydney"]="AUS Eastern Standard Time",
        ["paris"]="Romance Standard Time",["berlin"]="W. Europe Standard Time",["singapore"]="Singapore Standard Time"
    };

    public static Entry? Evaluate(string query, Rates? rates = null, CultureInfo? culture = null, DateTimeOffset? clock = null)
    {
        if (query.Length is < 2 or > 256) return null;
        var q = query.Trim().ToLowerInvariant();
        if (q.StartsWith("what is ")) q = q[8..];
        if (q.StartsWith("convert ")) q = q[8..];
        var now = clock ?? DateTimeOffset.Now;
        culture ??= CultureInfo.CurrentCulture;
        Entry Answer(string result,string sub = "Calculator") => new("answer:"+query,Kind.Answer,result,result,sub);
        string Format(double number) => (Math.Abs(number)<1e-14 ? 0 : number).ToString("G12",culture);
        try
        {
            if (q.StartsWith("time in ") || q.Contains(" to "))
            {
                var zone = ZonePattern().Match(q);
                if (zone.Success && Zones.TryGetValue(zone.Groups[2].Value,out var from))
                {
                    var source = TimeZoneInfo.FindSystemTimeZoneById(from);
                    if (!zone.Groups[3].Success) return Answer(TimeZoneInfo.ConvertTime(now,source).ToString("ddd HH:mm",culture),source.DisplayName);
                    if (!Zones.TryGetValue(zone.Groups[3].Value,out var to)) return null;
                    DateTime utc = now.UtcDateTime;
                    if (zone.Groups[1].Success)
                    {
                        var time = TimeOnly.ParseExact(zone.Groups[1].Value.Replace(" ",""),["%H","H:mm","htt","h:mmtt"],CultureInfo.InvariantCulture);
                        var local = TimeZoneInfo.ConvertTime(now,source).Date + time.ToTimeSpan();
                        if (source.IsInvalidTime(local) || source.IsAmbiguousTime(local)) return null;
                        utc = TimeZoneInfo.ConvertTimeToUtc(local,source);
                    }
                    var target = TimeZoneInfo.FindSystemTimeZoneById(to);
                    return Answer(TimeZoneInfo.ConvertTimeFromUtc(utc,target).ToString("ddd HH:mm",culture),target.DisplayName);
                }
            }
            var date = DatePattern().Match(q);
            if (date.Success)
            {
                var origin = date.Groups[1].Value switch
                {
                    "" or "today" => now.Date,"tomorrow" => now.Date.AddDays(1),"yesterday" => now.Date.AddDays(-1),
                    var s => DateTime.ParseExact(s,"yyyy-MM-dd",CultureInfo.InvariantCulture)
                };
                int n = int.Parse(date.Groups[3].Value) * (date.Groups[2].Value == "-" || date.Groups[5].Value == "ago" ? -1 : 1);
                var result = date.Groups[4].Value[0] switch { 'w'=>origin.AddDays(n*7),'m'=>origin.AddMonths(n),'y'=>origin.AddYears(n),_=>origin.AddDays(n) };
                return Answer(result.ToString("yyyy-MM-dd"),result.ToString("dddd",culture));
            }
            var conversion = ConvertPattern().Match(q);
            if (conversion.Success)
            {
                var a = conversion.Groups[2].Value;
                var b = conversion.Groups[3].Value;
                double value = double.Parse(conversion.Groups[1].Value,NumberStyles.Float,culture);
                if (Units.TryGetValue(a,out var x) && Units.TryGetValue(b,out var y) && x.Dimension == y.Dimension)
                {
                    double amount = (value*x.Factor+x.Offset-y.Offset)/y.Factor;
                    return double.IsFinite(amount) ? Answer(Format(amount), $"{a} → {b}") : null;
                }
                if (rates != null && rates.Values.TryGetValue(a.ToUpperInvariant(),out var first) && rates.Values.TryGetValue(b.ToUpperInvariant(),out var second)
                    && first>0 && second>0 && double.IsFinite(value*second/first))
                {
                    string stale = (now-rates.Date).TotalDays > 3 ? " · stale" : "";
                    return Answer(Format(value*second/first),$"{b.ToUpperInvariant()} · {rates.Source} · {rates.Date:yyyy-MM-dd}{stale}");
                }
                return null;
            }
            bool explicitMath = q.StartsWith('=');
            if (explicitMath) q = q[1..];
            q = q.Replace(" plus ","+").Replace(" minus ","-").Replace(" times ","*").Replace(" divided by ","/").Replace("% of ","%*").Replace('×','*').Replace('÷','/');
            if (!explicitMath && q != "pi")
            {
                var span = q.AsSpan();
                if (span.IndexOfAny(MathOperators) < 0) return null;
                if (span.IndexOfAnyInRange('0', '9') < 0 && !span.Contains('(') && !span.Contains("pi", StringComparison.Ordinal)) return null;
            }
            if (culture.NumberFormat.NumberDecimalSeparator == ",") q = q.Replace(',','.');
            var answer = new Expression(q).Read();
            return double.IsFinite(answer) ? Answer(Format(answer)) : null;
        }
        catch (Exception e) when (e is FormatException or ArithmeticException or ArgumentException or TimeZoneNotFoundException or InvalidTimeZoneException) { return null; }
    }

    sealed class Expression(string text)
    {
        int pos;
        char Peek()
        {
            while (pos < text.Length && char.IsWhiteSpace(text[pos])) pos++;
            return pos < text.Length ? text[pos] : '\0';
        }
        bool Eat(char c) { if (Peek() != c) return false; pos++; return true; }
        public double Read()
        {
            double value = Parse(0,0);
            Peek();
            if (pos != text.Length) throw new FormatException();
            return value;
        }
        double Parse(int min,int depth)
        {
            if(depth > 32) throw new FormatException();
            double left;
            if (Eat('-')) left = -Parse(3,depth+1);
            else if (Eat('+')) left = Parse(3,depth+1);
            else if (Eat('('))
            {
                left = Parse(0,depth+1);
                if(!Eat(')')) throw new FormatException();
            }
            else if (char.IsAsciiLetter(Peek()))
            {
                int start = pos;
                while (pos < text.Length && char.IsAsciiLetter(text[pos])) pos++;
                string name = text[start..pos];
                if (name == "pi") left = Math.PI;
                else if (name == "e") left = Math.E;
                else
                {
                    if (!Eat('(')) throw new FormatException();
                    double x = Parse(0,depth+1);
                    if (!Eat(')')) throw new FormatException();
                    left = name switch
                    {
                        "sin"=>Math.Sin(x),"cos"=>Math.Cos(x),"tan"=>Math.Tan(x),"sqrt"=>Math.Sqrt(x),
                        "exp"=>Math.Exp(x),"ln"=>Math.Log(x),"log"=>Math.Log10(x),"abs"=>Math.Abs(x),
                        "floor"=>Math.Floor(x),"ceil"=>Math.Ceiling(x),"round"=>Math.Round(x),_=>throw new FormatException()
                    };
                }
            }
            else
            {
                int start = pos;
                while (pos < text.Length && (char.IsAsciiDigit(text[pos]) || text[pos] == '.')) pos++;
                if (pos < text.Length && text[pos] == 'e')
                {
                    pos++;
                    if (pos < text.Length && text[pos] is '-' or '+') pos++;
                    while (pos < text.Length && char.IsAsciiDigit(text[pos])) pos++;
                }
                left = double.Parse(text.AsSpan(start,pos-start),NumberStyles.Float,CultureInfo.InvariantCulture);
            }
            if(Eat('%')) left /= 100;
            while (true)
            {
                char op = Peek();
                int rank = op switch { '+' or '-' => 1,'*' or '/' => 2,'^'=>3,_=>-1 };
                if (rank < min) return left;
                pos++;
                double right = Parse(rank + (op=='^' ? 0 : 1),depth+1);
                left = op switch { '+'=>left+right,'-'=>left-right,'*'=>left*right,'/'=>left/right,_=>Math.Pow(left,right) };
                if (!double.IsFinite(left)) throw new ArithmeticException();
            }
        }
    }
}
