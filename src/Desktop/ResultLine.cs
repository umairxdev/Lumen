using System.Globalization;

namespace Lumen;

/// <summary>One drawing per realized line. The parent ListBoxItem exposes the full accessible name.</summary>
public sealed class ResultLine : FrameworkElement
{
    static readonly Typeface Font = new("Segoe UI Variable Text, Segoe UI");
    static readonly Typeface Symbols = new("Segoe MDL2 Assets");
    static readonly Dictionary<string,Brush> Tiles = new()
    {
        ["clips"]=Tile("#FFA355","#E85B2A"),["notes"]=Tile("#FFD165","#E99414"),["clock"]=Tile("#9087F7","#594CDA"),
        ["switch"]=Tile("#65C5F5","#3284EA"),["calendar"]=Tile("#FA8588","#DC3D58"),
        ["snippets"]=Tile("#54CFA2","#00876E"),["links"]=Tile("#4DAAFF","#3265D8"),
        ["capture"]=Tile("#53CDC6","#168D98"),["dev"]=Tile("#878F9E","#444957"),
        ["chat"]=Tile("#8E9CFF","#5A51CB"),["ai-tools"]=Tile("#79BDE8","#246BC1"),["skill"]=Tile("#BE9EFB","#7746CC"),
        ["default"]=Tile("#838EA3","#495876")
    };
    static Brush Tile(string start,string end)
    {
        var b=new LinearGradientBrush((Color)ColorConverter.ConvertFromString(start),(Color)ColorConverter.ConvertFromString(end),90);
        b.Freeze();return b;
    }
    public static readonly DependencyProperty ResultProperty = DependencyProperty.Register(nameof(Result), typeof(Row), typeof(ResultLine),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public Row? Result { get => (Row?)GetValue(ResultProperty); set => SetValue(ResultProperty,value); }
    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(nameof(Icon),typeof(ImageSource),typeof(ResultLine),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public ImageSource? Icon { get => (ImageSource?)GetValue(IconProperty); set => SetValue(IconProperty,value); }
    public string? DrawnTitle { get; private set; }
    internal Row? DrawnResult { get; private set; }
    internal static Action<long>? MeasureDraw;
    // Only shared chrome goes into this cache. User result text must die with the row.
    static readonly Dictionary<(string,int,Brush,Typeface,double),DrawingGroup> Chrome=[];
    static int brushRevision=-1;
    static Brush cachedInk=Brushes.White,cachedMuted=Brushes.Gray,cachedAccent=Brushes.CornflowerBlue,cachedGlassKey=Brushes.Transparent;
    void EnsureBrushes()
    {
        if(brushRevision==Theme.Revision)return;
        cachedInk=(Brush)FindResource("Ink");
        cachedMuted=(Brush)FindResource("Muted");
        cachedAccent=(Brush)FindResource("Accent");
        cachedGlassKey=(Brush)FindResource("GlassKey");
        Chrome.Clear();
        brushRevision=Theme.Revision;
    }

    protected override void OnRender(DrawingContext dc)
    {
        DrawnTitle = null;
        DrawnResult=null;
        long drawStarted=MeasureDraw==null?0:System.Diagnostics.Stopwatch.GetTimestamp();
        if (Result is not Row row || ActualWidth < 65) return;
        EnsureBrushes();
        var ink = cachedInk;
        var muted = cachedMuted;
        var accent = cachedAccent;
        var glassKey = cachedGlassKey;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        FormattedText Text(string text,int size,Brush color,Typeface? font=null) =>
            new(text,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,font ?? Font,size,color,dpi)
                { MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        DrawingGroup Shared(string text,int size,Brush color,Typeface font)
        {
            if(Chrome.Count>128) Chrome.Clear();
            var key=(text,size,color,font,dpi);
            if(!Chrome.TryGetValue(key,out var result))
            {
                var label=Text(text,size,color,font);
                result=new DrawingGroup();
                using(var canvas=result.Open())canvas.DrawText(label,new Point());
                if(result.CanFreeze)result.Freeze();
                Chrome[key]=result;
            }
            return result;
        }
        void Stamp(DrawingGroup drawing,double x)
        {
            var bounds=drawing.Bounds;
            dc.PushTransform(new TranslateTransform(x-bounds.Left,Math.Round(((ActualHeight-bounds.Height)/2-bounds.Top)*dpi)/dpi));
            dc.DrawDrawing(drawing);
            dc.Pop();
        }
        void Draw(FormattedText t,double x) => dc.DrawText(t,new Point(x,Math.Round((ActualHeight-t.Height)*dpi/2)/dpi));
        double startX=Theme.Current.Icons?34:2;
        if (row.Item.Type==Kind.Symbol && row.Op==null) startX=2;
        else if (Theme.Current.Icons && Icon != null) dc.DrawImage(Icon,new Rect(0,(ActualHeight-21)/2,21,21));
        else if (Theme.Current.Icons && row.Op==null && row.Item.Type==Kind.Command && !Theme.Contrast)
        {
            int colon=row.Item.Id.IndexOf(':');
            string group=colon>=0?row.Item.Id[..colon]:row.Item.Id;
            dc.DrawRoundedRectangle(Tiles.GetValueOrDefault(group)??Tiles["default"],null,new Rect(0,(ActualHeight-20)/2,20,20),5,5);
            var mark=Shared(row.Glyph,13,Brushes.White,Symbols);
            Stamp(mark,(20-mark.Bounds.Width)/2);
        }
        else if (Theme.Current.Icons) Stamp(Shared(row.Glyph,18,accent,Symbols),1);
        double right = ActualWidth;
        if (row.Label != "" && right > 200)
        {
            var label = Shared(row.Label,12,muted,Font);
            right -= label.Bounds.Width;
            Stamp(label,right);
            right -= 14;
        }
        if (row.Shortcut!="" && right>320)
        {
            var shortcut=Text(row.Shortcut.Replace("+"," "),12,muted);
            right-=shortcut.Width+10;
            dc.DrawRoundedRectangle(glassKey,null,new Rect(right-4,(ActualHeight-20)/2,shortcut.Width+8,20),4,4);
            Draw(shortcut,right);
            right-=16;
        }
        if (row.Star != "") { right -= 19; Stamp(Shared(row.Star,12,accent,Symbols),right); }
        double maxWidth=Math.Max(1,Math.Min(row.MaxTitle,right-startX));
        var matches=row.Op==null?row.Match.Hits:[];
        if(!LineText.Draw(dc,row.Title,Theme.Current.FontSize,dpi,ActualHeight,startX,maxWidth,ink,accent,matches,out var titleWidth))
        {
            var title = Text(row.Title,Theme.Current.FontSize,ink);
            title.MaxTextWidth = maxWidth;
            if (row.Op == null)
            {
                var hits = row.Match.Hits;
                for(int i=0;i<hits.Length;i++)
                {
                    int start = hits[i];
                    while(i+1<hits.Length && hits[i+1] == hits[i]+1) i++;
                    int end = hits[i]+1;
                    if (end > row.Title.Length || start < 0) continue;
                    if (end < row.Title.Length && char.IsLowSurrogate(row.Title[end])) end++;
                    title.SetForegroundBrush(accent,start,end-start);
                    title.SetFontWeight(FontWeights.SemiBold,start,end-start);
                }
            }
            Draw(title,startX);
            titleWidth=title.Width;
        }
        DrawnTitle=row.Title;
        double next=startX+11+titleWidth;
        if (row.Alias!="" && right>next+60)
        {
            var alias=Text(row.Alias,12,muted);
            alias.MaxTextWidth=Math.Min(100,right-next-8);
            dc.DrawRoundedRectangle(glassKey,null,new Rect(next-4,(ActualHeight-20)/2,alias.Width+8,20),4,4);
            Draw(alias,next);
            next+=alias.Width+14;
        }
        if (row.Subtitle != "" && right > next+10 && !LineText.Draw(dc,row.Subtitle,12,dpi,ActualHeight,next,right-next,muted,muted,[],out _))
        {
            var subtitle = Text(row.Subtitle,12,muted);
            subtitle.MaxTextWidth = right-next;
            Draw(subtitle,next);
        }
        DrawnResult=row;
        MeasureDraw?.Invoke(drawStarted);
    }
}
