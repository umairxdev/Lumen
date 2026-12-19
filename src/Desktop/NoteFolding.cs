using System.Windows.Documents;

namespace Lumen;

public partial class NoteWindow
{
    readonly HashSet<int> folded=[];
    IReadOnlyList<NoteSection> sections=[];
    Task viewSave=Task.CompletedTask;
    void RestoreFolds(string state)
    {
        folded.Clear();sections=[];
        foreach(string token in state.Split(',',StringSplitOptions.RemoveEmptyEntries))
            if(int.TryParse(token,out int index) && index is >=0 and <5000)folded.Add(index);
    }
    string FoldState()=>string.Join(",",folded.Order());
    void ReadHeadings(string[] lines)
    {
        var next=NoteFormatting.Sections(lines);
        if(sections.Count>0 && folded.Count>0)
        {
            // Edits above a folded block should not hide a different section.
            var old=folded.Where(i=>i<sections.Count).Select(i=>sections[i]).ToArray();
            folded.Clear();
            foreach(var before in old)
            {
                if(before.Number<next.Count && next[before.Number] is {} same && same.Level==before.Level && same.Title==before.Title)
                    folded.Add(same.Number);
                else
                {
                    var moved=next.Where(h=>h.Title==before.Title && h.Level==before.Level).Take(2).ToArray();
                    if(moved.Length==1)folded.Add(moved[0].Number);
                }
            }
        }
        sections=next;
        folded.RemoveWhere(i=>i>=sections.Count || !sections[i].HasBody);
    }
    void AddFold(Paragraph heading,NoteSection section)
    {
        bool hidden=folded.Contains(section.Number);
        string label=(hidden?"Expand ":"Collapse ")+section.Title;
        var marker=Studio.Icon(hidden?"\uE76C":"\uE70D",label,()=>ToggleSection(section.Number),11);
        marker.Width=22;marker.MinHeight=0;marker.Height=20;
        marker.Margin=new(4,0,0,0);
        var arrow=new System.Windows.Shapes.Path{Data=Geometry.Parse(hidden?"M1 1 L5 5 L1 9":"M1 1 L5 5 L9 1"),
            StrokeThickness=1.3,StrokeLineJoin=PenLineJoin.Round,StrokeEndLineCap=PenLineCap.Round,StrokeStartLineCap=PenLineCap.Round,
            Width=hidden?6:9,Height=hidden?9:6,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        arrow.SetResourceReference(System.Windows.Shapes.Path.StrokeProperty,hidden?"Accent":"Muted");
        marker.Content=arrow;
        heading.Inlines.Add(new InlineUIContainer(marker){BaselineAlignment=BaselineAlignment.Center});
        if(hidden)
        {
            int count=section.End-section.Line-1;
            var summary=new Run(count==1?"1 line":count+" lines"){FontWeight=FontWeights.Normal,FontSize=11.5};
            summary.SetResourceReference(ForegroundProperty,"Muted");
            heading.Inlines.Add(summary);
        }
    }
    void ToggleSection(int number)
    {
        if(!preview || trash || closing || loading || number<0 || number>=sections.Count || !sections[number].HasBody)return;
        if(!folded.Add(number))folded.Remove(number);
        UpdateView();
    }
    void FoldAll(bool hide)
    {
        if(trash || closing || loading)return;
        if(!preview)ShowPreview(true);
        folded.Clear();
        if(hide)foreach(var part in sections.Where(s=>s.HasBody && s.Level<=3))folded.Add(part.Number);
        UpdateView();
    }
    void UpdateView()
    {
        var offset=Preview.VerticalOffset;
        current=current with{Folds=FoldState()};
        Compose();
        Dispatcher.InvokeAsync(()=>Preview.ScrollToVerticalOffset(offset));
        Preview.Focus();
        if(dirty)return;
        var note=current;
        var previous=viewSave;
        var pending=saving;
        viewSave=StoreView(note,previous,pending);
    }
    async Task StoreView(Note note,Task previous,Task pending)
    {
        try
        {
            await previous;await pending;
            await Task.Run(()=>app.Book.Value.SaveView(note.Id,note.Body,note.Folds));
        }
        catch(Exception){if(!closing && note.Id==current.Id)Report("Couldn't remember the collapsed sections.",true);}
    }
    void HeadingMenu()
    {
        if(!preview || trash)return;
        shelf.Show(sections.Where(x=>x.HasBody && x.Level<=3).Select(s=>new ShelfAction(
            (folded.Contains(s.Number)?"Expand ":"Collapse ")+s.Title,folded.Contains(s.Number)?"\uE76C":"\uE70D","",()=>ToggleSection(s.Number),"Headings")));
    }
}
