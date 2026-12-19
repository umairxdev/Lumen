using System.Runtime.InteropServices;
using System.Windows.Shapes;
using System.Windows.Media.Imaging;

namespace Lumen;

public partial class Palette
{
    [DllImport("user32")] static extern nint WindowFromPoint(System.Drawing.Point pt);
    // Isolated gallery fixture. Use a private, opaque test chart for the compositor, never a user's wallpaper.
    async Task MaterialTest(string filename="material.png",bool complete=false)
    {
        if(Environment.GetEnvironmentVariable("LUMEN_ISOLATED_TEST")=="1")return;
        var handle=new WindowInteropHelper(this).Handle;
        var scale=VisualTreeHelper.GetDpi(this).DpiScaleX;
        var point=Body.PointToScreen(new(0,0));
        var artwork=new Grid { ClipToBounds=true,Background=new LinearGradientBrush(Color.FromRgb(19,36,63),Color.FromRgb(21,22,38),65) };
        foreach (var (color,x,y,w,h) in new[]{("#164874",-50,5,665,520),("#286C98",-100,55,655,465),("#3EA3B9",-150,107,640,430),("#75D4D2",-190,155,580,385),("#142D50",265,235,830,450),("#245D85",340,290,760,450)})
        {
            var fill=new LinearGradientBrush((Color)ColorConverter.ConvertFromString(color),Color.FromRgb(9,22,51),85);
            var oval=new Ellipse { Width=w,Height=h,Fill=fill,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,
                RenderTransform=new RotateTransform(-22,w/2,h/2),Margin=new Thickness(x,y,0,0) };
            artwork.Children.Add(oval);
        }
        double w1=Body.ActualWidth+100,h1=(complete?Height-28:Body.ActualHeight)+100;
        var backdrop=new Window { WindowStyle=WindowStyle.None,ShowActivated=false,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
            Topmost=true,Width=w1+20,Height=h1+20,Left=point.X/scale-60,Top=point.Y/scale-60,Content=artwork };
        try
        {
            backdrop.Show();
            var rear=new WindowInteropHelper(backdrop).Handle;
            Native.SetWindowPos(rear,Theme.Current.Glass && app.Transparency ? glass!.Handle : handle,(int)(point.X-60*scale),(int)(point.Y-60*scale),(int)((w1+20)*scale),(int)((h1+20)*scale),0x10);
            await Task.Delay(450);
            if(!IsVisible || Native.GetForegroundWindow()!=handle)return;
            int x0=(int)(point.X-50*scale),y0=(int)(point.Y-50*scale),width=(int)(w1*scale),height=(int)(h1*scale);
            for(int dy=0;dy<=height;dy+=15)
            for(int dx=0;dx<=width;dx+=15)
            {
                var visible=WindowFromPoint(new(x0+dx,y0+dy));
                if(visible!=rear && visible!=handle && (glass==null || visible!=glass.Handle))return;
            }
            using var screen=new System.Drawing.Bitmap(width,height);
            using(var g=System.Drawing.Graphics.FromImage(screen))g.CopyFromScreen(x0,y0,0,0,screen.Size);
            if(Native.GetForegroundWindow()!=handle)return;
            using var stream=new MemoryStream();
            screen.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
            var frame=ClipboardAccess.Image(stream.ToArray(),1170);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(frame));
            using var file=File.Create(System.IO.Path.Combine(app.Root,filename));
            encoder.Save(file);
        }
        finally {backdrop.Close();}
    }
}
