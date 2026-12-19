namespace Lumen;

public partial class NoteWindow
{
    void Outline()
    {
        if(loading || deleting || closing)return;
        var entries=new List<ShelfAction>();
        int position=0;
        bool code=false;
        foreach(string line in Editor.Text.Split('\n'))
        {
            int offset=position;
            position+=line.Length+1;
            var raw=line.TrimEnd('\r');
            if(raw.StartsWith("\u0060\u0060\u0060") || raw.StartsWith("~~~")){code=!code;continue;}
            if(code)continue;
            int level=raw.TakeWhile(c=>c=='#').Count();
            bool heading=level is >0 and <=6 && raw.Length>level && raw[level]==' ';
            var task=NoteFormatting.TaskLine().Match(raw);
            if(!heading && !task.Success)continue;
            string title=heading?raw[(level+1)..].Trim():task.Groups["tail"].Value.Trim();
            string mark=heading?"\uE8D2":task.Groups["mark"].Value.Trim()==""?"\uE739":"\uE73A";
            if(title=="")continue;
            entries.Add(new(title[..Math.Min(title.Length,120)],mark,heading?"H"+level:"Task",()=>{
                ShowPreview(false);Editor.Select(offset,raw.Length);
                Editor.ScrollToLine(Editor.GetLineIndexFromCharacterIndex(offset));Editor.Focus();
            }));
        }
        if(entries.Count==0){Report("Add a heading or checklist to navigate this note.");return;}
        shelf.Show(entries);
    }
    async Task LinkNote()
    {
        if(trash || loading || deleting)return;
        var initial=current.Id;
        var picker=new NotesWindow(initial){Owner=this};
        if(picker.ShowDialog()!=true || picker.Chosen is not string id)return;
        var note=await Task.Run(()=>app.Book.Value.Get(id),lifetime.Token);
        if(note==null || current.Id!=initial || closing)return;
        if(preview)ShowPreview(false);
        string title=note.Title.Replace('[','(').Replace(']',')');
        string link="["+title+"](note:"+note.Id+")";
        Replace(new(Editor.SelectionStart,Editor.SelectionLength,link,link.Length,0));
        FocusDocument();await Flush();
    }
    async Task Summarize()
    {
        if(loading || deleting || trash || closing)return;
        string id=current.Id;
        var selected=preview?Preview.Selection.Text:Editor.SelectedText;
        string input=string.IsNullOrWhiteSpace(selected)?Editor.Text:selected;
        if(input.Trim()=="")return;
        await Flush();
        if(current.Id!=id || closing)return;
        var review=new ReviewWindow("Review note context",input,true,"Continue","Choose what to include in a temporary chat. You will choose the model and send the request."){Owner=this};
        if(review.ShowDialog()!=true || string.IsNullOrWhiteSpace(review.Value))return;
        var compose=new WritingWindow(0,"summary",true,"Summarize this note.",review.Value,true){Owner=this};
        compose.ShowDialog();
        if(compose.Insertion is not {Length:>0} value || closing || id!=current.Id)return;
        bool reading=preview;
        string appendix="\r\n\r\n## Summary\r\n"+value;
        Replace(new(Editor.Text.Length,0,appendix,appendix.Length,0));await Flush();
        if(reading){ShowPreview(true);Preview.ScrollToEnd();}
        else {Editor.ScrollToEnd();Editor.Focus();}
    }
}
