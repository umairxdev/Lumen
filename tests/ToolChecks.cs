using Lumen.Core;
using Lumen.Windows;
using System.Text;
using System.Drawing;

static class ToolChecks
{
    static byte[] SamplePdf()
    {
        var data=new StringBuilder("%PDF-1.4\n");
        string[] objects=[
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 360 240] /Resources << >> /Contents 5 0 R >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 360] /Resources << >> /Contents 5 0 R >>",
            "<< /Length 25 >>\nstream\n0 0 1 rg 0 0 140 100 re f\nendstream"];
        var offsets=new StringBuilder("xref\n0 6\n0000000000 65535 f \n");
        for(int i=0;i<objects.Length;i++)
        {
            offsets.Append(data.Length.ToString("D10",System.Globalization.CultureInfo.InvariantCulture)).Append(" 00000 n \n");
            data.Append(i+1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");
        }
        var start=data.Length;
        data.Append(offsets).Append("trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n").Append(start).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(data.ToString());
    }
    public static async Task Run(Action<bool,string> check,bool local,string? media=null)
    {
        check(Companion.Parse("bookmark test",out var scope,out var q) && scope=="bookmark" && q=="test" && !Companion.Parse("ordinary text",out _,out _),"explicit browser scope");
        var pack=new ThemePack(1,"Graphite",new Appearance());
        check(ThemePack.Read(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(pack))==pack,"theme round trip");
        check(!new Appearance(Accent:"bad").Valid() && !new Appearance(FontSize:200).Valid(),"invalid themes rejected");
        try {ThemePack.Read(Encoding.UTF8.GetBytes("{}"));check(false,"empty theme");} catch(FormatException){check(true,"empty theme refused");}
        var bound=new Preferences{Hyper="Ctrl+Shift+Alt",Bindings=new(){["one"]=new("Déjà-vu","Hyper+K")},
            Links=[new("manual","Search docs","docs","https://example.org?q={query}")]};
        string Conflict(string? id,string alias,string shortcut)=>BindingRules.Conflict(bound,id,alias,shortcut,key=>key=="one"?"Notes":null);
        check(Conflict("two","de ja vu","").Contains("Notes"),"normalized alias collision");
        check(Conflict("two","DOCS","").Contains("Search docs") && Conflict("link:manual","docs","")=="","quicklink aliases respect identity");
        check(Conflict("two","","Shift+Alt+Ctrl+K").Contains("Notes") && Conflict(null,"","Shift+Alt+Ctrl+K").Contains("Notes"),"Hyper collision on commands and launcher");
        check(Conflict("one","deja vu","Alt+Ctrl+Shift+K")=="" && Conflict("two","","ALT+Space").Contains("opens Lumen"),"edit own binding and reserve the launcher");
        check(BindingRules.Conflict(new(),"one","","Alt+Ctrl+Space",_=>null,"Ctrl+Alt+Space").Contains("opens") &&
            BindingRules.Conflict(new(),"one","","Alt+Space",_=>null,"Ctrl+Alt+Space").Contains("opens") &&
            BindingRules.Conflict(new(),null,"","Ctrl+Alt+Space",_=>null,"Ctrl+Alt+Space")=="","reserved preferred and currently active launcher shortcut");
        check(BindingRules.Conflict(new(),"one","","Hyper+K",_=>null).Contains("Turn on Hyper") && Conflict(null,"","")!="","inactive Hyper and missing launcher rejected");
        check(!Hotkeys.Parse("Alt+Alt+K",out _,out _) && !Hotkeys.Parse("Shift+A",out _,out _) && Hotkeys.Parse("Ctrl+OemComma",out _,out _),"physical shortcut syntax");
        var text="東京 💡";
        check(Developer.ConvertText("Base64 decode",Developer.ConvertText("Base64 encode",text))==text,"Unicode Base64");
        check(Developer.ConvertText("URL decode",Developer.ConvertText("URL encode",text))==text,"Unicode URL");
        check(Developer.ConvertText("Convert Color","hsl(120,100%,50%)").Contains("#00FF00")&& Developer.ConvertText("Convert Color","#f00").Contains("hsl(0, 100%, 50%)"),"HSL and HEX");
        check(Developer.ConvertText("Timestamp","0").StartsWith("1970-01-01"),"epoch");
        check(Developer.ConvertText("SHA-256","abc").StartsWith("ba7816bf"),"hash");
        check(Developer.ConvertText("Minify JSON","[1, 2]")=="[1,2]","JSON parse");
        try {Developer.ConvertText("Format JSON","oops");check(false,"invalid JSON");}
        catch(System.Text.Json.JsonException){check(true,"invalid JSON");}
        foreach(string tool in Developer.Names)
            check(Developer.Hint(tool)!="" && Developer.ConvertText(tool,Developer.Example(tool))!="","developer example · "+tool);
        foreach(string tool in new[]{"HTML encode","JSON string escape"})
            check(Developer.ConvertText(Developer.Inverse(tool)!,Developer.ConvertText(tool,"<text>\r\n"+text))=="<text>\r\n"+text,"round trip · "+tool);
        const string csv="Name,Message,Code\r\nAlice,\"Hi, \"\"world\"\"\",001\r\nBob,\"new\r\nline\",\"\"";
        check(Developer.ConvertText("JSON to CSV",Developer.ConvertText("CSV to JSON",csv))==csv,"preserve quoted CSV, embedded lines, empty values and leading zeroes");
        check(Developer.ConvertText("JSON to CSV","[{\"x\":true,\"y\":null},{\"y\":2,\"x\":\"A\"}]")=="x,y\r\ntrue,\"\"\r\nA,2","align fields by name and flatten scalars");
        foreach(var invalid in new[]{"a,b\r\n1","a,a\n1,2","a\n\"open","a\n\"ok\"bad","a\nx\"","a\n",",a\nx,x"})
            try{Developer.ConvertText("CSV to JSON",invalid);check(false,"invalid CSV");}catch(FormatException){check(true,"invalid CSV rejected");}
        foreach(var invalid in new[]{"[]","[{}]","[{\"a\":{}}]","[{\"k\":\"a\"},{\"z\":\"b\"}]","[{\"k\":1,\"k\":2}]"})
            try{Developer.ConvertText("JSON to CSV",invalid);check(false,"ambiguous objects");}catch(FormatException){check(true,"ambiguous objects rejected");}
        check(Developer.ConvertText("Sort lines","b\rA\na\n")=="A\r\na\r\nb\r\n" && Developer.ConvertText("Remove duplicate lines","a\nA\na\n")=="a\r\nA\r\n","line operations handle mixed newlines and case");
        var path=Path.GetFullPath(media??"src/Desktop/bin/Release/net10.0-windows/Media/Lumen.Media.exe");
        if(!File.Exists(path))throw new FileNotFoundException("Build desktop and media first.");
        using var img=new Bitmap(640,160);
        using var graphics=Graphics.FromImage(img);
        // Use fixed pixels so desktop DPI never crops the 160px test image.
        using var font=new Font("Arial",64,GraphicsUnit.Pixel);
        graphics.Clear(Color.White);
        graphics.DrawString("HELLO WORLD",font,Brushes.Black,new PointF(22,25));
        using var stream=new MemoryStream();
        img.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
        byte[] png=stream.ToArray();
        var rendered=await MediaClient.Run("image",png,default,0,path);
        check(rendered.Length>100 && rendered[1]=='P',"isolated image decoding");
        try { await MediaClient.Run("pdf",Encoding.ASCII.GetBytes("invalid file"),default,0,path);check(false,"bad PDF");}
        catch(InvalidDataException){check(true,"bad PDF rejected");}
        byte[] document=SamplePdf();
        for(int page=0;page<2;page++)
        {
            var rendering=await MediaClient.Run("pdf",document,default,page,path);
            using var pageStream=new MemoryStream(rendering,4,rendering.Length-4);
            using var bitmap=new Bitmap(pageStream);
            check(BitConverter.ToInt32(rendering)==2 && (bitmap.Width>bitmap.Height)==(page==0) && bitmap.GetPixel(100,bitmap.Height-100).B>200 && bitmap.GetPixel(100,bitmap.Height-100).R<100,"render PDF page "+(page+1));
        }
        try { await MediaClient.Run("pdf",document,default,2,path);check(false,"out-of-range PDF page");}
        catch(InvalidDataException){check(true,"out-of-range PDF page rejected");}
        // Fixed synthetic QR. Drawing the matrix does not touch the user's clipboard.
        string[] qr=[
            "00000000000000000000000000000",
            "00000000000000000000000000000",
            "00000000000000000000000000000",
            "00000000000000000000000000000",
            "00001111111011001011111110000",
            "00001000001001001010000010000",
            "00001011101010101010111010000",
            "00001011101010010010111010000",
            "00001011101011100010111010000",
            "00001000001000000010000010000",
            "00001111111010101011111110000",
            "00000000000001100000000000000",
            "00001111001010100100111010000",
            "00001101100011001011011110000",
            "00001011111100101010001100000",
            "00000110110100001101111100000",
            "00001111001110110001111110000",
            "00000000000010100101111100000",
            "00001111111001000110110110000",
            "00001000001001011110101100000",
            "00001011101001110011110110000",
            "00001011101010100100011100000",
            "00001011101010010100011000000",
            "00001000001011011011010000000",
            "00001111111010011001101100000",
            "00000000000000000000000000000",
            "00000000000000000000000000000",
            "00000000000000000000000000000",
            "00000000000000000000000000000"];
        using var code=new Bitmap(qr.Length*8,qr.Length*8);
        using(var g=Graphics.FromImage(code))
        {
            g.Clear(Color.White);
            for(int y=0;y<qr.Length;y++)for(int x=0;x<qr[y].Length;x++)if(qr[y][x]=='1')g.FillRectangle(Brushes.Black,x*8,y*8,8,8);
        }
        using var qrPng=new MemoryStream();
        code.Save(qrPng,System.Drawing.Imaging.ImageFormat.Png);
        check(Encoding.UTF8.GetString(await MediaClient.Run("qr",qrPng.ToArray(),default,0,path))=="LUMEN-QR-42","QR extraction stays local");
        if(local)
        {
            foreach(var mode in new[]{"ocr-fast","ocr-detailed"})
            {
                var output=Encoding.UTF8.GetString(await MediaClient.Run(mode,png,default,0,path));
                Console.WriteLine($"Synthetic OCR {mode} ({graphics.DpiX} DPI, {font.Height} height): {output}");
                check(output.Contains("HELLO",StringComparison.OrdinalIgnoreCase),mode+" recognizes synthetic text");
            }
            var ocr=await MediaClient.Run("ocr",png,default,0,path);
            check(Encoding.UTF8.GetString(ocr).Contains("HELLO",StringComparison.OrdinalIgnoreCase),"offline Windows OCR of synthetic text");
        }
    }
}
