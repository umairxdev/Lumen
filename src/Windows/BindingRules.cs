using Lumen.Core;

namespace Lumen.Windows;

// Compare modifiers and virtual keys, so spelling, modifier order and Hyper do not hide collisions.
public static class BindingRules
{
    public static string Conflict(Preferences prefs,string? entryId,string alias,string shortcut,Func<string,string?> name,string activeLauncher="")
    {
        var normalized=alias.Length==0?"":new Lexeme(alias).Text;
        if(normalized.Length>0)
        {
            var other=prefs.Bindings.FirstOrDefault(p=>p.Key!=entryId && p.Value.Alias.Length>0 && new Lexeme(p.Value.Alias).Text==normalized);
            if(other.Key!=null)return $"That alias belongs to {name(other.Key)??"another item"}.";
            var link=prefs.Links.FirstOrDefault(x=>"link:"+x.Id!=entryId && x.Alias.Length>0 && new Lexeme(x.Alias).Text==normalized);
            if(link!=null)return $"That alias belongs to {link.Name}.";
        }
        if(shortcut=="")return entryId==null?"Choose how to open Lumen.":"";
        if(shortcut.StartsWith("Hyper+",StringComparison.OrdinalIgnoreCase) && prefs.Hyper=="Off")
            return "Turn on Hyper in General or choose another combination.";
        if(!Hotkeys.Parse(Hotkeys.Resolve(shortcut,prefs.Hyper),out uint mods,out int vk))
            return "Use Ctrl or Alt with a letter, number, function key, comma, period or Space.";
        bool Same(string raw)=>Hotkeys.Parse(Hotkeys.Resolve(raw,prefs.Hyper),out uint m,out int k) && mods==m && vk==k;
        if(entryId!=null && (Same(prefs.Shortcut) || activeLauncher!="" && Same(activeLauncher)))return "That shortcut opens Lumen.";
        foreach(var (id,binding) in prefs.Bindings)
            if(id!=entryId && binding.Shortcut!="" && Same(binding.Shortcut))
                return $"That shortcut belongs to {name(id)??"another item"}.";
        return "";
    }
}
