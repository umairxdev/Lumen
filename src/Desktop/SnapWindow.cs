using System.Windows.Controls.Primitives;
using Rect=Lumen.Windows.Native.Rect;

namespace Lumen;

internal sealed class SnapWindow:ToolWindow
{
    internal string? Choice;
    internal static readonly string[] Positions=["Left Half","Right Half","Top Half","Bottom Half",
        "Top Left Quarter","Top Right Quarter","Bottom Left Quarter","Bottom Right Quarter",
        "Left Third","Middle Third","Right Third","Maximize"];
    public SnapWindow(string name):base("Arrange window",515)
    {
        var app=Add(Studio.Text(name,13,"Muted"));app.Margin=new(0,0,0,12);
        var grid=Add(new UniformGrid{Columns=4,Rows=3,Margin=new(-4,0,-4,0)});
        foreach(string command in Positions)
        {
            var area=new Rect{Right=72,Bottom=42};
            var tile=WindowsManager.Target(area,area,command);
            var surface=new Canvas{Width=72,Height=42};
            var frame=new Border{CornerRadius=new(6),Child=surface,BorderThickness=new(1),Padding=new(2),HorizontalAlignment=HorizontalAlignment.Center};
            frame.SetResourceReference(Border.BorderBrushProperty,"Rule");
            frame.SetResourceReference(Border.BackgroundProperty,"Inset");
            var fill=new Border{Width=tile.Right-tile.Left,Height=tile.Bottom-tile.Top,CornerRadius=new(4),Opacity=.78};
            fill.SetResourceReference(Border.BackgroundProperty,"Accent");
            Canvas.SetLeft(fill,tile.Left);Canvas.SetTop(fill,tile.Top);
            surface.Children.Add(fill);
            var content=new StackPanel();
            content.Children.Add(frame);
            string caption=command.Replace(" Quarter","").Replace(" Half","");
            var label=Studio.Text(caption,12);
            label.TextAlignment=TextAlignment.Center;label.Margin=new(0,6,0,0);content.Children.Add(label);
            var button=Studio.Describe(new Button{Content=content,ToolTip=command,Style=(Style)FindResource("QuietButton"),Padding=new(4,10,4,8),Margin=new(2)},command);
            button.Click+=(_,_)=>{Choice=command;DialogResult=true;};
            grid.Children.Add(button);
        }
        Text("Use the arrow keys to choose a position. Enter applies it. Esc cancels.");
        Loaded+=(_,_)=>grid.Children[0].Focus();
        grid.PreviewKeyDown+=(_,e)=>{
            if(Keyboard.FocusedElement is not Button b)return;
            int step=e.Key switch{Key.Left=>-1,Key.Right=>1,Key.Up=>-4,Key.Down=>4,_=>0};
            if(step==0)return;
            int index=grid.Children.IndexOf(b);
            grid.Children[(index+step+Positions.Length)%Positions.Length].Focus();
            e.Handled=true;
        };
    }
}
