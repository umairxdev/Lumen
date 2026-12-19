using System.Windows.Markup;

namespace Lumen;

/// <summary>
/// Fast path for simple Latin labels. Only the font metrics are shared. WPF shapes
/// all other scripts, bidirectional text, fallback fonts and ellipsized strings.
/// </summary>
internal static class LineText
{
    sealed class Face(GlyphTypeface type)
    {
        public readonly GlyphTypeface Font=type;
        public readonly ushort[] Glyphs=new ushort[127];
        public readonly double[] Advances=new double[127];

        public static Face? Load(string family, FontWeight weight)
        {
            var face=new Typeface(new FontFamily(family),FontStyles.Normal,weight,FontStretches.Normal);
            if(!face.TryGetGlyphTypeface(out var font))return null;
            var metrics=new Face(font);
            for(int i=32;i<127;i++)
            {
                if(!font.CharacterToGlyphMap.TryGetValue(i,out ushort glyph))return null;
                metrics.Glyphs[i]=glyph;
                metrics.Advances[i]=font.AdvanceWidths[glyph];
            }
            return metrics;
        }
    }
    static readonly Face? normal=Face.Load("Segoe UI Variable Text",FontWeights.Normal)??Face.Load("Segoe UI",FontWeights.Normal);
    static readonly Face? strong=Face.Load("Segoe UI Variable Text",FontWeights.SemiBold)??Face.Load("Segoe UI",FontWeights.SemiBold);
    static readonly XmlLanguage language=XmlLanguage.GetLanguage("en-US");

    internal static bool Draw(DrawingContext dc,string text,int size,double dpi,double height, double x,double available,
        Brush color, Brush accent,ReadOnlySpan<int> hits,out double width)
    {
        width=0;
        if(normal==null || strong==null || text.Length is 0 or >160 || text.AsSpan().IndexOfAnyExceptInRange(' ','~')>=0)return false;
        Span<bool> marked=stackalloc bool[text.Length];
        marked.Clear();
        foreach(int index in hits)
            if((uint)index<(uint)marked.Length)marked[index]=true;
        for(int i=0;i<text.Length;i++)
            width+=size*(marked[i]?strong:normal).Advances[text[i]];
        if(width>available)return false;

        double baseline=Math.Round(((height-normal.Font.Height*size)*.5+normal.Font.Baseline*size)*dpi)/dpi;
        int start=0;
        while(start<text.Length)
        {
            int end=start+1;
            while(end<text.Length && marked[end]==marked[start])end++;
            var face=marked[start]?strong:normal;
            var indices=new ushort[end-start];
            var widths=new double[end-start];
            double left=x;
            for(int i=start;i<end;i++)
            {
                char ch=text[i];
                indices[i-start]=face.Glyphs[ch];
                x+=widths[i-start]=face.Advances[ch]*size;
            }
            var glyphs=new GlyphRun(face.Font,0,false,size,(float)dpi,indices,new Point(left,baseline),
                widths,null,null,null,null,null,language);
            dc.DrawGlyphRun(marked[start]?accent:color,glyphs);
            start=end;
        }
        return true;
    }
}
