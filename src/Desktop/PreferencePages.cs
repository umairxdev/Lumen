using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using static Lumen.Studio;

namespace Lumen;

public partial class Settings
{
    void AppearancePage()
    {
        var current=app.Config;
        var style=current.Style;
        var swatches=new UniformGrid{Columns=4,Rows=(Appearance.Presets.Length+3)/4,Margin=new(-4,0,-4,0)};
        foreach(string name in Appearance.Presets)
        {
            var colors=name switch
            {
                "Pine"=>("#152725","#28433B","#80E6C2"),"Graphite"=>("#121315","#29292E","#DDDFE9"),
                "Dusk"=>("#2B1C25","#50313B","#FFAD94"),"Light"=>("#F9FAFD","#DFE9FA","#3561BE"),
                "Midnight"=>("#10192A","#203655","#83CAFF"),"Plum"=>("#211A28","#402F4B","#E2AEF9"),
                "Glacier"=>("#F2F6FC","#DEEAF7","#2855A6"),"Sage"=>("#F2F6F1","#D8E8DE","#20654E"),
                "Porcelain"=>("#FFFBEF","#EBE3D2","#92542A"),"High contrast"=>("#000000","#242424","#FFFF00"),
                "System"=>("#303647","#DDDFED","#A9BDF9"),_=>("#1C1D21","#343742","#94B4FF")
            };
            bool active=name==current.Theme;
            static Color ColorOf(string hex)=>(Color)ColorConverter.ConvertFromString(hex);
            var thumb=new Grid{Height=59};
            var gradient=new LinearGradientBrush(ColorOf(colors.Item2),ColorOf(colors.Item1),68);
            if(gradient.CanFreeze)gradient.Freeze();
            var scene=new StackPanel{Margin=new(10,8,10,8),VerticalAlignment=VerticalAlignment.Center};
            var accentSolid=new SolidColorBrush(ColorOf(colors.Item3));
            if(accentSolid.CanFreeze)accentSolid.Freeze();
            Brush accent=accentSolid;
            var rowGlow=new SolidColorBrush(ColorOf(colors.Item3)){Opacity=.14};
            if(rowGlow.CanFreeze)rowGlow.Freeze();
            for(int i=0;i<3;i++)
            {
                var line=new DockPanel{Height=i==0?14:12};
                var dot=new Border{Background=accent,Width=6,Height=6,CornerRadius=new(i==0?4:2),Margin=new(4,0,5,0),Opacity=i==0?.95:.7};
                Studio.Dock(line,dot,System.Windows.Controls.Dock.Left);
                var streak=new Border{Height=3,CornerRadius=new(2),Background=accent,
                    HorizontalAlignment=HorizontalAlignment.Left,Width=i==0?51:i==1?34:41,Opacity=i==1?.93:.53};
                line.Children.Add(streak);
                scene.Children.Add(new Border{CornerRadius=new(4),Child=line,Background=i==1?rowGlow:null});
            }
            thumb.Children.Add(new Border{CornerRadius=new(8),BorderThickness=new(active?2:1),
                Background=gradient,BorderBrush=(Brush)FindResource(active?"Accent":"GlassRule"),Child=scene});
            if(active)
            {
                var mark=Symbol("\uE73E",8,"OnAccent");
                var badge=new Border{Width=14,Height=14,CornerRadius=new(8),Child=mark,
                    HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new(0,6,6,0)};
                badge.SetResourceReference(BackgroundProperty,"Accent");
                thumb.Children.Add(badge);
            }
            var stack=new StackPanel();
            stack.Children.Add(thumb);
            var label=Studio.Text(name,12,active?"Ink":"Muted",active);label.HorizontalAlignment=HorizontalAlignment.Center;
            label.Margin=new(0,5,0,1);stack.Children.Add(label);
            var button=Describe(new Button{Content=stack,Margin=new(2,0,2,5),Padding=new(2),Style=(Style)FindResource("QuietButton")},name+" theme");
            AutomationProperties.SetItemStatus(button,active?"Selected":"");
            button.Click+=(_,_)=>{ApplyStyle(name,app.Config.Style with{Accent=""});RefreshPage();if(Page.Children[0] is UniformGrid grid) ((Button)grid.Children[Array.IndexOf(Appearance.Presets,name)]).Focus();};
            swatches.Children.Add(button);
        }
        Page.Children.Add(swatches);
        var g=Group(Page,"Launcher");
        Row(g,"Frosted glass",Switch(style.Glass,v=>ApplyStyle(app.Config.Theme,app.Config.Style with{Glass=v})),
            app.Transparency?"Uses Windows transparency when available.":"Transparency is off in Windows.");
        Row(g,"Show icons",Switch(style.Icons,v=>ApplyStyle(app.Config.Theme,app.Config.Style with{Icons=v})));
        var densities=new Dictionary<string,int>{{"Compact",34},{"Standard",40},{"Comfortable",48}};
        if(!densities.ContainsValue(style.RowHeight))densities.Add("Custom",style.RowHeight);
        Row(g,"Row spacing",Options(densities.Keys.ToArray(),densities.First(x=>x.Value==style.RowHeight).Key,v=>
            ApplyStyle(app.Config.Theme,app.Config.Style with{RowHeight=densities[v]})));
        Link(g,"Customize appearance","\uE790",()=>{
            var dialog=new ThemeEditor(new(1,app.Config.Theme,app.Config.Style));
            if(ShowTool(dialog))ApplyStyle(dialog.Pack.Name,dialog.Pack.Style);
            else {Theme.Apply(app.Config.Theme,app.Light);frame.Refresh();app.Palette.RefreshAppearance();}
            RefreshPage();
        },"Tint, typography and position");
        var widgets=Group(Page,"Launcher widgets","Visible only while the search field is empty. Agenda shows event titles.");
        void Widgets(Preferences next){Update(next);app.Palette.RefreshAppearance();}
        Row(widgets,"Clock and timers",Switch(current.ClockWidget,value=>Widgets(app.Config with{ClockWidget=value})));
        Row(widgets,"Upcoming event",Switch(current.AgendaWidget,value=>Widgets(app.Config with{AgendaWidget=value})));
    }
    void ApplyStyle(string name,Appearance style)
    {
        Update(app.Config with{Theme=name,Style=style});
        Theme.Apply(name,app.Light,style);frame.Refresh();app.Palette.RefreshAppearance();
    }
    void NotesPage()
    {
        var c=app.Config;
        var group=Group(Page,"Editor","Changes apply to newly opened notes.");
        Row(group,"Text size",Options(Enumerable.Range(12,11).Select(x=>x+" pt").ToArray(),Math.Clamp(c.NoteSize,12,22)+" pt",
            x=>Update(app.Config with{NoteSize=int.Parse(x.Split(' ')[0])}),104));
        Row(group,"Check spelling",Switch(c.NoteSpelling,x=>Update(app.Config with{NoteSpelling=x})));
        Row(group,"Open saved notes in preview",Switch(c.NotePreview,x=>Update(app.Config with{NotePreview=x})));
        Row(group,"Keep floating notes on top",Switch(c.NoteTop,x=>Update(app.Config with{NoteTop=x})));
        var commands=Group(Page,"Shortcuts");
        foreach(var id in new[]{"notes","new-note","daily"})BindRow(commands,id);
    }
    void FilesPage()
    {
        var g=Group(Page,"Index");
        var statusLine=Studio.Text(app.IndexState==""?"Ready":app.IndexState,12,"Muted");
        statusLine.Margin=new(4,6,6,0);
        Page.Children.Add(statusLine);
        void OnProgress(string state)=>Dispatcher.InvokeAsync(()=>statusLine.Text=state==""?"Ready":state);
        app.Files.Progress+=OnProgress;
        statusLine.Unloaded+=(_,_)=>app.Files.Progress-=OnProgress;
        Row(g,"Pause indexing",Switch(app.Config.Paused,async paused=>await Change(async ()=>{
            Update(app.Config with{Paused=paused});
            await app.Files.Configure(app.Config with{Roots=app.Roots});
        })));
        Row(g,"Read NTFS change journal",Switch(app.Config.Journal,async enabled=>await Change(async ()=>{
            Update(app.Config with{Journal=enabled});await app.Files.Configure(app.Config with{Roots=app.Roots});
        })),"Where available, track changes between launches.");
        FileLocations();
        var actions=Group(Page,"Maintenance");
        Link(actions,"Rebuild file index","\uE895",async ()=>{
            if(!Confirm("Rebuild search results from the folders listed here? Your files will not change."))return;
            if(app.Config.Paused){Notice("Resume indexing first.");return;}
            await Change(()=>app.Files.Configure(app.Config with{Roots=app.Roots},true));
        });
    }
    void BindRow(Panel group,string id)
    {
        if(app.LocalCatalog().FirstOrDefault(e=>e.Id==id) is not Entry item)return;
        var keys=app.Config.For(item);
        var label=new[]{keys.Alias,FormatKeys(keys.Shortcut)}.Where(x=>x!="").ToArray();
        Link(group,item.Title,"\uE765",()=>{if(ShowTool(new BindingEditor(item)))RefreshPage();},label.Length==0?"Assign":string.Join("  ·  ",label));
    }
}
