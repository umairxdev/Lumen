using System.Diagnostics;
using System.Text;

namespace Lumen;

public sealed class GitHubWindow:ToolWindow
{
    public GitHubWindow():base("Search GitHub",530)
    {
        var kind=Choose("Search in",["Repositories","Issues","Pull requests"]);
        var query=Field("Public search  ·  try repo:dotnet/runtime is:open");
        Text("Search sends the query to GitHub. No account required.");
        var list=Add(new ListBox {Height=220,DisplayMemberPath=nameof(GitHubHit.Display)},"Results");
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Auto);
        int revision=0;
        void Reset(){revision++;list.ItemsSource=null;Feedback.Text="";}
        kind.SelectionChanged+=(_,_)=>Reset();query.TextChanged+=(_,_)=>Reset();
        var search=Make("Search online",async ()=>
        {
            Reset();var version=revision;Feedback.Text="Searching…";
            try
            {
                var result=await Connectors.Search(query.Text,(string)kind.SelectedItem,AppState.Config.Offline,Stop.Token);
                if(Stop.IsCancellationRequested || version!=revision)return;
                list.ItemsSource=result;list.SelectedIndex=result.Length>0?0:-1;
                Feedback.Text=result.Length==0?"No public matches.":"";
            }
            catch(Exception) when(version!=revision){}
        });
        var open=Make("Open on GitHub",async ()=>
        {
            if(list.SelectedItem is GitHubHit hit && !AppState.Config.Offline)
                await Task.Run(()=>{using var p=Process.Start(new ProcessStartInfo(hit.Url){UseShellExecute=true});});
        });
        var copy=Make("Copy URL",async ()=>
        {
            if(list.SelectedItem is GitHubHit hit){await AppState.ClipboardService.Copy(Lumen.Windows.Clip.FromText(hit.Url));Feedback.Text="Copied.";}
        });
        open.IsEnabled=copy.IsEnabled=false;
        list.SelectionChanged+=(_,_)=>open.IsEnabled=copy.IsEnabled=list.SelectedItem!=null;
        list.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Enter && open.IsEnabled){e.Handled=true;if(!e.IsRepeat)open.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent,open));}
        };
        search.IsDefault=true;
        Bar(search,open);MoreActions(copy);
        Finish();Loaded+=(_,_)=>query.Focus();
    }
}
public sealed class CatalogWindow:ToolWindow
{
    public CatalogWindow():base("Community catalog",550)
    {
        var url=Field("Catalog JSON on raw.githubusercontent.com");
        Text("Use a catalog you trust. Refresh and Download contact GitHub. Verify the package checksum and author independently before installing.");
        var list=Add(new ListBox{Height=196,DisplayMemberPath=nameof(PackageOffer.Label)},"Available packages");
        var info=Text("");
        list.SelectionChanged+=(_,_)=>
        {
            if(list.SelectedItem is not PackageOffer selected){info.Text="";return;}
            var existing=AppState.Commands.Installed.SingleOrDefault(a=>a.Package.Id==selected.Id);
            info.Text=selected.Url+"\nSHA-256  "+selected.Sha256+(existing==null?"":"\nInstalled  "+existing.Package.Version);
        };
        Bar(Make("Refresh online",async()=>
        {
            list.ItemsSource=null;
            var offers=await Connectors.Offers(url.Text.Trim(),AppState.Config.Offline,Stop.Token);
            list.ItemsSource=offers;list.SelectedIndex=offers.Length==0?-1:0;
            if(offers.Length==0)Feedback.Text="No packages in this catalog.";
        }),Make("Download and review",async ()=>
        {
            if(list.SelectedItem is not PackageOffer item)return;
            var addon=await Connectors.Download(item,AppState.Config.Offline,Stop.Token);
            if(!Stop.IsCancellationRequested && new TrustExtension(addon){Owner=this}.ShowDialog()==true)DialogResult=true;
        }));
        Finish();
    }
}
public sealed class SpotifyWindow:ToolWindow
{
    public SpotifyWindow():base("Spotify controls",454)
    {
        Text("Controls the Spotify desktop session through Windows. A track must be active. Playback uses your Spotify account and connection.");
        var track=Field("Now playing","",2);
        track.IsReadOnly=true;
        async Task Send(string name)
        {
            var result=await Task.Run(()=>MediaClient.Run("spotify-"+name,[],Stop.Token));
            track.Text=Encoding.UTF8.GetString(result);
        }
        Bar(Make("Previous",()=>Send("back")),Make("Play / pause",()=>Send("pause")),Make("Next",()=>Send("next")),Make("Refresh",()=>Send("details")));
        Loaded+=async (_,_)=>{try{await Send("details");}catch(Exception e){Feedback.Text=e.Message;}};
        Finish();
    }
}
