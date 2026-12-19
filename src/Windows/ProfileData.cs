using System.IO;
using System.Text.Json;
using Lumen.Core;

namespace Lumen.Windows;

// The allow-list is the format. Never serialize a runtime configuration, chat store, extension or database.
public sealed record SharedOptions(int NoteSize,bool NoteTop,bool NotePreview,bool NoteSpelling);
public sealed record SharedAlias(string Alias,bool Pinned);

public sealed record ProfileData(Preferences Config,Snippet[] Snippets,Layout[] Layouts,Note[] Notes,
    AssistantSettings Assistant,Library Commands,ModelSettings Models)
{
    public static readonly string[] Kinds=["theme","settings","alias","snippet","link","layout","note","prompt","voice","workflow","skill"];
    public static readonly string[] Shareable=["theme","snippet","link","prompt","voice","workflow","skill"];
    public static string Title(string kind)=>kind switch {
        "theme"=>"Appearance","settings"=>"Note preferences","alias"=>"Aliases and favorites",
        "snippet"=>"Snippets","link"=>"Quicklinks","layout"=>"Window layouts","note"=>"Notes",
        "prompt"=>"Writing prompts","voice"=>"Dictation styles","workflow"=>"Command workflows","skill"=>"AI skills",
        _=>throw new InvalidDataException("Unknown category.")
    };
    static bool PortableId(string id)=>!id.Contains('\\') && !id.Contains("://") &&
        !new[]{"file:","dir:","note:","answer:","browser:","clip:"}.Any(x=>id.StartsWith(x,StringComparison.OrdinalIgnoreCase));

    public ExchangeDocument Export()
    {
        List<ExchangeItem> items=[];
        void Put<T>(string kind,string id,T value) where T:class=>items.Add(ExchangeItem.From(kind,id,value));
        Put("theme","current",new ThemePack(1,Config.Theme,Config.Style));
        Put("settings","current",new SharedOptions(Config.NoteSize,Config.NoteTop,Config.NotePreview,Config.NoteSpelling));
        foreach(var (id,binding) in Config.Bindings)
            if(PortableId(id) && binding.File==null && (binding.Alias!="" || binding.Pinned))
                Put("alias",id,new SharedAlias(binding.Alias,binding.Pinned));
        foreach(var x in Snippets)Put("snippet",x.Id,x);
        foreach(var x in Config.Links)Put("link",x.Id,x);
        foreach(var x in Layouts)Put("layout",x.Id,x);
        foreach(var x in Notes)Put("note",x.Id,x);
        foreach(var x in Assistant.Presets)Put("prompt",x.Id,x);
        foreach(var x in Models.Styles)Put("voice",x.Id,x);
        foreach(var x in Commands.Workflows)Put("workflow",x.Id,x with{Enabled=false});
        foreach(var x in Assistant.Skills)Put("skill",x.Id,x with{Enabled=false});
        var result=new ExchangeDocument(1,"backup","",items.OrderBy(x=>x.Key,StringComparer.Ordinal).ToArray());
        Validate(result);
        return result;
    }

    public static string Label(ExchangeItem item)
    {
        if(item.Value==null)return Title(item.Kind);
        return item.Kind switch {
            "theme"=>item.Get<ThemePack>().Name,"settings"=>"Note preferences","alias"=>item.Get<SharedAlias>().Alias is {Length:>0} a?a:"Favorite",
            "snippet"=>item.Get<Snippet>().Name,"link"=>item.Get<Link>().Name,"layout"=>item.Get<Layout>().Name,
            "note"=>item.Get<Note>().Title,"prompt"=>item.Get<Prompt>().Name,"voice"=>item.Get<VoiceStyle>().Name,
            "workflow"=>item.Get<Workflow>().Name,"skill"=>item.Get<Skill>().Name,_=>throw new FormatException()
        };
    }
    public static void Validate(ExchangeDocument document)
    {
        document.Validate();
        foreach(var item in document.Items)
        {
            if(!Kinds.Contains(item.Kind) || document.Purpose=="pack" && !Shareable.Contains(item.Kind) ||
                item.Kind is "settings" or "theme" && (item.Id!="current" || !item.Value.HasValue))
                throw new InvalidDataException("This category cannot be imported.");
            if(!item.Value.HasValue)continue;
            bool Name(string s)=>!string.IsNullOrWhiteSpace(s) && !s.Any(char.IsControl) && s.Length<=256;
            bool GuidId(string id)=>id==item.Id && Guid.TryParseExact(id,"N",out _);
            bool valid;
            switch(item.Kind)
            {
                case "theme":
                    var theme=item.Get<ThemePack>();
                    valid=theme.Version==1 && Appearance.Presets.Contains(theme.Name) && theme.Style.Valid();
                    break;
                case "settings":
                    valid=item.Get<SharedOptions>().NoteSize is >=12 and <=22;
                    break;
                case "alias":
                    var alias=item.Get<SharedAlias>();
                    valid=PortableId(item.Id) && alias.Alias.Length<=256 && !alias.Alias.Any(char.IsControl) &&
                        (alias.Pinned || !string.IsNullOrWhiteSpace(alias.Alias));
                    break;
                case "note":
                    var note=item.Get<Note>();
                    valid=note.Id==item.Id && note.Id.Length<=128 && note.Id.All(x=>char.IsAsciiLetterOrDigit(x) || x is '_' or '-') &&
                        !note.Body.Contains('\0') && note.Modified is >=0 and <=253402300799;
                    break;
                case "snippet":
                    var snip=item.Get<Snippet>();
                    valid=GuidId(snip.Id) && Name(snip.Name) && snip.Alias.Length<=256 && !snip.Alias.Any(char.IsWhiteSpace) &&
                        !snip.Alias.Any(char.IsControl) && snip.Body.Length>0 && !snip.Body.Contains('\0') &&
                        snip.Folder.Length<=1024 && snip.Tags.Length<=4096;
                    break;
                case "link":
                    var link=item.Get<Link>();
                    valid=GuidId(link.Id) && link.Valid() && Name(link.Name) && !link.Template.Any(char.IsControl) &&
                        (document.Purpose!="pack" || link.Web || link.Template.StartsWith("ms-settings:",StringComparison.Ordinal));
                    break;
                case "layout":
                    var layout=item.Get<Layout>();
                    valid=GuidId(layout.Id) && Name(layout.Name) && layout.Tiles is {Length:>0 and <=2048} &&
                        layout.Tiles.All(t=>t!=null && Name(t.Process) && t.Index is >=0 and <10000 && t.Screen is >=-1 and <1024 &&
                            t.X is >=-32 and <=32 && t.Y is >=-32 and <=32 && t.Width is >0 and <=32 && t.Height is >0 and <=32);
                    break;
                case "prompt":
                    var p=item.Get<Prompt>();
                    valid=p.Id==item.Id && Manifest.Key(p.Id) && !Prompt.BuiltIn.Any(x=>x.Id==p.Id) &&
                        Manifest.Title(p.Name) && !string.IsNullOrWhiteSpace(p.Instruction) && p.Instruction.Length<=32768;
                    break;
                case "voice":
                    var style=item.Get<VoiceStyle>();
                    valid=style.Id==item.Id && (GuidId(style.Id) || Manifest.Key(style.Id)) && Manifest.Title(style.Name)
                        && style.Prefix.Length<=16384 && style.Suffix.Length<=16384 && style.Corrections.Length<=131072;
                    if(valid)style.Apply("Test");
                    break;
                case "workflow":
                    var wf=item.Get<Workflow>();
                    wf.Validate();
                    valid=wf.Id==item.Id && !wf.Enabled;
                    break;
                case "skill":
                    var skill=item.Get<Skill>();
                    skill.Validate();
                    valid=skill.Id==item.Id && !skill.Enabled;
                    break;
                default:throw new InvalidDataException("Unknown data type.");
            }
            if(!valid)throw new FormatException("Check the data in "+Title(item.Kind)+".");
        }
        var live=document.Items.Where(x=>x.Value.HasValue).ToArray();
        void Unique(string kind,Func<ExchangeItem,string> alias)
        {
            var keys=live.Where(x=>x.Kind==kind).Select(alias).Where(x=>x.Length>0).ToArray();
            if(keys.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=keys.Length)
                throw new FormatException("Resolve duplicate keywords in "+Title(kind)+" before importing.");
        }
        Unique("link",x=>x.Get<Link>().Alias);
        Unique("snippet",x=>x.Get<Snippet>().Alias);
        Unique("alias",x=>new Lexeme(x.Get<SharedAlias>().Alias).Text);
    }

    public static ExchangeItem? Copy(ExchangeItem item)
    {
        string id=Sync.ConflictId(item);
        static string Name(string s)=>s[..Math.Min(84,s.Length)]+" (conflict)";
        switch(item.Kind)
        {
            case "note":
                var n=item.Get<Note>();
                return ExchangeItem.From(item.Kind,id,n with{Id=id,Body="# "+Name(n.Title)+"\n\n"+n.Body});
            case "snippet":
                var s=item.Get<Snippet>();
                return ExchangeItem.From(item.Kind,id,s with{Id=id,Name=Name(s.Name),Alias=""});
            case "link":
                var l=item.Get<Link>();
                return ExchangeItem.From(item.Kind,id,l with{Id=id,Name=Name(l.Name),Alias=l.Template.Contains("{query}")?"copy-"+id[..10]:""});
            case "prompt":
                var p=item.Get<Prompt>();
                return ExchangeItem.From(item.Kind,"p"+id,p with{Id="p"+id,Name=Name(p.Name)});
            case "workflow":
                var w=item.Get<Workflow>();
                return ExchangeItem.From(item.Kind,"w"+id,w with{Id="w"+id,Name=Name(w.Name),Enabled=false});
            case "layout":
                var a=item.Get<Layout>();
                return ExchangeItem.From(item.Kind,id,a with{Id=id,Name=Name(a.Name)});
            case "voice":
                var v=item.Get<VoiceStyle>();
                return ExchangeItem.From(item.Kind,id,v with{Id=id,Name=Name(v.Name)});
            case "skill":
                var k=item.Get<Skill>();
                return ExchangeItem.From(item.Kind,id,k with{Id=id,Name=Name(k.Name),Enabled=false});
            default:return null; // Singletons can only have one live value. The other goes to the protected conflict archive.
        }
    }

    public ProfileData Apply(ExchangePlan plan)
    {
        var doc=plan.Active();Validate(doc);
        var changed=plan.Changes.Select(x=>x.Item.Key).ToHashSet();
        var items=doc.Items.ToLookup(x=>x.Kind);
        T[] All<T>(string kind) where T:class=>items[kind].Select(item=>item.Get<T>()).ToArray();
        var appearance=All<ThemePack>("theme").Single();
        var options=All<SharedOptions>("settings").Single();
        var map=new Dictionary<string,Binding>(Config.Bindings);
        foreach(var change in plan.Changes.Where(x=>x.Item.Kind=="alias"))
        {
            var id=change.Item.Id;
            var entry=map.GetValueOrDefault(id)??new();
            var patch=change.Item.Value==null?new SharedAlias("",false):change.Item.Get<SharedAlias>();
            var next=entry with{Pinned=patch.Pinned,Alias=patch.Alias};
            if(next==new Binding())map.Remove(id);else map[id]=next;
        }
        var prefs=Config with{
            Bindings=map,Style=appearance.Style,Theme=appearance.Name,NoteSize=options.NoteSize,NoteTop=options.NoteTop,
            NotePreview=options.NotePreview,NoteSpelling=options.NoteSpelling,Links=All<Link>("link")
        };
        var skills=All<Skill>("skill").Select(s=>s with{Enabled=!changed.Contains("skill/"+s.Id) &&
            Assistant.Skills.Any(x=>x.Id==s.Id && x.Enabled)}).ToArray();
        var assistant=Assistant with{Presets=All<Prompt>("prompt"),Skills=skills,
            Schedule=Assistant.Schedule.Where(x=>!changed.Contains("skill/"+x.SkillId)).ToArray()};
        assistant.CheckTools();
        var tasks=All<Workflow>("workflow").Select(w=>w with{Enabled=!changed.Contains("workflow/"+w.Id) &&
            Commands.Workflows.Any(x=>x.Id==w.Id && x.Enabled)}).ToArray();
        var library=Commands with{Workflows=tasks};
        library.Validate();
        var styles=All<VoiceStyle>("voice");
        if(styles.Length==0)throw new InvalidDataException("At least one dictation style is required.");
        return new(prefs,All<Snippet>("snippet"),All<Layout>("layout"),All<Note>("note"),assistant,library,Models with{Styles=styles});
    }
}
