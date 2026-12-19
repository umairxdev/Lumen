using System.Runtime.InteropServices;
using System.Text;
using Drawing = System.Drawing;
using PixelRect = System.Drawing.Rectangle;
using System.Windows.Shapes;
using Path = System.IO.Path;

namespace Lumen;

public sealed class RegionPicker : Forms.Form
{
    Drawing.Point origin;
    public PixelRect Area;
    public RegionPicker()
    {
        FormBorderStyle=Forms.FormBorderStyle.None;
        StartPosition=Forms.FormStartPosition.Manual;
        Bounds=Forms.SystemInformation.VirtualScreen;
        TopMost=true;ShowInTaskbar=false;
        BackColor=Drawing.Color.Black;
        Opacity=.28;
        Cursor=Forms.Cursors.Cross;
        DoubleBuffered=true;
        KeyDown+=(_,e)=> { if(e.KeyCode==Forms.Keys.Escape) DialogResult=Forms.DialogResult.Cancel; };
        MouseDown+=(_,e)=> {origin=Forms.Cursor.Position;Capture=true;};
        MouseMove+=(_,e)=>
        {
            if(!Capture)return;
            Area=CaptureWindow.Box(origin,Forms.Cursor.Position);
            Invalidate();
        };
        MouseUp+=(_,e)=> { Capture=false; DialogResult=Area.Width>=2 && Area.Height>=2?Forms.DialogResult.OK:Forms.DialogResult.Cancel; };
        Paint+=(_,e)=>e.Graphics.FillRectangle(Drawing.Brushes.White,RectangleToClient(Area));
    }
}

public sealed class CaptureWindow : ToolWindow
{
    [DllImport("dwmapi")] static extern int DwmFlush();
    readonly Image view;
    readonly TextBox text;
    readonly Rectangle selection=new() { Stroke=Brushes.DeepSkyBlue,StrokeThickness=2,Visibility=Visibility.Collapsed,IsHitTestVisible=false };
    byte[] png;
    Point origin;
    PixelRect region;
    int width,height;
    public static PixelRect Box(Drawing.Point a,Drawing.Point b)=>PixelRect.FromLTRB(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Max(a.X,b.X),Math.Max(a.Y,b.Y));
    public static async Task<byte[]?> Grab(string mode,nint target)
    {
        await Task.Delay(180);
        PixelRect area;
        if(mode=="region" || mode=="ocr")
        {
            using var picker=new RegionPicker();
            if(picker.ShowDialog()!=Forms.DialogResult.OK)return null;
            area=picker.Area;
            picker.Hide();
            await Task.Delay(150);
        }
        else if(mode=="screen" || mode=="color") area=Forms.Screen.FromHandle(target).Bounds;
        else
        {
            var window=await Task.Run(()=>WindowsManager.Inspect(target)) ?? throw new InvalidOperationException("No foreground window.");
            var r=window.Bounds;
            area=PixelRect.Intersect(PixelRect.FromLTRB(r.Left,r.Top,r.Right,r.Bottom),Forms.SystemInformation.VirtualScreen);
        }
        if(area.Width<=0 || area.Height<=0 || (long)area.Width*area.Height>40000000)throw new InvalidOperationException("Choose a smaller visible region.");
        return await Task.Run(()=>
        {
            DwmFlush();
            using var image=new Drawing.Bitmap(area.Width,area.Height,Drawing.Imaging.PixelFormat.Format32bppRgb);
            using var g=Drawing.Graphics.FromImage(image);
            g.CopyFromScreen(area.Location,Drawing.Point.Empty,area.Size,Drawing.CopyPixelOperation.SourceCopy);
            return Encode(image);
        });
    }
    static byte[] Encode(Drawing.Bitmap image)
    {
        using var stream=new MemoryStream();
        image.Save(stream,Drawing.Imaging.ImageFormat.Png);
        return stream.ToArray();
    }
    public static byte[] Modify(byte[] input,PixelRect rect,string mode)
    {
        using var stream=new MemoryStream(input);
        using var bitmap=new Drawing.Bitmap(stream);
        if(mode=="crop")
        {
            using var part=bitmap.Clone(rect,Drawing.Imaging.PixelFormat.Format32bppRgb);
            return Encode(part);
        }
        using var pen=new Drawing.Pen(Drawing.Color.FromArgb(255,55,72),Math.Max(3,bitmap.Width/450));
        using var g=Drawing.Graphics.FromImage(bitmap);
        if(mode=="redact")g.FillRectangle(Drawing.Brushes.Black,rect);
        else g.DrawRectangle(pen,rect);
        return Encode(bitmap);
    }
    public CaptureWindow(byte[] data,string mode):base(mode=="color"?"Pick a color":"Capture",790)
    {
        png=data;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Text("Drag to select an area, then crop, mark or redact. Click a pixel to read its color.");
        var grid=Add(new Grid { MaxHeight=380,HorizontalAlignment=HorizontalAlignment.Center });
        view=new Image { Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly };
        grid.Children.Add(view);
        var layer=new Canvas { IsHitTestVisible=false };
        layer.Children.Add(selection);
        grid.Children.Add(layer);
        view.MouseLeftButtonDown+=(_,e)=>{origin=e.GetPosition(view);view.CaptureMouse();};
        view.MouseMove+=(_,e)=>
        {
            if(!view.IsMouseCaptured)return;
            var end=e.GetPosition(view);
            var box=new Rect(origin,end);
            box.Intersect(new Rect(0,0,view.ActualWidth,view.ActualHeight));
            if(box.IsEmpty)return;
            Canvas.SetLeft(selection,box.Left);Canvas.SetTop(selection,box.Top);
            selection.Width=box.Width;selection.Height=box.Height;selection.Visibility=Visibility.Visible;
        };
        text=Field("Editable text or color","",3);
        view.MouseLeftButtonUp+=(_,e)=>
        {
            view.ReleaseMouseCapture();
            Drawing.Point Map(Point point)=>new(Math.Clamp((int)(point.X*width/view.ActualWidth),0,width-1),Math.Clamp((int)(point.Y*height/view.ActualHeight),0,height-1));
            var p=Map(origin);
            region=Box(p,Map(e.GetPosition(view)));
            if(region.Width<2 || region.Height<2)
            {
                selection.Visibility=Visibility.Collapsed;
                byte[] pixel=new byte[4];
                ((System.Windows.Media.Imaging.BitmapSource)view.Source).CopyPixels(new Int32Rect(p.X,p.Y,1,1),pixel,4,0);
                text.Text=$"#{pixel[2]:X2}{pixel[1]:X2}{pixel[0]:X2}";
            }
        };
        Bar(Make("Crop",()=>Edit("crop")),Make("Mark",()=>Edit("mark")),Make("Redact",()=>Edit("redact")),
            Make("Read text",Ocr),Make("Copy text",()=>AppState.ClipboardService.Copy(Lumen.Windows.Clip.FromText(text.Text))));
        Bar(Make("Copy image",()=>AppState.ClipboardService.Copy(new("Image","Capture",png))),
            Make("Save PNG…",async ()=>
            {
                var picker=new Microsoft.Win32.SaveFileDialog { Filter="PNG|*.png",FileName=$"Capture {DateTime.Now:yyyy-MM-dd HHmmss}.png" };
                if(picker.ShowDialog(this)==true) await File.WriteAllBytesAsync(picker.FileName,png,Stop.Token);
            }));
        Finish();
        Loaded+=async (_,_)=>{try {await ShowImage();if(mode=="ocr")await Ocr();}catch(Exception e){Feedback.Text=e.Message;}};
        Closed+=(_,_)=>{view.Source=null;png=[];};
    }
    async Task Edit(string mode)
    {
        if(region.Width<2||region.Height<2)throw new InvalidOperationException("Drag a selection first.");
        var input=png;
        var rect=region;
        var result=await Task.Run(()=>Modify(input,rect,mode));
        if(Stop.IsCancellationRequested||png!=input)return;
        png=result;text.Clear();
        await ShowImage();
    }
    async Task ShowImage()
    {
        var bitmap=await Task.Run(()=>ClipboardAccess.Image(png));
        if(Stop.IsCancellationRequested)return;
        width=bitmap.PixelWidth;height=bitmap.PixelHeight;
        view.Source=bitmap;
        region=default;
        selection.Visibility=Visibility.Collapsed;
        Feedback.Text=$"{width} × {height} · In memory";
    }
    async Task Ocr()
    {
        var input=png;
        Feedback.Text="Reading with Windows OCR…";
        var bytes=await Task.Run(()=>MediaClient.Run("ocr",input,Stop.Token));
        if(input!=png || Stop.IsCancellationRequested)return;
        text.Text=Encoding.UTF8.GetString(bytes);
        Feedback.Text=text.Text==""?"No text detected.":"Ready to edit.";
    }
}
