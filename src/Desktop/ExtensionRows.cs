namespace Lumen;

internal sealed record ExtensionRow(string Key,string Name,string Category,string Detail,string Glyph,
    string Blocked="",Addon? Installed=null,AddonCommand? Command=null,Workflow? Flow=null,AddonPackage? Example=null,Entry? Runnable=null)
{
    public string Aside=>Blocked!=""?Blocked:Category;
    public string Subtitle=>Blocked!=""?Blocked+"  ·  "+Detail:Example!=null?"Example  ·  "+Detail:Detail;
    public string Keywords=>string.Join(" ",Name,Key,Detail,Category,Blocked,Command?.Runtime,
        Installed!=null && Command==null?string.Join(" ",Installed.Package.Commands.Select(x=>x.Name)):"",
        Example==null?"":string.Join(" ",Example.Info.Commands.Select(x=>x.Name)));
    public override string ToString()=>Name+", "+Aside+", "+Detail;
    public static ExtensionRow[] Items(Library lib,bool offline,IEnumerable<AddonPackage> examples)
    {
        var result=new List<ExtensionRow>();
        var available=lib.Catalog(offline).ToDictionary(x=>x.Id);
        foreach(var addon in lib.Installed.OrderBy(x=>x.Package.Name))
        {
            var info=addon.Package;
            string blocked=!addon.Enabled?"Disabled":lib.SafeMode?"Safe mode":
                offline && info.Permissions.Contains("network")?"Online only":"";
            int count=info.Commands.Length;
            string kind=info.Id.StartsWith("user",StringComparison.Ordinal) && info.Id.Length==36 && count==1?"Script":"Extension";
            result.Add(new("group:"+info.Id,info.Name,kind,$"v{info.Version}  ·  {count} "+(count==1?"command":"commands"),
                kind=="Script"?"\uE756":"\uE74C",blocked,addon));
            foreach(var command in info.Commands)
            {
                string key="addon:"+info.Id+"/"+command.Id;
                result.Add(new(key,command.Name,"Command",info.Name,command.Icon switch
                {
                    "game"=>"\uE7FC","text"=>"\uE8E9","tools"=>"\uE90F",_=>"\uE756"
                },blocked,addon,command,Runnable:available.GetValueOrDefault(key)));
            }
        }
        foreach(var flow in lib.Workflows.OrderBy(x=>x.Name))
        {
            string key="chain:"+flow.Id;
            string blocked=!flow.Enabled?"Disabled":lib.SafeMode?"Safe mode":!available.ContainsKey(key)?"Needs attention":"";
            result.Add(new(key,flow.Name,"Workflow",flow.Steps.Length+(flow.Steps.Length==1?" step":" steps"),"\uE71B",blocked,
                Flow:flow,Runnable:available.GetValueOrDefault(key)));
        }
        foreach(var pkg in examples)
        {
            var info=pkg.Info;
            if(lib.Installed.Any(x=>string.Equals(x.Package.Id,info.Id,StringComparison.OrdinalIgnoreCase)))continue;
            string note=info.Id switch{"kitchen"=>"Greeting and letter case","bitgarden"=>"Keyboard puzzle","linkkit"=>"Clean URLs and format Markdown","myExtension"=>"Python starter",_=>info.Commands[0].Name};
            result.Add(new("example:"+info.Id,info.Name,"Example",note,info.Id switch{"bitgarden"=>"\uE7FC","linkkit"=>"\uE71B","kitchen"=>"\uE8E9",_=>"\uE74C"},Example:pkg));
        }
        return result.ToArray();
    }
    public static ExtensionRow[] Filter(ExtensionRow[] rows,string scope,string query)
    {
        var words=query.Trim().Split(' ',StringSplitOptions.RemoveEmptyEntries);
        return rows.Where(x=>scope switch
        {
            "Commands"=>x.Command!=null || x.Flow!=null,
            "Workflows"=>x.Flow!=null,
            "Examples"=>x.Example!=null,
            "Installed"=>x.Installed!=null && x.Command==null,
            _=>x.Command==null || words.Length>0
        }).Where(x=>words.All(t=>x.Keywords.Contains(t,StringComparison.OrdinalIgnoreCase)))
        .OrderByDescending(x=>words.Length>0 && x.Name.StartsWith(query.Trim(),StringComparison.OrdinalIgnoreCase))
        .ThenBy(x=>x.Blocked!="").ToArray();
    }
}
