using System.Windows.Documents;
using System.ComponentModel;
using Microsoft.Win32;
using System.Windows.Media.Imaging;

namespace Lumen;

public static class Theme
{
    public static bool Contrast { get; private set; }
    public static int Revision { get; private set; }
    public static Appearance Current { get; private set; } = new();
    static T Freeze<T>(T brush) where T:Freezable { if(brush.CanFreeze)brush.Freeze(); return brush; }
    public static void Apply(string name, bool systemLight,Appearance? style=null)
    {
        bool contrast = SystemParameters.HighContrast || name == "High contrast";
        Contrast=contrast;
        bool light = name == "Light" || name == "System" && systemLight;
        Current = contrast ? new(Opacity:100,Glass:false) : style ?? App.Current.Config.Style;
        var r = Application.Current.Resources;
        string[]? custom = name switch
        {
            "Pine" => ["#14201F","#243330","#2A4540","#304641","#EAF6F2","#ABC7BF","#77E3BC","#102A22"],
            "Graphite" => ["#111214","#1D1E22","#26282E","#303236","#F4F4F5","#ADAEB6","#DBE2F3","#12151B"],
            "Dusk" => ["#231C20","#35282D","#46333C","#523D46","#FFF3EF","#D6BDC4","#FFAA95","#341F1B"],
            "Midnight" => ["#10192A","#19253A","#203655","#304467","#ECF3FF","#ABBDD8","#83CAFF","#0D2539"],
            "Plum" => ["#211A28","#302536","#402F4B","#4F3E5B","#FFF4FA","#CEBBD3","#E2AEF9","#33123B"],
            "Glacier" => ["#F2F6FC","#E6EDF8","#DEEAF7","#C8D6EB","#19243A","#4A5B75","#2855A6","#FFFFFF"],
            "Sage" => ["#F2F6F1","#E6EDE5","#D8E8DE","#CBDACE","#19271F","#4C6154","#20654E","#FFFFFF"],
            "Porcelain" => ["#FAF8F3","#F0EDE7","#EAE5D8","#D9D3CA","#211F1C","#6B615B","#86532C","#FFFFFF"],
            _ => null
        };
        void Set(string key, string dark, string day, Brush system)
        {
            Brush b = contrast && SystemParameters.HighContrast ? system :
                Freeze(new SolidColorBrush((Color)ColorConverter.ConvertFromString(light ? day : dark)));
            r[key] = b;
        }
        Set("Ink", "#F5F6F8", "#181921", SystemColors.WindowTextBrush);
        Set("Panel", "#191A1E", "#FCFCFD", SystemColors.WindowBrush);
        Set("Selected", "#2C3039", "#E5EDFF", SystemColors.WindowBrush);
        Set("Key", "#292B31", "#ECEEF3", SystemColors.ControlBrush);
        Set("Rule", "#393B42", "#D9DCE2", SystemColors.WindowTextBrush);
        Set("Muted", contrast ? "#FFFFFF" : "#B5BBC7", "#525965", SystemColors.WindowTextBrush);
        Set("Accent", "#93B4FF", "#214CA1", SystemColors.HotTrackBrush);
        Set("OnAccent","#131D30","#FFFFFF",SystemColors.WindowBrush);
        if(contrast && !SystemParameters.HighContrast)
        {
            r["Panel"]=r["Key"]=Brushes.Black;r["Ink"]=r["Muted"]=r["Rule"]=Brushes.White;
            r["Selected"]=Freeze(new SolidColorBrush(Color.FromRgb(0,45,95)));r["Accent"]=Brushes.Yellow;r["OnAccent"]=Brushes.Black;
        }
        if (!contrast && custom != null)
        {
            string[] keys = ["Panel","Key","Selected","Rule","Ink","Muted","Accent","OnAccent"];
            for (int i=0;i<keys.Length;i++) Set(keys[i],custom[i],custom[i],SystemColors.WindowBrush);
        }
        if (Current.Accent != "")
        {
            var accent = (Color)ColorConverter.ConvertFromString(Current.Accent);
            var panel = ((SolidColorBrush)r["Panel"]).Color;
            if (Ratio(accent,panel)>=3.0)
            {
                r["Accent"]=Freeze(new SolidColorBrush(accent));
                r["OnAccent"]=Ratio(accent,Colors.White)>4.5 ? Brushes.White : Brushes.Black;
            }
        }
        var surface = ((SolidColorBrush)r["Panel"]).Color;
        surface.A = (byte)(Current.Opacity*255/100);
        r["SurfaceBrush"]=Freeze(new SolidColorBrush(surface));
        bool bright = .2126*surface.ScR + .7152*surface.ScG + .0722*surface.ScB > .45;
        Brush Tint(byte dark,byte day)
        {
            byte alpha=bright?day:dark, c=bright?(byte)0:(byte)255;
            return Freeze(new SolidColorBrush(Color.FromArgb(alpha,c,c,c)));
        }
        r["Hairline"]=contrast?r["Rule"]:Tint(20,19);
        r["Inset"]=contrast?r["Panel"]:Tint(11,8);
        r["Track"]=contrast?r["Rule"]:Tint(60,61);
        r["Knob"]=contrast?r["Ink"]:Brushes.White;
        r["Sidebar"]=contrast?Brushes.Transparent:Tint(6,7);
        r["Canvas"]=contrast?Brushes.Transparent:Freeze(new SolidColorBrush(Color.FromArgb(140,surface.R,surface.G,surface.B)));
        r["Alert"]=contrast?r["Ink"]:Freeze(new SolidColorBrush(bright?Color.FromRgb(180,36,50):Color.FromRgb(255,141,134)));
        r["GlassRule"]=contrast?r["Rule"]:Tint(26,22);
        r["GlassEdge"]=contrast?r["Rule"]:Freeze(bright
            ? new LinearGradientBrush(Color.FromArgb(46,0,0,0),Color.FromArgb(24,0,0,0),80)
            : new LinearGradientBrush(Color.FromArgb(99,255,255,255),Color.FromArgb(36,177,184,200),80));
        r["GlassKey"]=contrast?r["Key"]:Tint(17,13);
        r["GlassSelection"]=contrast?r["Selected"]:Tint(36,26);
        r["GlassHover"]=contrast?r["Key"]:Tint(16,11);
        r["Rim"]=contrast?Brushes.Transparent:Freeze(new LinearGradientBrush(Color.FromArgb(bright?(byte)45:(byte)13,255,255,255),Color.FromArgb(0,255,255,255),78));
        var accentWash=((SolidColorBrush)r["Accent"]).Color;
        accentWash.A=bright?(byte)32:(byte)39;
        r["SelectionTint"]=contrast?r["Selected"]:Freeze(new SolidColorBrush(accentWash));
        r["PaperBrush"]=contrast?r["Panel"]:bright?Freeze(new SolidColorBrush(Color.FromArgb(164,255,255,255))):r["Canvas"];
        r["ClipTitle"]=(double)Current.FontSize;
        r["RowHeight"]=(double)Current.RowHeight;
        r["LineHeight"]=(double)Current.RowHeight-4;
        r["SearchSize"]=(double)Current.FontSize+5;
        r["SelectionEdge"] = contrast ? r["Ink"] : Brushes.Transparent;
        Revision++;
    }
    static double Ratio(Color a,Color b)
    {
        static double L(Color c)=>.2126*c.ScR+.7152*c.ScG+.0722*c.ScB;
        return (Math.Max(L(a),L(b))+.05)/(Math.Min(L(a),L(b))+.05);
    }
    public static bool SystemLight() => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0) is 1;
}
public sealed class Row(Match match, bool pinned, double width, string? action = null, Operation? op = null) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Section { get; set; }="";
    public string Alias { get; init; }="";
    public string Shortcut { get; init; }="";
    public Match Match => match;
    public Entry Item => match.Item;
    public Operation? Op => op;
    public string Title => action ?? Item.Title;
    public string Label => action == null ? Item.Type==Kind.App ? "Application" : Item.Type.ToString() : "";
    public string Subtitle => action == null ? Item.Subtitle : "";
    public string Accessible => $"{Title}, {Subtitle} {Label}";
    public double MaxTitle => Math.Max(80, width - (Subtitle.Length > 0 ? 193 + Math.Min(130, Subtitle.Length * 7 + 20) : 193));
    public string Star => pinned && action == null ? "\uE718" : "";
    public string Glyph => Image != null ? "" : op switch
    {
        null when Item.Source=="addon:game" => "\uE7FC",
        null when Item.Source=="addon:text" => "\uE8E9",
        null when Item.Source.StartsWith("addon:") || Item.Id=="run-command" => "\uE756",
        null when Item.Id=="extensions" => "\uE74C",
        null when Item.Id.StartsWith("chain:") => "\uE71B",
        null when Item.Id.StartsWith("window:") => "\uE739",
        null when Item.Id.StartsWith("power:") => "\uE7E8",
        null when Item.Id.StartsWith("system:") => "\uE713",
        null when Item.Id=="dictation" => "\uE720",
        null when Item.Id=="translate" => "\uE8C1",
        null when Item.Id=="chat" || Item.Id=="ai-tools" || Item.Id.StartsWith("skill:") => "\uE945",
        null when Item.Id=="models" => "\uE964",
        null when Item.Id=="clips" => "\uE77F",
        null when Item.Id=="clock" => "\uE916",
        null when Item.Id=="switch" => "\uE8E0",
        null when Item.Id is "notes" or "new-note" or "daily" => "\uE70B",
        null when Item.Id.StartsWith("capture:") => "\uE722",
        null when Item.Id=="calendar" => "\uE787",
        Operation.Reveal => "\uE8B7", Operation.CopyPath or Operation.CopyFile => "\uE8C8",
        Operation.Pin => "\uE718", Operation.Edit => "\uE70F", Operation.Elevate => "\uEA18",
        Operation.Open => "\uE8A7", _ => Item.Type switch {Kind.Note => "\uE70B", Kind.Snippet => "\uE8C8", Kind.Answer => "\uE8EF", Kind.Link => "\uE71B", Kind.Symbol => "\uE76E", Kind.App => "\uECAA", Kind.File => "\uE8A5", Kind.Folder => "\uE8B7", _ => "\uE756"}
    };
    public BitmapSource? Image { get; private set; }
    public void SetImage(BitmapSource icon)
    {
        Image = icon;
        PropertyChanged?.Invoke(this, new(nameof(Image)));
        PropertyChanged?.Invoke(this, new(nameof(Glyph)));
    }
}

// Keep the WPF container and its native accessibility peer while swapping the immutable result.
// A shell icon arriving late is still attached to its original row, never the new occupant.
internal sealed class ResultSlot(Row value) : INotifyPropertyChanged
{
    static readonly PropertyChangedEventArgs Changed=new(nameof(Current));
    public event PropertyChangedEventHandler? PropertyChanged;
    public Row Current { get; private set; }=value;
    internal void Replace(Row next)
    {
        Current=next;
        PropertyChanged?.Invoke(this,Changed);
    }
}
