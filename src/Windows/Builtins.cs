using Lumen.Core;

namespace Lumen.Windows;

/// <summary>Offline-capable command catalog used by the launcher and its reference workloads.</summary>
public static class Builtins
{
    static readonly Entry[] CoreCommands=[
        new("calc-history",Kind.Command,"Calculator History","calc-history","This session"),
        new("settings",Kind.Command,"Open Settings","settings"),
        new("chat",Kind.Command,"AI Chat","quick","Saved conversations"),
        new("ai-settings",Kind.Command,"AI Settings","ai-settings","Models and prompts"),
        new("data",Kind.Command,"Backup and Sync","data","Export · Restore · Share"),
        new("updates",Kind.Command,"Check for Updates","updates","Lumen · Version and checksums"),
        new("usage",Kind.Command,"Local Usage","usage","Activity summary"),
        new("ai-tools",Kind.Command,"AI Tools and Skills","ai-tools","Permissions and daily briefs"),
        new("dictation",Kind.Command,"Dictate Text","dictation","Local speech recognition"),
        new("translate",Kind.Command,"Translate Text","translate","Offline"),
        new("models",Kind.Command,"Manage Local Models","models","Speech, translation and AI"),
        new("extensions",Kind.Command,"Scripts and Extensions","extensions","Manage trusted commands"),
        new("run-command",Kind.Command,"Run Command","run-command","Scripts and workflows"),
        new("calendar",Kind.Command,"Calendar and Reminders","calendar","Events · ICS"),
        new("clock",Kind.Command,"Timers and Focus","clock","Pomodoro · Stopwatch"),
        new("watch",Kind.Command,"Stopwatch","watch"),
        new("pomodoro",Kind.Command,"Start Pomodoro","pomodoro","25 min focus"),
        new("notes",Kind.Command,"Search Notes","notes","Full text"),
        new("daily",Kind.Command,"Create Daily Note","daily","Today"),
        new("new-note",Kind.Command,"New Note","new-note","Markdown"),
        new("sequence",Kind.Command,"Paste Sequentially","sequence","Newest to oldest"),
        new("sequence-reset",Kind.Command,"Reset Paste Sequence","sequence-reset","Start again"),
        new("clips",Kind.Command,"Clipboard History","clips","Search and paste"),
        new("snippets",Kind.Command,"Manage Snippets","snippets","Text expansion"),
        new("links",Kind.Command,"Manage Quicklinks","links","Links and currencies"),
        new("folders",Kind.Command,"Indexing Settings","folders","File search")];

    static readonly Entry[] SystemCommands=SystemTools.Commands().Concat(new Entry[]
    {
        new("spotify",Kind.Command,"Spotify Controls","spotify","Local playback"),
        new("github",Kind.Command,"GitHub Search · Repositories, Issues and Pull Requests","github","Online"),
        new("dev",Kind.Command,"Developer Tools","Format JSON","Text utilities"),
        new("capture:region",Kind.Command,"Capture Region","region","Screenshot"),
        new("capture:screen",Kind.Command,"Capture Screen","screen","Screenshot"),
        new("capture:window",Kind.Command,"Capture Window","window","Screenshot"),
        new("capture:ocr",Kind.Command,"OCR Screen Text","ocr","Select region"),
        new("capture:color",Kind.Command,"Color Picker","color","Pick from screen"),
        new("autoquit",Kind.Command,"Auto Quit Rules","autoquit"),
        new("installed",Kind.Command,"Search Installed Software","installed"),
        new("arrange",Kind.Command,"Arrange Window","arrange","Choose a snap position"),
        new("switch",Kind.Command,"Switch Windows","switch","Find a window"),
        new("layouts",Kind.Command,"Save Current Layout","layouts","Window positions"),
        new("manage-layouts",Kind.Command,"Manage Layouts","manage-layouts"),
        new("process",Kind.Command,"Process Manager","process","Resources and close requests"),
        new("version",Kind.Command,"Copy Windows Version","version"),
        new("packages",Kind.Command,"WinGet Packages","packages","Online · Search, install, update")
    }).Concat(Developer.Names.Select(name=>new Entry("dev:"+name,Kind.Command,name,name,"Developer"))).ToArray();

    static readonly Entry[] Writing=Prompt.BuiltIn.Select(p=>new Entry("write:"+p.Id,Kind.Command,p.Name,p.Id,p.Id=="quick"?"Temporary chat":"AI prompt")).ToArray();

    public static IEnumerable<Entry> Catalog(bool offline, bool winget) => CoreCommands.Concat(Writing)
        .Concat(SystemCommands.Where(e=>(e.Id!="packages" || !offline && winget) && (e.Id!="github" || !offline)));
}
