namespace Lumen;

public sealed class ThemeEditor : ToolWindow
{
    public ThemePack Pack { get; private set; }
    readonly TextBox accent;
    readonly ComboBox theme;
    readonly Slider size,height,position,opacity;
    readonly CheckBox icons,motion,blur,glass;
    readonly ResultLine first=new(),second=new();
    readonly Border sample;
    readonly TextBlock sampleText;
    readonly StackPanel options=new();
    bool loading;
    public ThemeEditor(ThemePack pack):base("Customize appearance",610)
    {
        Pack=pack;
        var paper=Add(new Border{Padding=new(34,17,34,17),CornerRadius=new(12),
            Background=new LinearGradientBrush(Color.FromRgb(57,104,139),Color.FromRgb(61,41,79),24)});
        var demo=new StackPanel();
        sample=new Border{Child=demo,CornerRadius=new(11),BorderThickness=new(1),Padding=new(6,3,6,6)};
        sample.SetResourceReference(Border.BorderBrushProperty,"GlassEdge");
        paper.Child=sample;
        sampleText=Studio.Text("Search apps and commands…",16,"Muted");
        sampleText.Margin=new(12,9,12,10);demo.Children.Add(sampleText);
        Studio.Rule(demo);
        var row=new Border{Child=first,CornerRadius=new(7),Padding=new(10,0,10,0),Margin=new(0,6,0,0)};
        row.SetResourceReference(Border.BackgroundProperty,"GlassSelection");
        demo.Children.Add(row);demo.Children.Add(new Border{Child=second,Padding=new(10,0,10,0)});
        var colors=Studio.Group(Form,"Color");
        theme=Studio.Options(Appearance.Presets,pack.Name,_=>Apply(),157);
        Studio.Row(colors,"Theme",theme);
        accent=Studio.Describe(new TextBox{Width=91,FontFamily=new("Consolas"),Padding=new(7,5,4,5),
            MaxLength=7,Margin=new(10,0,0,0),ToolTip="Use #RRGGBB or leave blank for the preset."},"Custom accent color");
        var choices=new StackPanel{Orientation=Orientation.Horizontal};
        foreach(var (name,color) in new[]{("Blue","#70A5FF"),("Mint","#46BD9A"),("Amber","#F0AC4B"),("Rose","#F4769E"),("Lilac","#AD8CF4")})
        {
            var swatch=new Border{Width=17,Height=17,CornerRadius=new(10),Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(color))};
            var button=Studio.Describe(new Button{Content=swatch,Style=(Style)FindResource("QuietButton"),Padding=new(4),ToolTip=name},name+" accent");
            button.Click+=(_,_)=>accent.Text=color;
            choices.Children.Add(button);
        }
        choices.Children.Add(accent);
        choices.Children.Add(Studio.Icon("\uE777","Use the theme accent",()=>accent.Clear(),12));
        Studio.Row(colors,"Accent",choices);
        Add(options);
        var columns=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Rows=1};
        options.Children.Add(columns);
        var left=new StackPanel{Margin=new(0,16,6,0)};var right=new StackPanel{Margin=new(6,16,0,0)};
        columns.Children.Add(left);columns.Children.Add(right);
        var type=Studio.Group(left,"Layout");
        size=Level(type,"Text size",12,18,"");
        height=Level(type,"Row height",34,52,"");
        position=Level(type,"From top",5,55,"%");
        opacity=Level(type,"Tint",56,100,"%");
        var effects=Studio.Group(right,"Effects");
        CheckBox Option(string label)
        {
            var toggle=Studio.Switch(false,_=>Apply());Studio.Row(effects,label,toggle);return toggle;
        }
        glass=Option("Frosted glass");
        icons=Option("Result icons");
        motion=Option("Animate hints");
        blur=Option("Soft shadow");
        accent.TextChanged+=(_,_)=>Apply();
        var save=Button("Use theme",()=>{if(Apply())DialogResult=true;});
        save.IsDefault=true;
        Bar(Button("Reset",()=>Load(new(1,"Dark",new()))),Make("Import theme…",Import),Make("Export theme…",Export),save);
        Finish();
        Load(pack);
    }
    Slider Level(Panel group,string title,int min,int max,string unit)
    {
        var editor=new StackPanel{Orientation=Orientation.Horizontal};
        var value=Studio.Text("",12,"Muted");
        value.Width=40;value.TextAlignment=TextAlignment.Right;
        var slider=Studio.Describe(new Slider{Minimum=min,Maximum=max,Width=107,Style=(Style)FindResource("Level"),
            IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,TickFrequency=1,SmallChange=1,LargeChange=2},title);
        value.Text=min+unit;
        slider.ValueChanged+=(_,_)=>{value.Text=((int)slider.Value)+unit;Apply();};
        editor.Children.Add(slider);editor.Children.Add(value);
        Studio.Row(group,title,editor);
        return slider;
    }
    void Load(ThemePack pack)
    {
        loading=true;Pack=pack;
        theme.SelectedItem=pack.Name;
        var s=pack.Style;
        accent.Text=s.Accent;size.Value=s.FontSize;height.Value=s.RowHeight;position.Value=s.Position;opacity.Value=s.Opacity;
        glass.IsChecked=s.Glass;icons.IsChecked=s.Icons;motion.IsChecked=s.Motion;blur.IsChecked=s.Blur;
        loading=false;Apply();
    }
    bool Apply()
    {
        if(loading || theme==null || glass==null || opacity==null)return false;
        var s=new Appearance(accent.Text.Trim(),(int)size.Value,(int)height.Value,(int)opacity.Value,(int)position.Value,
            icons.IsChecked==true,motion.IsChecked==true,blur.IsChecked==true,glass.IsChecked==true);
        if(!s.Valid()) { Feedback.Text="Use a six-digit hex color or clear the field.";return false; }
        Pack=Pack with { Name=(string)theme.SelectedItem,Style=s };
        Theme.Apply(Pack.Name,AppState.Light,s);
        options.IsEnabled=!Theme.Contrast;
        blur.IsEnabled=!s.Glass;
        opacity.IsEnabled=s.Glass;
        Feedback.Text=Theme.Contrast?"High contrast uses a solid surface and system colors.":
            s.Accent!="" && ((SolidColorBrush)FindResource("Accent")).Color!=(Color)ColorConverter.ConvertFromString(s.Accent)?
            "The preset accent gives better contrast on this background.":"";
        var current=Theme.Current;
        sampleText.FontSize=current.FontSize+3;
        sample.SetResourceReference(Border.BackgroundProperty,current.Glass?"SurfaceBrush":"Panel");
        first.Height=second.Height=current.RowHeight;
        first.Result=new(new(new("clips",Kind.Command,"Clipboard History","clips"),0,[0,1,2,3]),false,498);
        second.Result=new(new(new("notes",Kind.Command,"Search Notes","notes"),0,[]),false,498);
        Frame.Refresh();
        AppState.Palette.RefreshAppearance();
        return true;
    }
    async Task Import()
    {
        var picker=new Microsoft.Win32.OpenFileDialog {Filter="Theme JSON|*.json"};
        if(picker.ShowDialog(this)==true)
        {
            var next=await Task.Run(()=>new FileInfo(picker.FileName).Length<=16384?ThemePack.Read(File.ReadAllBytes(picker.FileName)):throw new FormatException("Theme too large."));
            if(!Stop.IsCancellationRequested)Load(next);
        }
    }
    async Task Export()
    {
        if(!Apply())return;
        var picker=new Microsoft.Win32.SaveFileDialog {Filter="Theme JSON|*.json",FileName=Pack.Name+".json"};
        if(picker.ShowDialog(this)==true)await Task.Run(()=>Disk.Save(picker.FileName,Pack,false));
    }
}

public partial class Palette
{
    internal void RefreshAppearance()
    {
        warmCatalog=null;
        if (!IsVisible) return;
        Position();
        Fit(Results.Items.Count,Rows.Take(lines).Count(x=>x.Section!=""));
        glass?.Show();
        ApplyShadow();
        foreach (var line in Descendants<ResultLine>(Results))line.InvalidateVisual();
        FetchIcons();
    }
    static readonly System.Windows.Media.Effects.DropShadowEffect SoftShadow = CreateShadow();
    static System.Windows.Media.Effects.DropShadowEffect CreateShadow()
    {
        var fx=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=15,ShadowDepth=3,Opacity=.24};
        fx.Freeze();return fx;
    }
    void ApplyShadow()
    {
        if(Theme.Current.Blur && !Theme.Current.Glass && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast && RenderCapability.Tier>=0x20000)
        {
            ShadowHost.Effect=SoftShadow;
            ShadowHost.Visibility=Visibility.Visible;
            StaticShadow.Visibility=Visibility.Collapsed;
        }
        else
        {
            ShadowHost.Effect=null;
            ShadowHost.Visibility=Visibility.Collapsed;
            StaticShadow.Visibility=Visibility.Visible;
        }
    }
}
