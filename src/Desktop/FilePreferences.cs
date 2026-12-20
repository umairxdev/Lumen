using static Lumen.Studio;

namespace Lumen;

public partial class Settings
{
    void FileLocations()
    {
        var roots=Group(Page,"Search locations","Only filenames and metadata are indexed. Removing a location keeps your files intact.");
        foreach(string path in app.Roots)
        {
            string name=Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
            Row(roots,name.Length>0?name:path,Icon("\uE738","Remove "+path,async ()=>{
                await ChangeLocations(app.Roots.Where(p=>p!=path).ToArray(),app.Config.Exclude);
            },11),name!=""?path:"","\uE8B7");
        }
        Link(roots,"Add folders or drives…","\uE710",async ()=>{
            var chooser=new Microsoft.Win32.OpenFolderDialog{Multiselect=true,Title="Search these locations"};
            if(chooser.ShowDialog(this)==true)
                await ChangeLocations(app.Roots.Concat(chooser.FolderNames).ToArray(),app.Config.Exclude);
        });
        var skips=Group(Page,"Excluded names and paths","Use * for any text and ? for a single character. Press Enter to add a rule.");
        var tags=new WrapPanel{Margin=new(-3,9,0,0)};
        foreach(string pattern in app.Config.Exclude)
        {
            var content=new StackPanel{Orientation=Orientation.Horizontal};
            var label=Studio.Text(pattern,12.5);label.MaxWidth=262;
            var icon=Symbol("\uE711",9);icon.Margin=new(9,2,0,0);
            content.Children.Add(label);content.Children.Add(icon);
            var tag=Describe(new Button{Content=content,Padding=new(9,4,8,4),MinHeight=25,Margin=new(3,2,3,5),ToolTip="Remove "+pattern},"Remove "+pattern);
            tag.Click+=async (_,_)=>await ChangeLocations(app.Roots,app.Config.Exclude.Where(p=>p!=pattern).ToArray());
            tags.Children.Add(tag);
        }
        if(tags.Children.Count>0)skips.Children.Add(tags);
        var field=new DockPanel{Margin=new(0,6,0,10)};
        var input=Describe(new TextBox{MinHeight=29,VerticalContentAlignment=VerticalAlignment.Center,Padding=new(8,3,8,3),MaxLength=1024},"New exclusion");
        var hint=Studio.Text("Folder, path or *.extension",12.5,"Muted");hint.Margin=new(10,0,5,0);hint.IsHitTestVisible=false;
        async void AddRule()
        {
            string value=input.Text.Trim();
            if(value=="")return;
            if(value.Any(char.IsControl)){Notice("Use a name or path on one line.",true);return;}
            if(app.Config.Exclude.Contains(value,StringComparer.OrdinalIgnoreCase))
            {
                input.Clear();
                Notice("Already excluded.");
                return;
            }
            await ChangeLocations(app.Roots,[..app.Config.Exclude,value]);
        }
        var add=Icon("\uE710","Add exclusion",AddRule);add.IsEnabled=false;add.Margin=new(6,0,0,0);
        input.TextChanged+=(_,_)=>{add.IsEnabled=!string.IsNullOrWhiteSpace(input.Text);hint.Visibility=input.Text==""?Visibility.Visible:Visibility.Collapsed;};
        input.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;AddRule();}};
        Studio.Dock(field,add,System.Windows.Controls.Dock.Right);
        var editor=new Grid();editor.Children.Add(input);editor.Children.Add(hint);field.Children.Add(editor);skips.Children.Add(field);
        Link(skips,"Restore default locations and exclusions","\uE777",async ()=>{
            if(!Confirm("Restore the standard search locations and exclusions? Custom rules will be replaced."))return;
            await ChangeLocations(await Task.Run(()=>FileService.DefaultRoots().Where(Directory.Exists).ToArray()),new Preferences().Exclude);
        });
    }
    async Task ChangeLocations(string[] roots,string[] exclude)
    {
        await Change(async ()=>{
            var valid=await Task.Run(()=>{
                var existing=app.Roots.ToHashSet(StringComparer.OrdinalIgnoreCase);
                string[] paths=roots.Select(Path.GetFullPath).Select(Path.TrimEndingDirectorySeparator).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                foreach(string path in paths.Where(p=>!existing.Contains(p)))
                {
                    if(!Apps.Local(path) || !Directory.Exists(path))throw new IOException("Choose an available local folder or drive.");
                    for(DirectoryInfo? dir=new(path);dir!=null;dir=dir.Parent)
                        if((dir.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)
                            throw new IOException("Choose a local folder outside junctions, links and online-only folders.");
                }
                return paths;
            });
            string[] rules=exclude.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if(valid.SequenceEqual(app.Roots) && rules.SequenceEqual(app.Config.Exclude))return;
            var next=app.Config with{Roots=valid,Exclude=rules};
            if(!app.Config.Paused)await app.Files.Configure(next);
            app.Roots=valid;Update(next);
            if(app.Config.Paused)Notice("Saved. Changes will apply when indexing resumes.");
        });
    }
}
