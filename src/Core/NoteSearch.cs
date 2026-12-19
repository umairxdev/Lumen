namespace Lumen.Core;

public sealed class NoteSearch
{
    readonly int[] starts;
    public int Count=>starts.Length;
    public int this[int index]=>starts[index];
    public string Body {get;}
    public string Term {get;}
    public bool MatchCase {get;}
    public NoteSearch(string body,string term,bool matchCase=false,CancellationToken token=default)
    {
        Body=body;Term=term;MatchCase=matchCase;
        if(term.Length==0){starts=[];return;}
        var hits=new List<int>();
        for(int i=0;i<=body.Length-term.Length;)
        {
            token.ThrowIfCancellationRequested();
            int hit=body.IndexOf(term,i,matchCase?StringComparison.Ordinal:StringComparison.OrdinalIgnoreCase);
            if(hit<0)break;
            hits.Add(hit);
            i=hit+term.Length;
        }
        starts=hits.ToArray();
    }
    public int AtOrAfter(int position)
    {
        if(Count==0)return -1;
        int found=Array.BinarySearch(starts,position);
        if(found<0)found=~found;
        return found==Count?0:found;
    }
    public int Before(int position)
    {
        if(Count==0)return -1;
        int next=AtOrAfter(position);
        return next==0?Count-1:next-1;
    }
    public NoteEdit Substitute(int index,string value)
    {
        int pos=starts[index];
        return new(pos,Term.Length,value,value.Length,0);
    }
    public NoteEdit? SubstituteAll(string value)
    {
        if(Count==0)return null;
        long length=Body.Length+(long)(value.Length-Term.Length)*Count;
        if(length>Math.Max(16_777_216,Body.Length))throw new InvalidOperationException("The result would exceed 16 million characters. Use a shorter replacement.");
        string changed=Body.Replace(Term,value,MatchCase?StringComparison.Ordinal:StringComparison.OrdinalIgnoreCase);
        return new(0,Body.Length,changed,starts[0],value.Length);
    }
}
