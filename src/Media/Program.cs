#nullable enable
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;

try
{
    if(args.Length<1)return 2;
    if(args[0]=="record")return await Microphone.Record();
    if(args[0].StartsWith("spotify-"))
    {
        var manager=await Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var session=manager.GetSessions().FirstOrDefault(s=>s.SourceAppUserModelId.Equals("Spotify.exe",StringComparison.OrdinalIgnoreCase)
            || s.SourceAppUserModelId.StartsWith("SpotifyAB.SpotifyMusic_",StringComparison.OrdinalIgnoreCase)
            || s.SourceAppUserModelId.Equals("Spotify",StringComparison.OrdinalIgnoreCase));
        if(session==null)return 9;
        bool ok=args[0] switch
        {
            "spotify-next"=>await session.TrySkipNextAsync(),
            "spotify-back"=>await session.TrySkipPreviousAsync(),
            "spotify-pause"=>await session.TryTogglePlayPauseAsync(),
            "spotify-details"=>true,
            _=>false
        };
        if(!ok)return 10;
        var track=await session.TryGetMediaPropertiesAsync();
        await Console.OpenStandardOutput().WriteAsync(Encoding.UTF8.GetBytes(track.Title+"  ·  "+track.Artist));
        return 0;
    }
    using var buffer = new InMemoryRandomAccessStream();
    using(var input=Console.OpenStandardInput())
    {
        byte[] bytes=new byte[65536];
        int read;
        while((read=await input.ReadAsync(bytes))!=0)
        {
            if(buffer.Size+(uint)read>64*1024*1024)return 3;
            await buffer.WriteAsync(bytes.AsBuffer(0,read));
        }
    }
    buffer.Seek(0);
    using var output=Console.OpenStandardOutput();
    using var image=new InMemoryRandomAccessStream();
    if(args[0]=="pdf")
    {
        var doc=await PdfDocument.LoadFromStreamAsync(buffer);
        if(doc.PageCount==0)return 4;
        uint index=uint.Parse(args.ElementAtOrDefault(1)??"0");
        if(index>=doc.PageCount)return 5;
        using var page=doc.GetPage(index);
        var ratio=1400.0/Math.Max(page.Size.Width,page.Size.Height);
        await page.RenderToStreamAsync(image,new PdfPageRenderOptions
        {
            DestinationWidth=Math.Max(1,(uint)(page.Size.Width*ratio)),DestinationHeight=Math.Max(1,(uint)(page.Size.Height*ratio))
        });
        await output.WriteAsync(BitConverter.GetBytes(doc.PageCount));
    }
    else
    {
        var decoder=await BitmapDecoder.CreateAsync(buffer);
        if((long)decoder.PixelWidth*decoder.PixelHeight>120_000_000)return 6;
        bool recognize=args[0] is "ocr" or "ocr-fast" or "ocr-detailed";
        var engine=recognize?OcrEngine.TryCreateFromUserProfileLanguages():null;
        if(recognize && engine==null)return 7;
        uint max=engine==null?(args[0]=="qr"?3072u:1500u):OcrEngine.MaxImageDimension;
        if(args[0]=="ocr-fast")max=Math.Min(1680u,max);
        var ratio=Math.Min(args[0]=="ocr-detailed"?2.0:1.0,(double)max/Math.Max(decoder.PixelWidth,decoder.PixelHeight));
        using var bitmap=await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied,
            new BitmapTransform{ScaledWidth=Math.Max(1,(uint)(decoder.PixelWidth*ratio)),ScaledHeight=Math.Max(1,(uint)(decoder.PixelHeight*ratio))},
            ExifOrientationMode.RespectExifOrientation,ColorManagementMode.DoNotColorManage);
        if(args[0]=="qr")
        {
            var reader=new ZXing.BarcodeReaderGeneric
            {
                AutoRotate=true,
                Options=new ZXing.Common.DecodingOptions{PossibleFormats=[ZXing.BarcodeFormat.QR_CODE],TryHarder=true,TryInverted=true}
            };
            byte[] pixels=new byte[checked(bitmap.PixelHeight*bitmap.PixelWidth*4)];
            bitmap.CopyToBuffer(pixels.AsBuffer());
            var result=reader.Decode(pixels,bitmap.PixelWidth,bitmap.PixelHeight,ZXing.RGBLuminanceSource.BitmapFormat.BGRA32);
            if(result?.Text is string text)await output.WriteAsync(Encoding.UTF8.GetBytes(text));
            return 0;
        }
        if(engine!=null)
        {
            var result=await engine.RecognizeAsync(bitmap);
            await output.WriteAsync(Encoding.UTF8.GetBytes(string.Join(Environment.NewLine,result.Lines.Select(x=>x.Text))));
            return 0;
        }
        var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId,image);
        encoder.SetSoftwareBitmap(bitmap);
        await encoder.FlushAsync();
    }
    if(image.Size>24*1024*1024)return 8;
    image.Seek(0);
    using var view=image.AsStreamForRead();
    await view.CopyToAsync(output);
    return 0;
}
catch(Exception){return 1;}
