using System.Windows.Automation;

namespace Lumen;

// Native global shortcuts already owned by this app arrive as WM_HOTKEY. Other
// combinations arrive as WPF key presses. Both paths edit only this field.
internal sealed class ShortcutField:Grid
{
    internal readonly TextBox Input=new(){Padding=new(7,6,7,6),MaxLength=36,TextAlignment=TextAlignment.Center};
    readonly StackPanel display=new(){Orientation=Orientation.Horizontal,IsHitTestVisible=false,
        VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
    readonly Border cover;
    internal string Value=>Input.Text.Trim();
    internal event Action? Changed;

    internal ShortcutField(string initial)
    {
        Width=211;Height=33;
        Input.Tag=this;
        Studio.Describe(Input,"Global shortcut");
        AutomationProperties.SetHelpText(Input,"Press a shortcut or type one. Use Backspace to clear.");
        Input.Text=initial;
        Input.VerticalContentAlignment=VerticalAlignment.Center;
        Input.AutoWordSelection=false;
        Input.PreviewKeyDown+=Record;
        Input.GotKeyboardFocus+=(_,_)=>{cover!.Visibility=Visibility.Collapsed;Input.SelectAll();};
        Input.LostKeyboardFocus+=(_,_)=>Render();
        Input.TextChanged+=(_,_)=>Changed?.Invoke();
        Children.Add(Input);
        cover=new Border{CornerRadius=new(7),BorderThickness=new(1),IsHitTestVisible=false,Child=display};
        cover.SetResourceReference(Border.BackgroundProperty,"Key");
        cover.SetResourceReference(Border.BorderBrushProperty,"Rule");
        Children.Add(cover);
        Render();
    }
    void Render()
    {
        display.Children.Clear();
        if(Value=="")display.Children.Add(Studio.Text("Record shortcut",12.5,"Muted"));
        else if(!Hotkeys.Parse(Hotkeys.Resolve(Value,App.Current.Config.Hyper),out _,out _))
            display.Children.Add(new TextBlock{Text=Value,MaxWidth=184,TextTrimming=TextTrimming.CharacterEllipsis});
        else
        {
            foreach(var part in Value.Split('+',StringSplitOptions.TrimEntries))
            {
                var key=Studio.Text(part switch{"OemComma"=>",","OemPeriod"=>".",_=>part},12,"Ink",true);
                key.MaxWidth=58;
                var cap=new Border{Child=key,Margin=new(2,0,2,0),Padding=new(5,1,5,2),CornerRadius=new(4),BorderThickness=new(1)};
                cap.SetResourceReference(Border.BorderBrushProperty,"Rule");
                cap.SetResourceReference(Border.BackgroundProperty,"Inset");
                display.Children.Add(cap);
            }
        }
        cover.Visibility=Visibility.Visible;
        Input.ToolTip=Value.Length>0?Value.Replace("+"," + "):"Press a shortcut or type one";
    }
    internal void Capture(string value)
    {
        Input.Text=value;
        Input.SelectAll();
    }
    void Record(object sender,KeyEventArgs e)
    {
        var modifiers=Keyboard.Modifiers;
        var key=e.Key==Key.System?e.SystemKey:e.Key;
        if(key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or
            Key.ImeProcessed or Key.Tab or Key.Escape or Key.Enter or Key.LWin or Key.RWin || key==Key.F4 && modifiers==ModifierKeys.Alt)return;
        if(key is Key.Back or Key.Delete && modifiers==ModifierKeys.None && Hotkeys.Parse(Hotkeys.Resolve(Value,App.Current.Config.Hyper),out _,out _))
        {
            Capture("");e.Handled=true;return;
        }
        if((modifiers&(ModifierKeys.Alt|ModifierKeys.Control))==0 || modifiers.HasFlag(ModifierKeys.Windows))return;
        if(modifiers==ModifierKeys.Control && key is Key.A or Key.C or Key.X or Key.V or Key.Z or Key.Y)return;
        string name=key is >=Key.D0 and <=Key.D9?(key-Key.D0).ToString():key.ToString();
        string shortcut=(modifiers.HasFlag(ModifierKeys.Control)?"Ctrl+":"")+(modifiers.HasFlag(ModifierKeys.Alt)?"Alt+":"")+
            (modifiers.HasFlag(ModifierKeys.Shift)?"Shift+":"")+name;
        if(!Hotkeys.Parse(shortcut,out _,out _))return;
        Capture(shortcut);e.Handled=true;
    }
}
