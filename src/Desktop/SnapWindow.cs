using System.Windows.Controls.Primitives;
using Rect=Lumen.Windows.Native.Rect;

namespace Lumen;

internal sealed class SnapWindow:ToolWindow
{
    internal string? Choice;
    internal static readonly string[] Positions=["Left Half","Right Half","Top Half","Bottom Half",
        "Top Left Quarter","Top Right Quarter","Bottom Left Quarter","Bottom Right Quarter",
        "Left Third","Middle Third","Right Third","Maximize",
        "Left Two Thirds","Right Two Thirds","Center","Next Monitor"];
    public SnapWindow(string name):base("Arrange window",530)
    {
        var app=Add(Studio.Text(name,13,"Muted"));app.Margin=new(0,0,0,12);app.ToolTip=name;
        var grid=Add(new UniformGrid{Columns=4,Rows=4,Margin=new(-4,0,-4,0)});
        for(int i=0;i<Positions.Length;i++)
        {
            string command=Positions[i];
            var area=new Rect{Right=72,Bottom=42};
            var tile=command switch
            {
                "Center"=>new Rect{Left=14,Top=7,Right=58,Bottom=35},
                "Next Monitor"=>new Rect{Left=38,Top=7,Right=68,Bottom=35},
                _=>WindowsManager.Target(area,area,command)
            };
            var surface=new Canvas{Width=72,Height=42};
            var frame=new Border{CornerRadius=new(6),Child=surface,BorderThickness=new(1),Padding=new(2),HorizontalAlignment=HorizontalAlignment.Center};
            frame.SetResourceReference(Border.BorderBrushProperty,"Rule");
            frame.SetResourceReference(Border.BackgroundProperty,"Inset");
            var fill=new Border{Width=Math.Max(6,tile.Right-tile.Left),Height=Math.Max(6,tile.Bottom-tile.Top),CornerRadius=new(4),Opacity=.78};
            fill.SetResourceReference(Border.BackgroundProperty,"Accent");
            Canvas.SetLeft(fill,tile.Left);Canvas.SetTop(fill,tile.Top);
            surface.Children.Add(fill);
            if(command=="Next Monitor")
            {
                var arrow=Studio.Symbol("\uE72A",12,"Ink");
                Canvas.SetLeft(arrow,12);Canvas.SetTop(arrow,14);
                surface.Children.Add(arrow);
            }
            var content=new StackPanel();
            content.Children.Add(frame);
            string caption=command.Replace(" Quarter","").Replace(" Half","").Replace(" Two Thirds"," 2/3");
            string shortcut=i<9?(i+1).ToString():"";
            var label=Studio.Text(shortcut==""?caption:$"{shortcut} · {caption}",12);
            label.TextAlignment=TextAlignment.Center;label.Margin=new(0,6,0,0);content.Children.Add(label);
            var button=Studio.Describe(new Button{Content=content,ToolTip=command,Style=(Style)FindResource("QuietButton"),Padding=new(4,8,4,7),Margin=new(2)},command);
            button.Click+=(_,_)=>{Choice=command;DialogResult=true;};
            grid.Children.Add(button);
        }
        Text("Use arrows or keys 1–9 to pick a position. Enter applies. Esc cancels.");
        Loaded+=(_,_)=>grid.Children[0].Focus();
        PreviewKeyDown+=(_,e)=>{
            if(Keyboard.Modifiers!=ModifierKeys.None)return;
            if(e.Key is >=Key.D1 and <=Key.D9)
            {
                int idx=e.Key-Key.D1;
                if(idx<Positions.Length){Choice=Positions[idx];DialogResult=true;e.Handled=true;return;}
            }
            if(Keyboard.FocusedElement is not Button b)return;
            int step=e.Key switch{Key.Left=>-1,Key.Right=>1,Key.Up=>-4,Key.Down=>4,_=>0};
            if(step==0)return;
            int index=grid.Children.IndexOf(b);
            grid.Children[(index+step+Positions.Length)%Positions.Length].Focus();
            e.Handled=true;
        };
    }
}
