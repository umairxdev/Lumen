using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace Lumen;

/// <summary>Shared controls for the launcher’s auxiliary windows.</summary>
internal static class Studio
{
    static bool smoothScrollInstalled;
    public static void InstallSmoothScroll()
    {
        if(smoothScrollInstalled)return;
        smoothScrollInstalled=true;
        EventManager.RegisterClassHandler(typeof(ScrollViewer),UIElement.PreviewMouseWheelEvent,
            new MouseWheelEventHandler(OnSmoothWheel),false);
    }
    static void OnSmoothWheel(object sender,MouseWheelEventArgs e)
    {
        if(e.Handled || e.Delta==0 || (Keyboard.Modifiers & ModifierKeys.Control)!=0)return;
        if(sender is not ScrollViewer sv || sv.ScrollableHeight<=0)return;
        bool pixel=!sv.CanContentScroll || sv.TemplatedParent is TextBoxBase;
        if(!pixel && sv.TemplatedParent is DependencyObject host && VirtualizingPanel.GetScrollUnit(host)==ScrollUnit.Pixel)
            pixel=true;
        if(!pixel)return;
        double step=Math.Max(36,Theme.Current.RowHeight);
        double next=Math.Clamp(sv.VerticalOffset-(e.Delta/120.0)*step,0,sv.ScrollableHeight);
        if(Math.Abs(next-sv.VerticalOffset)>0.01)
        {
            sv.ScrollToVerticalOffset(next);
            e.Handled=true;
        }
    }
    public static void PositionPhysical(Window window,int x,int y,double scale)
    {
        var hwnd=new WindowInteropHelper(window).Handle;
        if(hwnd!=0)Native.SetWindowPos(hwnd,0,x,y,0,0,0x15);
        else { window.Left=x/scale; window.Top=y/scale; }
    }
    public static TextBlock Text(string value,double size=13,string color="Ink",bool strong=false)
    {
        var label=new TextBlock{Text=value,FontSize=size,VerticalAlignment=VerticalAlignment.Center,
            FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis};
        label.SetResourceReference(TextBlock.ForegroundProperty,color);
        return label;
    }
    public static TextBlock Symbol(string glyph,double size=15,string color="Muted")
    {
        var label=Text(glyph,size,color);
        label.FontFamily=new("Segoe Fluent Icons, Segoe MDL2 Assets");
        label.HorizontalAlignment=HorizontalAlignment.Center;
        return label;
    }
    public static T Describe<T>(T element,string name) where T:FrameworkElement
    {
        AutomationProperties.SetName(element,name);
        return element;
    }
    public static Button Icon(string glyph,string name,Action click,double size=14)
    {
        var b=Describe(new Button {Content=Symbol(glyph,size,"Ink"),ToolTip=name,Width=30,Height=30,
            Padding=new(0),Style=(Style)Application.Current.FindResource("QuietButton")},name);
        b.Click+=(_,_)=>click();
        return b;
    }
    public static Button Small(string text,Action click)
    {
        var b=new Button{Content=text,FontSize=12.5,Padding=new(11,4,11,4),MinHeight=28};
        b.Click+=(_,_)=>click();
        return b;
    }
    public static void Draggable(Window window,UIElement area)
    {
        area.MouseLeftButtonDown+=(_,e)=>{
            if(e.LeftButton!=MouseButtonState.Pressed)return;
            for(DependencyObject? node=e.OriginalSource as DependencyObject;node!=null && node!=area;)
            {
                if(node is ButtonBase or TextBoxBase or Selector or PasswordBox or Thumb or ScrollBar)return;
                node=node is Visual?VisualTreeHelper.GetParent(node):LogicalTreeHelper.GetParent(node);
            }
            if(e.ClickCount==2 && window.ResizeMode==ResizeMode.CanResize)
                window.WindowState=window.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
            else if(window.WindowState==WindowState.Normal)window.DragMove();
        };
    }
    public static void Dock(DockPanel root,UIElement child,Dock side)
    {
        DockPanel.SetDock(child,side);root.Children.Add(child);
    }
    public static StackPanel Group(Panel parent,string title="",string description="")
    {
        if(title.Length>0)
        {
            var heading=Text(title,12,"Muted",true);
            heading.Margin=new(3,parent.Children.Count>0?22:0,0,8);
            parent.Children.Add(heading);
        }
        var group=new StackPanel();
        var shell=new Border {CornerRadius=new(10),Child=group,BorderThickness=new(1),Padding=new(13,0,13,0)};
        shell.SetResourceReference(Border.BackgroundProperty,"Inset");
        shell.SetResourceReference(Border.BorderBrushProperty,"Hairline");
        parent.Children.Add(shell);
        if(description!="")
        {
            var note=Text(description,12,"Muted");note.TextWrapping=TextWrapping.Wrap;note.LineHeight=17;note.Margin=new(4,7,6,0);
            parent.Children.Add(note);
        }
        return group;
    }
    public static void Rule(Panel parent)
    {
        var line=new Border {Height=1};
        line.SetResourceReference(Border.BackgroundProperty,"Hairline");
        parent.Children.Add(line);
    }
    public static FrameworkElement Row(Panel parent,string title,FrameworkElement control,string hint="",string glyph="")
    {
        var row=new DockPanel{MinHeight=44,Margin=new(0,1,0,1),Background=Brushes.Transparent};
        if(parent.Children.Count>0)Rule(parent);
        if(glyph!="")
        {
            var icon=Symbol(glyph,15);icon.Width=20;icon.Margin=new(0,0,10,0);
            Dock(row,icon,System.Windows.Controls.Dock.Left);
        }
        control.VerticalAlignment=VerticalAlignment.Center;
        if(string.IsNullOrEmpty(AutomationProperties.GetName(control)))Describe(control,title);
        Dock(row,control,System.Windows.Controls.Dock.Right);
        var words=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new(0,9,12,9)};
        var label=Text(title,13.5);label.TextWrapping=TextWrapping.Wrap;
        words.Children.Add(label);
        if(hint.Length>0)
        {
            var note=Text(hint,12,"Muted");note.TextWrapping=TextWrapping.Wrap;note.LineHeight=16;note.Margin=new(0,2,0,0);
            words.Children.Add(note);
            AutomationProperties.SetHelpText(control,hint);
        }
        row.Children.Add(words);
        parent.Children.Add(row);
        if(control is CheckBox toggle)
        {
            words.Background=Brushes.Transparent;
            words.MouseLeftButtonUp+=(_,e)=>{if(toggle.IsEnabled){toggle.Focus();toggle.IsChecked=toggle.IsChecked!=true;e.Handled=true;}};
        }
        return row;
    }
    public static CheckBox Switch(bool value,Action<bool>? change=null)
    {
        var check=new CheckBox{IsChecked=value,Style=(Style)Application.Current.FindResource("Switch"),Cursor=Cursors.Hand};
        if(change!=null){check.Checked+=(_,_)=>change(true);check.Unchecked+=(_,_)=>change(false);}
        return check;
    }
    public static ComboBox Options(string[] values,string current,Action<string> change,double width=162)
    {
        var c=new ComboBox{ItemsSource=values,Width=width,FontSize=12.5,MinHeight=29,SelectedItem=current};
        c.SelectionChanged+=(_,_)=>{if(c.SelectedItem is string value)change(value);};
        return c;
    }
    public static Grid Search(out TextBox input,string label,double size=13,bool framed=true)
    {
        var grid=new Grid();
        var shell=new Border{CornerRadius=new(7),BorderThickness=new(framed?1:0)};
        if(framed)shell.SetResourceReference(Border.BackgroundProperty,"Inset");
        shell.SetResourceReference(Border.BorderBrushProperty,"Hairline");
        grid.Children.Add(shell);
        var icon=Symbol("\uE721",size-1);icon.HorizontalAlignment=HorizontalAlignment.Left;icon.Margin=new(10,0,0,0);
        grid.Children.Add(icon);
        var prompt=Text(label,size,"Muted");prompt.Margin=new(35,0,6,0);prompt.IsHitTestVisible=false;
        grid.Children.Add(prompt);
        input=Describe(new TextBox{Height=34,Padding=new(0),VerticalContentAlignment=VerticalAlignment.Center,
            FontSize=size,Margin=new(30,0,6,0),BorderThickness=new(0),Background=Brushes.Transparent},label);
        var box=input;
        box.TextChanged+=(_,_)=>prompt.Visibility=box.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        if(framed)
        {
            box.GotKeyboardFocus+=(_,_)=>shell.SetResourceReference(Border.BorderBrushProperty,"Accent");
            box.LostKeyboardFocus+=(_,_)=>shell.SetResourceReference(Border.BorderBrushProperty,"Hairline");
        }
        grid.MouseLeftButtonDown+=(_,_)=>box.Focus();
        grid.Children.Add(box);
        return grid;
    }
    public static Button Route(string label,string glyph,Action open,string detail="")
    {
        var content=new DockPanel {LastChildFill=true};
        var icon=Symbol(glyph,15,"Muted");icon.Width=20;icon.Margin=new(0,0,10,0);Dock(content,icon,System.Windows.Controls.Dock.Left);
        Dock(content,Symbol("\uE76C",10),System.Windows.Controls.Dock.Right);
        if(detail!="")
        {
            var sub=Text(detail,12,"Muted");sub.Margin=new(12,0,10,0);Dock(content,sub,System.Windows.Controls.Dock.Right);
        }
        content.Children.Add(Text(label,13.5));
        var b=Describe(new Button{Content=content,Style=(Style)Application.Current.FindResource("QuietButton"),Height=44,Padding=new(1,0,3,0)},label);
        b.Click+=(_,_)=>open();
        return b;
    }
    public static void Link(Panel parent,string label,string glyph,Action open,string detail="")
    {
        if(parent.Children.Count>0)Rule(parent);
        parent.Children.Add(Route(label,glyph,open,detail));
    }
}

/// <summary>Auxiliary surfaces share the palette’s edge, fallback and physical-pixel geometry.</summary>
internal sealed class StudioFrame
{
    static readonly Brush ShadowOuter=Freeze(new SolidColorBrush(Color.FromArgb(10,0,0,0)));
    static readonly Brush ShadowMid=Freeze(new SolidColorBrush(Color.FromArgb(19,0,0,0)));
    static readonly Brush ShadowInner=Freeze(new SolidColorBrush(Color.FromArgb(26,0,0,0)));
    static readonly List<StudioFrame> OpenFrames=[];
    static T Freeze<T>(T value) where T:Freezable { if(value.CanFreeze)value.Freeze(); return value; }
    public static void RefreshAll() { foreach(var frame in OpenFrames.ToArray())frame.Refresh(); }

    readonly Window window;
    readonly Grid outer;
    readonly Border surface;
    Glass? glass;
    bool closed,suspended;
    public void Suspend(){suspended=true;glass?.Hide();}
    public void Resume(){suspended=false;Refresh();}
    public StudioFrame(Window window,UIElement body,bool resizable=false)
    {
        this.window=window;
        window.FontFamily=new("Segoe UI Variable Text, Segoe UI");
        window.FontSize=13.5;
        window.WindowStyle=WindowStyle.None;
        window.ResizeMode=resizable?ResizeMode.CanResize:ResizeMode.NoResize;
        window.AllowsTransparency=true;window.Background=Brushes.Transparent;
        window.SetResourceReference(Control.ForegroundProperty,"Ink");
        window.UseLayoutRounding=true;
        window.MaxWidth=Math.Max(320,SystemParameters.WorkArea.Width);
        window.MaxHeight=Math.Max(300,SystemParameters.WorkArea.Height-12);
        outer=new Grid{Margin=new(14)};
        outer.Children.Add(new Border{CornerRadius=new(23),Margin=new(-8,-3,-8,-11),Background=ShadowOuter});
        outer.Children.Add(new Border{CornerRadius=new(20),Margin=new(-4,-2,-4,-6),Background=ShadowMid});
        outer.Children.Add(new Border{CornerRadius=new(18),Margin=new(-2,-1,-2,-3),Background=ShadowInner});
        var inner=new Grid();
        var rim=new Border{CornerRadius=new(15),IsHitTestVisible=false};
        rim.SetResourceReference(Border.BackgroundProperty,"Rim");
        inner.Children.Add(rim);inner.Children.Add(body);
        surface=new Border {CornerRadius=new(16),BorderThickness=new(1),Child=inner};
        surface.SetResourceReference(Border.BackgroundProperty,"Panel");
        surface.SetResourceReference(Border.BorderBrushProperty,"GlassEdge");
        outer.Children.Add(surface);
        window.Content=outer;
        if(resizable)
        {
            System.Windows.Shell.WindowChrome.SetWindowChrome(window,new System.Windows.Shell.WindowChrome{
                CaptionHeight=0,CornerRadius=new(0),GlassFrameThickness=new(0),ResizeBorderThickness=new(16),UseAeroCaptionButtons=false});
        }
        OpenFrames.Add(this);
        window.Loaded+=(_,_)=>{UpdateBounds();Refresh();};
        window.SizeChanged+=(_,_)=>Refresh();
        window.LocationChanged+=(_,_)=>{UpdateBounds();if(window.IsVisible && !suspended && window.WindowState!=WindowState.Minimized)glass?.Show();};
        window.DpiChanged+=(_,_)=>window.Dispatcher.InvokeAsync(()=>{UpdateBounds();Refresh();});
        window.StateChanged+=(_,_)=>
        {
            if(window.WindowState==WindowState.Minimized){glass?.Hide();return;}
            bool max=window.WindowState==WindowState.Maximized;
            outer.Margin=max?new(0):new(14);
            surface.CornerRadius=max?new(0):new(16);
            Refresh();
        };
        window.IsVisibleChanged+=(_,_)=>{if(!window.IsVisible)glass?.Hide();else Refresh();};
        window.Closed+=(_,_)=>{closed=true;OpenFrames.Remove(this);glass?.Dispose();};
    }
    void UpdateBounds()
    {
        var hwnd=new WindowInteropHelper(window).Handle;
        if(hwnd==0)return;
        nint monitor=Native.MonitorFromWindow(hwnd,2);
        var info=new Native.Monitor{Size=Marshal.SizeOf<Native.Monitor>()};
        if(!Native.GetMonitorInfo(monitor,ref info))return;
        double scale=Native.GetDpiForMonitor(monitor,0,out uint dpi,out _)==0?dpi/96.0:1;
        window.MaxWidth=Math.Max(320,(info.Work.Right-info.Work.Left)/scale);
        window.MaxHeight=Math.Max(300,(info.Work.Bottom-info.Work.Top)/scale-12);
    }
    public void Refresh()
    {
        if(closed || suspended || !window.IsVisible || !window.IsLoaded || window.ActualHeight<40 || window.WindowState==WindowState.Minimized)return;
        glass??=new(new WindowInteropHelper(window).Handle);
        double scale=VisualTreeHelper.GetDpi(window).DpiScaleX;
        int Px(double value)=>(int)Math.Round(value*scale);
        int margin=window.WindowState==WindowState.Maximized?0:14;
        int radius=window.WindowState==WindowState.Maximized?0:16;
        bool active=glass.Apply(Theme.Current.Glass && App.Current.Transparency && !SystemParameters.IsRemoteSession && !SystemParameters.HighContrast,
            Px(window.ActualWidth-margin*2),Px(window.ActualHeight-margin*2),Px(margin),Px(radius));
        surface.SetResourceReference(Border.BackgroundProperty,active?"SurfaceBrush":"Panel");
        if(active)glass.Show();
    }
}
