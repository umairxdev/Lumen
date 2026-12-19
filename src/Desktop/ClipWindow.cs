using Lumen.Windows;

namespace Lumen;

internal sealed class ClipboardSettings : Settings
{
    public ClipboardSettings():base("clips"){}
}

internal sealed class ClearClips:ToolWindow
{
    internal static string DescribeSize(int count,long bytes)
    {
        string size=bytes>=1L<<30?$"{bytes/1073741824d:N2} GB":bytes>=1<<20?$"{bytes/1048576d:N1} MB":
            bytes>=1024?$"{bytes/1024d:N1} KB":$"{bytes:N0} B";
        return count==0?"None":$"{count:N0} "+(count==1?"entry":"entries")+"  ·  "+size;
    }
    internal readonly ComboBox Range;
    internal Vault.Removal? Review;
    internal readonly Button DeleteButton;
    public ClearClips():base("Clear clipboard history",450)
    {
        string[] ranges=["Last 5 minutes","Last 15 minutes","Last 30 minutes","Last hour","Last 24 hours","All unpinned entries","Everything, including pins"];
        int generation=0;
        bool saving=false;
        var section=Studio.Group(Form);
        var count=Studio.Text("",12.5,"Muted");
        var pins=Studio.Text("",12.5,"Muted");
        Range=Studio.Options(ranges,ranges[0],_=>{},205);
        Studio.Row(section,"Time range",Range);
        Studio.Row(section,"To remove",count);
        Studio.Row(section,"Includes pins",pins);
        Text("Deletion is permanent. Your current Windows clipboard stays unchanged.");
        DeleteButton=new Button{Content="Delete…"};
        DeleteButton.Click+=(_,_)=>ConfirmDelete();
        Range.SelectionChanged+=(_,_)=>Refresh();
        DeleteButton.SetResourceReference(ForegroundProperty,"Alert");
        DeleteButton.IsEnabled=false;
        Bar(Button("Cancel",Close),DeleteButton);Finish();
        Loaded+=(_,_)=>{Range.Focus();Refresh();};
        Closing+=(_,e)=>{if(saving && DialogResult!=true && !AppState.Exiting)e.Cancel=true;};
        async void Refresh()
        {
            int selected=Range.SelectedIndex;
            int request=++generation;
            DeleteButton.IsEnabled=false;Review=null;
            count.Text="Checking…";pins.Text="";Feedback.Text="";
            if(selected<0)return;
            var since=selected<5?DateTimeOffset.UtcNow.AddMinutes(-new[]{5,15,30,60,1440}[selected]).ToUnixTimeSeconds():long.MinValue;
            try
            {
                var result=await AppState.ClipboardService.With(v=>v.PreviewRemoval(since,selected==6),Stop.Token);
                if(request!=generation || Stop.IsCancellationRequested)return;
                Review=result;
                count.Text=DescribeSize(result.Items.Count,result.Items.Bytes);
                pins.Text=result.Items.Pinned==0?"No":$"Yes  ·  {result.Items.Pinned:N0} pinned";
                DeleteButton.IsEnabled=result.Items.Count>0;
            }
            catch(Exception){if(request==generation)count.Text="History unavailable";}
        }
        async void ConfirmDelete()
        {
            if(saving || Review is not {} review || review.Items.Count==0)return;
            string details=review.Items.Pinned==0?"Pinned entries will be kept.":$"This includes {review.Items.Pinned:N0} pinned.";
            if(MessageBox.Show(this,$"Permanently delete {count.Text}?\n\n{details}",Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            saving=true;Range.IsEnabled=DeleteButton.IsEnabled=false;
            try
            {
                if(await AppState.ClipboardService.With(v=>v.RemoveReviewed(review),Stop.Token))
                {saving=false;if(IsVisible)DialogResult=true;return;}
                Refresh();Feedback.Text="History changed. Check the updated count and try again.";
            }
            catch(Exception){Feedback.Text="Couldn’t clear the selected entries.";DeleteButton.IsEnabled=true;}
            finally{saving=false;Range.IsEnabled=true;}
        }
    }
}

internal sealed class ClipEdit:ToolWindow
{
    public ClipEdit(ClipSummary row,string initial,bool rename):base(rename?"Rename entry":"Edit content",490)
    {
        var field=Field(rename?"Name · leave empty to restore the original":row.Type,initial,rename?1:8);
        if(rename)field.MaxLength=120;
        var save=Make("Save",async ()=>
        {
            var value=field.Text;
            await AppState.ClipboardService.With(v=>{ if(rename)v.Rename(row.Id,value);else v.Edit(row.Id,value);return true; });
            if(IsVisible)DialogResult=true;
        });
        save.IsDefault=rename;
        Bar(save,Button("Cancel",Close));
        Loaded+=(_,_)=>{ field.Focus();if(rename)field.SelectAll(); };
        Finish();
    }
}
