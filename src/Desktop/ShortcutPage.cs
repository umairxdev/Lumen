using System.Windows.Automation;
using static Lumen.Studio;

namespace Lumen;

public partial class Settings
{
    sealed record BindingRow(Entry Entry,string Alias,string Keys,string Category,string Glyph)
    {
        public bool Assigned=>Alias!="" || Keys!="";
        public string Description=>string.Join(", ",new[]{Entry.Title,Category,Alias,Keys}.Where(part=>part!=""));
        public string Detail=>Entry.Type switch
        {
            Kind.App when Entry.Source=="package"=>"Windows application",
            Kind.App or Kind.File or Kind.Folder=>Entry.Target,
            _=>Description
        };
        public override string ToString()=>Description;
    }
    string? preferredBinding,shortcutScope;
    TextBox? commandSearch;
    internal ListBox? CommandList;
    internal ComboBox? CommandScope;
    internal string? FocusedCommand=>(CommandList?.SelectedItem as BindingRow)?.Entry.Id;
    internal void FindCommand(string query)
    {
        if(commandSearch!=null)commandSearch.Text=query;
    }
    void Shortcuts()
    {
        var bar=Search(out var filter,"Search commands, aliases and shortcuts");
        commandSearch=filter;
        Page.Children.Add(bar);
        string scope=shortcutScope??"All items";
        var frame=new Grid{Margin=new(0,14,0,0)};
        var list=Describe(new ListBox{Style=(Style)FindResource("QuietList"),Margin=new(5),
            ItemTemplate=(DataTemplate)FindResource("ShortcutTemplate")},"Commands and applications");
        var panel=new Border {Child=list,CornerRadius=new(10),BorderThickness=new(1)};
        panel.SetResourceReference(Border.BorderBrushProperty,"Hairline");
        panel.SetResourceReference(Border.BackgroundProperty,"Inset");
        var empty=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,Margin=new(18)};
        empty.Children.Add(Symbol("\uE765",23));
        var emptyTitle=Studio.Text("",14,"Ink",true);emptyTitle.Margin=new(0,10,0,5);
        emptyTitle.TextAlignment=TextAlignment.Center;
        var hint=Studio.Text("",12,"Muted");hint.TextAlignment=TextAlignment.Center;hint.TextWrapping=TextWrapping.Wrap;
        empty.Children.Add(emptyTitle);empty.Children.Add(hint);
        frame.Children.Add(panel);frame.Children.Add(empty);
        Page.Children.Add(frame);
        var footer=new DockPanel{Margin=new(3,8,3,0)};
        var count=Studio.Text("",12,"Muted");
        AutomationProperties.SetLiveSetting(count,AutomationLiveSetting.Polite);
        Studio.Dock(footer,count,System.Windows.Controls.Dock.Right);
        footer.Children.Add(Studio.Text("Enter to edit · Del to clear an alias or shortcut",12,"Muted"));
        Page.Children.Add(footer);
        frame.Height=Math.Max(164,(ActualHeight>0?ActualHeight:Height)-206);
        Scroll.SizeChanged+=Resize;
        void Resize(object sender,SizeChangedEventArgs e)
        {
            if(!Page.Children.Contains(frame)){Scroll.SizeChanged-=Resize;return;}
            frame.Height=Math.Max(164,e.NewSize.Height-96);
        }
        frame.Unloaded+=(_,_)=>Scroll.SizeChanged-=Resize;
        CommandList=list;
        BindingRow[] all=[];
        void LoadRows()
        {
            all=app.Bindable().Select(item=>{
                var assigned=app.Config.For(item);
                string category=item.Type switch{Kind.App=>"Apps",Kind.Command=>"Commands",
                    Kind.File or Kind.Folder=>"Files",Kind.Symbol=>"Symbols",Kind.Snippet=>"Snippets",_=>"Links"};
                return new BindingRow(item,assigned.Alias,FormatKeys(assigned.Shortcut),category,
                    new Row(new Match(item,0,[]),false,0).Glyph);
            }).OrderByDescending(x=>x.Assigned).ThenByDescending(x=>x.Keys!="")
            .ThenBy(x=>x.Entry.Type switch{Kind.Command=>0,Kind.App=>1,Kind.Symbol=>3,_=>2})
            .ThenBy(x=>x.Entry.Title,StringComparer.CurrentCultureIgnoreCase).ToArray();
        }
        void Fill(string? id=null)
        {
            var query=filter.Text.Trim();
            string[] words=query.Split([' ','+'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
            var filtered=all.Where(x=>scope=="All items" || (scope=="Assigned"?x.Assigned:x.Category==scope));
            if(words.Length!=0)filtered=filtered.Where(x=>words.All(word=>
                x.Description.Contains(word,StringComparison.OrdinalIgnoreCase) ||
                x.Entry.Key.Initials.StartsWith(word,StringComparison.OrdinalIgnoreCase)));
            var rows=filtered.ToArray();
            list.ItemsSource=rows;
            list.SelectedItem=rows.FirstOrDefault(x=>x.Entry.Id==id)??rows.FirstOrDefault();
            if(list.SelectedItem!=null)list.ScrollIntoView(list.SelectedItem);
            count.Text=rows.Length==1?"1 item":$"{rows.Length:N0} items";
            empty.Visibility=rows.Length==0?Visibility.Visible:Visibility.Collapsed;
            bool unused=scope=="Assigned" && query=="";
            emptyTitle.Text=unused?"No shortcuts or aliases yet":"No matching items";
            hint.Text=unused?"Choose All items, then select a command to give it a shortcut.":"Try a different name or choose All items.";
        }
        LoadRows();
        string[] categories=["All items","Assigned",..all.Select(x=>x.Category).Distinct().OrderBy(x=>x)];
        if(!categories.Contains(scope))scope="All items";
        var chooser=Describe(Options(categories,scope,value=>{shortcutScope=scope=value;Fill();}),"Show items");
        CommandScope=chooser;
        HeaderActions.Children.Add(chooser);
        void Edit()
        {
            if(list.SelectedItem is not BindingRow row)return;
            if(ShowTool(new BindingEditor(row.Entry)))
            {
                LoadRows();Fill(row.Entry.Id);
            }
            if(list.SelectedItem!=null)list.Focus();else filter.Focus();
        }
        list.PreviewMouseLeftButtonUp+=(_,e)=>{
            if(ItemsControl.ContainerFromElement(list,e.OriginalSource as DependencyObject) is ListBoxItem{IsSelected:true})
            {e.Handled=true;Edit();}
        };
        list.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Enter){e.Handled=true;Edit();}
            if(e.Key==Key.Delete && list.SelectedItem is BindingRow row && row.Assigned)
            {
                e.Handled=true;
                var existing=app.Config.For(row.Entry);
                Update(app.Config.Update(row.Entry,existing with{Alias="",Shortcut=""}),true);
                LoadRows();Fill(row.Entry.Id);
                Notice($"Cleared binding for {row.Entry.Title}.");
            }
            if(e.Key==Key.Up && list.SelectedIndex==0){e.Handled=true;filter.Focus();}
        };
        filter.TextChanged+=(_,_)=>Fill(FocusedCommand);
        filter.KeyDown+=(_,e)=>{
            if(e.Key==Key.Enter){e.Handled=true;Edit();}
            if(e.Key is Key.Down or Key.Up && list.SelectedItem!=null)
            {
                e.Handled=true;
                if(e.Key==Key.Up)list.SelectedIndex=list.Items.Count-1;
                else if(e.Key==Key.Down && list.SelectedIndex==0 && list.Items.Count>1)list.SelectedIndex=1;
                list.ScrollIntoView(list.SelectedItem);
                list.UpdateLayout();
                (list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem) as ListBoxItem)?.Focus();
            }
        };
        Fill(preferredBinding);
        preferredBinding=null;
    }
}
