using System.Windows.Media.Animation;

namespace Lumen;

internal static class WorkspaceFeedback
{
    static bool Motion=>Theme.Current.Motion && SystemParameters.ClientAreaAnimation && !Theme.Contrast && !SystemParameters.IsRemoteSession;
    public static void Reveal(UIElement view)
    {
        if(!Motion || !view.IsVisible)return;
        view.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.72,1,TimeSpan.FromMilliseconds(145))
            {EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
    }
    public static void Progress(ScaleTransform fill,double fraction)
    {
        var previous=fill.ScaleX;
        fill.BeginAnimation(ScaleTransform.ScaleXProperty,null);
        fill.ScaleX=fraction;
        if(Motion && previous!=fraction)
            fill.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(previous,fraction,TimeSpan.FromMilliseconds(220))
                {EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
    }
}
