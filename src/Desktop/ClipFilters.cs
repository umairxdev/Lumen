using System.Windows.Automation;

namespace Lumen;

public partial class ClipWindow
{
    static readonly string[] PeriodNames=["Any time","Today","Yesterday","Last 7 days","Last 30 days","Last 90 days"];
    ClipScope clipScope=new();
    int filterTab,unreadable;
    string[] recentApps=[];
    CancellationTokenSource? filterLoading;
    void BuildTypes()
    {
        filterTab=0;
        Categories.Items.Clear();
        for(int i=0;i<Types.Length;i++)
        {
            var item=Types[i];
            FilterRow(item.Name,item.Icon,i,i==category,item.Filter,"Ctrl + "+(i+1));
        }
    }
    void FilterRow(string label,string glyph,int index,bool selected,string color="",string shortcut="")
    {
        var body=new DockPanel();
        var icon=Studio.Symbol(glyph,14);
        icon.Foreground=IconBrush(color);icon.Width=18;icon.Margin=new(0,0,9,0);
        Studio.Dock(body,icon,Dock.Left);
        if(shortcut!="")Studio.Dock(body,Studio.Text(shortcut,11.5,"Muted"),Dock.Right);
        else if(selected)Studio.Dock(body,Studio.Symbol("\uE73E",12,"Accent"),Dock.Right);
        var text=Studio.Text(label,13);text.Margin=new(0,0,5,0);body.Children.Add(text);
        var row=Studio.Describe(new ListBoxItem{Content=body,Cursor=Cursors.Hand,Tag=index,ToolTip=label},label);
        if(shortcut!="")AutomationProperties.SetAcceleratorKey(row,shortcut);
        row.PreviewMouseLeftButtonUp+=(_,e)=>{e.Handled=true;ChooseFilter(index);};
        Categories.Items.Add(row);
    }
    void Highlight()
    {
        var chosen=Types[category];
        TypeLabel.Text=chosen.Name;
        CurrentGlyph.Text=chosen.Icon;CurrentGlyph.Foreground=IconBrush(chosen.Filter);
        AutomationProperties.SetName(TypeButton,chosen.Name+", filter by type, app or date (Ctrl+P)");
        if(filterTab==0)Categories.SelectedIndex=category;
        FilterChips.Children.Clear();
        void Chip(string name,string glyph,Action clear)
        {
            var body=new DockPanel();
            var icon=Studio.Symbol(glyph,12,"Accent");icon.Margin=new(0,0,6,0);
            Studio.Dock(body,icon,Dock.Left);
            var dismiss=Studio.Symbol("\uE711",9);dismiss.Margin=new(8,0,0,0);
            Studio.Dock(body,dismiss,Dock.Right);
            var text=Studio.Text(name,12.5);text.MaxWidth=Math.Max(70,Math.Min(209,Width-305));body.Children.Add(text);
            var button=Studio.Describe(new Button{Style=(Style)FindResource("Flat"),Content=body,ToolTip="Remove "+name+" filter",
                Padding=new(9,4,9,4),Margin=new(0,0,6,0)},"Remove "+name+" filter");
            button.SetResourceReference(BackgroundProperty,"GlassKey");
            button.Click+=(_,_)=>clear();
            FilterChips.Children.Add(button);
        }
        if(clipScope.Source!="")Chip(clipScope.Source,"\uECAA",()=>SetScope(clipScope with{Source=""}));
        if(clipScope.Period!=CopyPeriod.Any)Chip(PeriodNames[(int)clipScope.Period],"\uE787",()=>SetScope(clipScope with{Period=CopyPeriod.Any}));
        FilterStrip.Visibility=clipScope.Active?Visibility.Visible:Visibility.Collapsed;
    }
    void FilterTabClick(object sender,RoutedEventArgs args)=>ShowFilters(FilterTabs.Children.IndexOf((UIElement)sender));
    void TypesClick(object sender,RoutedEventArgs e)
    {
        if(TypeOverlay.IsVisible){CloseTypePicker();return;}
        ShowFilters(0);
    }
    void FocusFilter(int selected)
    {
        Categories.SelectedIndex=selected;
        if(Categories.SelectedItem is not ListBoxItem row)return;
        Categories.ScrollIntoView(row);
        Categories.Focus();
        row.Focus();
    }
    async void ShowFilters(int tab)
    {
        if(closing || tab is <0 or >2)return;
        if(shelf.Opened)HideActions();
        filterLoading?.Cancel();
        filterTab=tab;
        TypeOverlay.Visibility=Visibility.Visible;
        Categories.Items.Clear();
        for(int i=0;i<FilterTabs.Children.Count;i++)
        {
            var button=(Button)FilterTabs.Children[i];
            button.SetResourceReference(ForegroundProperty,i==tab?"Ink":"Muted");
            if(i==tab)button.SetResourceReference(BackgroundProperty,"Selected");
            else button.Background=Brushes.Transparent;
            button.FontWeight=i==tab?FontWeights.SemiBold:FontWeights.Normal;
            AutomationProperties.SetName(button,button.Content+(i==tab?", selected":""));
        }
        FilterTip.Visibility=tab==0?Visibility.Collapsed:Visibility.Visible;
        if(tab==0)
        {
            BuildTypes();FocusFilter(category);return;
        }
        if(tab==2)
        {
            for(int i=0;i<PeriodNames.Length;i++)
                FilterRow(PeriodNames[i],i==0?"\uE823":"\uE787",i,i==(int)clipScope.Period);
            FilterTip.Text="For a specific date, search on:"+DateTime.Today.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
            FocusFilter((int)clipScope.Period);return;
        }
        recentApps=[""];
        FilterRow("Any app","\uECAA",0,clipScope.Source=="");
        FilterTip.Text="Loading recent apps…";
        FocusFilter(0);
        using var load=CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
        filterLoading=load;
        try
        {
            var apps=await service.With(v=>v.RecentSources(load.Token),load.Token);
            if(load.IsCancellationRequested)return;
            recentApps=new[]{""}.Concat(clipScope.Source!=""?[clipScope.Source]:Array.Empty<string>())
                .Concat(apps).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            for(int i=1;i<recentApps.Length;i++)FilterRow(recentApps[i],"\uE8A7",i,recentApps[i]==clipScope.Source);
            FilterTip.Text=recentApps.Length>1?"Recent source apps. For older copies, search from:app.":"No recent copies with a source app.";
            FocusFilter(Array.IndexOf(recentApps,clipScope.Source));
        }
        catch(OperationCanceledException){}
        catch(Exception){if(!load.IsCancellationRequested)FilterTip.Text="Couldn’t read recent apps.";}
        finally{if(filterLoading==load)filterLoading=null;}
    }
    void CloseTypes(object sender,MouseButtonEventArgs e)
    {
        if(!TypePanel.IsMouseOver){e.Handled=true;CloseTypePicker();}
    }
    void CloseTypePicker(bool refresh=true)
    {
        filterLoading?.Cancel();
        TypeOverlay.Visibility=Visibility.Collapsed;SearchBox.Focus();
        if(refresh && refreshQueued && !running){refreshQueued=false;Reload(true);}
    }
    void ChooseFilter(int index)
    {
        if(index<0)return;
        if(filterTab==0)Choose(index);
        else if(filterTab==1 && index<recentApps.Length)SetScope(clipScope with{Source=recentApps[index]});
        else if(filterTab==2 && index<PeriodNames.Length)SetScope(clipScope with{Period=(CopyPeriod)index});
    }
    void SetScope(ClipScope scope)
    {
        CloseTypePicker(false);clipScope=scope;offset=0;Highlight();Reload();
    }
    void ClearFilters()
    {
        clipScope=new();category=0;offset=0;
        CloseTypePicker(false);Highlight();
        if(SearchBox.Text!="")SearchBox.Clear();else Reload();
    }
    internal void Choose(int index)
    {
        if(index<0 || index>=Types.Length)return;
        category=index;SetScope(clipScope);
    }
}
