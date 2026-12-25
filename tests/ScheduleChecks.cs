using Lumen.Core;
static class ScheduleChecks
{
    public static void Run(Action<bool,string> check)
    {
        var root=Path.Combine(Path.GetTempPath(),"LumenNotes-"+Guid.NewGuid().ToString("N"));
        try
        {
            static string Edited(string text,NoteEdit edit)=>text.Remove(edit.Start,edit.Removed).Insert(edit.Start,edit.Replacement);
            var branchTasks="- [ ] Plan\r\n  - [ ] Draft\r\n  - [x] Review\r\n- [ ] Send";
            var done=Edited(branchTasks,NoteFormatting.ToggleBranch(branchTasks,0));
            check(done=="- [x] Plan\r\n  - [x] Draft\r\n  - [x] Review\r\n- [ ] Send","complete subtasks without modifying siblings");
            check(Edited(done,NoteFormatting.ToggleBranch(done,0))==branchTasks.Replace("[x]","[ ]"),"clear nested checks in one change");
            var numbered="1. Test\n  - Nested\n2. Ship\n3. Repeat";
            check(Edited(numbered,NoteFormatting.Reorder(numbered,0,3)!)=="1. Ship\n2. Repeat\n3. Test\n  - Nested" &&
                NoteFormatting.Reorder(numbered,1,3)==null,"move to sibling preserves numbering and children");
            check(new Note("p","# Plan\r\n\r\n- [ ] Design review\r\n## Decisions",false,1).Preview=="Design review" &&
                new Note("p","Title\n\n",false,1).Preview=="No additional text","note cards show the first meaningful line");
            var book=new Notebook(root);
            book.Save("a","buy milk",true);
            check(book.Search("mil",default).Single().Pinned,"note text and pin");
            book.Save("a","buy tea",false);
            check(book.Get("a",true)?.Body=="buy milk" && book.Search("milk",default).Count==0 && new Notebook(root).Get("a")?.Body=="buy tea","note recovery and FTS update");
            check(book.Revisions("a").Any(v=>v.Body=="buy milk"),"previous note versions");
            book.Save("task","# Launch plan\r\n- [ ] Check the icon",true);
            check(book.Search("check ic",default,scope:NoteScope.Tasks).Single().Id=="task" &&
                book.Search("",default,scope:NoteScope.Pinned).Single().Id=="task","open tasks and pinned library");
            book.Trash("task");
            check(book.Search("check",default).Count==0 && book.Get("task")==null && book.IsTrashed("task") &&
                new Notebook(root).Search("launch",default,scope:NoteScope.Trash).Single().Id=="task","trash survives restart and hides from search");
            try{book.Save("task","stale save",false);check(false,"trash overwritten");}
            catch(InvalidOperationException){check(true,"prevent a stale write from restoring trash");}
            book.Trash("task",true);
            check(book.Get("task")?.Body.Contains("icon")==true,"restore original note");
            book.Trash("task",permanent:true);
            check(book.Get("task")!=null,"live note cannot be permanently removed");
            book.Trash("task");book.Trash("task",permanent:true);
            check(book.Get("task",includeTrash:true)==null && book.Revisions("task").Count==0 &&
                book.Search("launch",default,scope:NoteScope.Trash).Count==0,"permanent removal clears index and versions");
            static string Apply(string body,NoteEdit edit)=>body.Remove(edit.Start,edit.Removed).Insert(edit.Start,edit.Replacement);
            const string task="Task one\r\nTask two";
            var multi=NoteFormatting.Change(task,0,task.Length,"task");
            var tasks=Apply(task,multi);
            check(tasks=="- [ ] Task one\r\n- [ ] Task two" &&
                Apply(tasks,NoteFormatting.Change(tasks,20,0,"toggle"))=="- [ ] Task one\r\n- [x] Task two","multiline checklist and task toggle");
            check(Apply("Plan",NoteFormatting.Change("Plan",0,4,"bold"))=="**Plan**" &&
                Apply("**Plan**",NoteFormatting.Change("**Plan**",2,4,"bold"))=="Plan","reversible inline formatting");
            check(NoteFormatting.ContinueList("2. Review",9)?.Replacement==Environment.NewLine+"3. " &&
                NoteFormatting.ContinueList("- [x] Done",10)?.Replacement==Environment.NewLine+"- [ ] " &&
                NoteFormatting.ContinueList("- ",2)?.Replacement=="","smart list continuation and exit");
            var search=new NoteSearch("Beta βeta BETA Beta","Beta");
            check(search.Count==3 && search.Before(0)==2 && search.AtOrAfter(1)==1 && search.AtOrAfter(30)==0,"find wraps in both directions");
            check(Apply(search.Body,search.Substitute(1,"β"))=="Beta βeta β Beta" &&
                Apply(search.Body,search.SubstituteAll("$1")!)=="$1 βeta $1 $1","literal replacement keeps unmatched Unicode text");
            check(new NoteSearch(search.Body,"Beta",true).Count==2 && new NoteSearch("aaa","aa").Count==1 &&
                new NoteSearch("abc","").SubstituteAll("x")==null,"case sensitivity, non-overlapping and empty searches");
            const string organized="### Example\r\n9. First\r\n   - [ ] Child\r\n   - [x] Done\r\n10. Second\r\n   Continued\r\n\r\nEnd";
            int firstPoint=organized.IndexOf("First",StringComparison.Ordinal);
            var down=NoteFormatting.MoveItem(organized,firstPoint,1)!;
            var swapped=Apply(organized,down);
            check(swapped=="### Example\r\n9. Second\r\n   Continued\r\n10. First\r\n   - [ ] Child\r\n   - [x] Done\r\n\r\nEnd" &&
                swapped.IndexOf("First",StringComparison.Ordinal)==down.Start+down.Select,"move numbered list item with nested tasks and retain caret");
            check(Apply(swapped,NoteFormatting.MoveItem(swapped,down.Start+down.Select,-1)!)==organized,"reverse nested move is lossless");
            check(NoteFormatting.MoveItem("- first\n\n- second",2,1)==null && NoteFormatting.MoveItem("~~~\n- a\n- b\n~~~",5,1)==null,
                "list movement stops at blank lines and fenced code");
            check(Apply("- alpha\n- beta",NoteFormatting.MoveItem("- alpha\n- beta",12,-1)!)=="- beta\n- alpha","last list item without final newline");
            string[] outline=["# Title","Intro","## Child","~~~","## Example","~~~","### Empty","## Next","content","# End"];
            var sections=NoteFormatting.Sections(outline);
            check(sections.Count==5 && sections[0].End==9 && sections[1].End==7 && sections[3].End==9 &&
                !sections[2].HasBody && !sections[^1].HasBody,"fold boundaries skip fenced code and empty sections");
            var unfolded=book.Save("fold","# Fold\nbody",false);
            check(book.SaveView("fold",unfolded.Body,"0") && new Notebook(root).Get("fold") is {Folds:"0",Body:"# Fold\nbody"} stored &&
                stored.Modified==unfolded.Modified && book.Search("body",default).Any(x=>x.Id=="fold"),"folds persist without altering content or modification time");
            book.Save("fold","# Changed\nOther text",false);
            check(!book.SaveView("fold",unfolded.Body,"0") && book.Get("fold")!.Folds=="","stale view writes do not fold an unrelated heading");
            var now=DateTimeOffset.UtcNow;
            var timer=Agenda.Parse("remind 10m buy milk",now)!;
            check(timer.Due==now.AddMinutes(10) && timer.Title=="buy milk" && timer.Advance(now.AddHours(2)).Done,"reminder after resume");
            var repeating=new Appointment("abc","Hello, calendar",now,"UTC","Weekly",15);
            var imported=Agenda.Import(Agenda.Export([repeating])).Single();
            check(imported.Title==repeating.Title && imported.Early==15 && imported.Repeat=="Weekly","calendar round trip");
            check(repeating.Advance(now.AddDays(16)).Start==now.AddDays(21),"recurrence skips missed intervals");
            var detailed=repeating with{Title="Review • "+new string('ä',65),Location="Room 1, floor 2",Details="line one\r\nline two \\n literal",Duration=45,Link="https://example.org/meeting"};
            var raw=Agenda.Export([detailed]);
            var round=Agenda.Import(raw).Single();
            check(raw.Split("\r\n").All(l=>System.Text.Encoding.UTF8.GetByteCount(l)<=75) && round.Title==detailed.Title && round.Location==detailed.Location && round.Details==detailed.Details && round.Link==detailed.Link && round.Duration==45,"calendar folding and full detail round trip");
            check(!Agenda.WebAddress("javascript:alert(1)") && !Agenda.WebAddress("https://user@example.org") && !Agenda.WebAddress("https://example.org\r\nX:0"),"calendar link restrictions");
            var jan=new Appointment("monthly","Review",new DateTimeOffset(2026,1,31,9,30,0,TimeSpan.Zero),"UTC","Monthly");
            var events=jan.Instances(jan.Start,jan.Start.AddMonths(6)).ToArray();
            check(events.Select(e=>e.Start.Month).SequenceEqual([1,3,5]) && jan.Advance(jan.Start.AddHours(2)).Start==jan.Start.AddMonths(2),"recurrence ignores nonexistent month days");
            var east=TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
            var transition=new Appointment("weekly","Check",new DateTimeOffset(2026,3,1,9,0,0,TimeSpan.FromHours(-5)),east.Id,"Weekly");
            var next=transition.Advance(transition.Start.AddDays(1));
            check(TimeZoneInfo.ConvertTime(next.Start,east).Hour==9 && next.Start-transition.Start==TimeSpan.FromHours(167),"weekly time follows daylight saving change");
            var focus=Agenda.Parse("focus 25m",now)!.Pause(now.AddMinutes(5));
            check(focus.Due==DateTimeOffset.MaxValue && focus.Resume(now.AddMinutes(8)).Due==now.AddMinutes(28),"paused timer is not due while paused");
            check(Agenda.Parse("focus 0m",now)==null && Agenda.Parse("pomodoro 25m",now)?.Due==now.AddMinutes(25),"timer validation");
        }
        finally { if(Directory.Exists(root)) Directory.Delete(root,true); }
    }
}
