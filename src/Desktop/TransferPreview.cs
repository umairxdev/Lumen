using System.Text.Json;

namespace Lumen;

internal sealed class TransferPreview:ToolWindow
{
    sealed record View(ExchangeChange Change,string Title,string Detail);
    static readonly JsonSerializerOptions Pretty=new(){WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
    static string Details(ExchangeItem item)
    {
        if(item.Value==null)return "Removed from the active profile.";
        return item.Kind switch{
            "note"=>item.Get<Note>().Body,
            "snippet"=>item.Get<Snippet>() is var s?$"{s.Name}\n{s.Alias}   {s.Folder}   {s.Tags}\n\n{s.Body}":"",
            "link"=>item.Get<Link>() is var l?$"{l.Name}  ·  {l.Alias}\n\n{l.Template}":"",
            "prompt"=>item.Get<Prompt>().Instruction,
            "alias"=>item.Id+"\n"+JsonSerializer.Serialize(item.Value,Pretty),
            _=>JsonSerializer.Serialize(item.Value,Pretty)
        };
    }
    internal TransferPreview(ExchangePlan plan,TransferMode mode):base(mode switch{TransferMode.Folder=>"Review sync",
        TransferMode.Share=>"Review community pack",TransferMode.Recovery=>"Review recovery",_=>"Review import"},694)
    {
        bool share=mode==TransferMode.Share;
        var conflicts=plan.Conflicts.Select(x=>x.Key).ToHashSet();
        var rows=plan.Changes.Select(x=>new View(x,ProfileData.Label(x.Item.Value==null?x.Previous!:x.Item),
            (share?"":(conflicts.Contains(x.Item.Key)?"Conflict":x.Action)+"   ·   ")+ProfileData.Title(x.Item.Kind)))
            .OrderByDescending(x=>x.Change.Action=="Remove").ThenBy(x=>x.Detail).ThenBy(x=>x.Title).ToArray();
        int adds=rows.Count(x=>x.Change.Action=="Add"),deletes=rows.Count(x=>x.Change.Action=="Remove");
        var info=share? $"{rows.Length} selected   ·   Readable by anyone with the file":
            $"{adds} added    ·    {rows.Length-adds-deletes} updated    ·    {deletes} removed    ·    {conflicts.Count} {(conflicts.Count==1?"conflict":"conflicts")}";
        var summary=Add(Studio.Text(info,13,"Ink",true));summary.Margin=new(0,1,0,10);
        if(rows.Length>0)
        {
            Add(Studio.Search(out var search,"Filter changes"));
            var grid=Add(new Grid{Height=300,Margin=new(0,10,0,4)});
            grid.ColumnDefinitions.Add(new(){Width=new(243)});grid.ColumnDefinitions.Add(new());
            var list=Studio.Describe(new ListBox{Style=(Style)FindResource("QuietList"),
                ItemTemplate=(DataTemplate)FindResource("TransferItem"),Margin=new(0,0,9,0)},"Changes");
            grid.Children.Add(list);
            var details=Studio.Describe(new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new(12),FontSize=13},"Selected content");
            Grid.SetColumn(details,1);grid.Children.Add(details);
            list.SelectionChanged+=(_,_)=>{
                if(list.SelectedItem is not View row){details.Text="";return;}
                var item=row.Change;
                string text=Details(item.Item);
                if(item.Previous!=null)text="After\n"+text+"\n\nBefore\n"+Details(item.Previous);
                details.Text=text;details.ScrollToHome();
            };
            void Filter()
            {
                list.ItemsSource=rows.Where(x=>(x.Title+" "+x.Detail).Contains(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray();
                if(list.Items.Count>0)list.SelectedIndex=0;
            }
            search.TextChanged+=(_,_)=>Filter();Filter();
            search.PreviewKeyDown+=(_,e)=>{
                if(e.Key is not (Key.Up or Key.Down) || list.Items.Count==0)return;
                e.Handled=true;
                list.SelectedIndex=Math.Clamp(list.SelectedIndex+(e.Key==Key.Up?-1:1),0,list.Items.Count-1);
                list.ScrollIntoView(list.SelectedItem);
            };
        }
        if(mode==TransferMode.Folder)
            Text("This writes an encrypted snapshot of "+plan.Result.Items.Count(x=>x.Value.HasValue)+" current items to the selected folder. Other devices receive changes on their next sync.");
        if(!share && rows.Length>0)
            Text("A protected recovery copy is saved first. Removed notes go to Trash. New or changed skills and workflows remain disabled.");
        if(conflicts.Count>0)Text("Conflicting edits are kept as copies. Only one theme or preference can be active. Other values are available in Recovery copies.");
        var approve=Button(share?"Save pack…":mode==TransferMode.Folder?"Sync now":mode==TransferMode.Recovery?"Restore":"Apply changes",()=>DialogResult=true);
        if(deletes==0 && !share)approve.IsDefault=true;
        Bar(Button("Cancel",Close),approve);Finish();
    }
}
