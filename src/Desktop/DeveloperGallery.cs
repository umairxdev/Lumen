namespace Lumen;
public partial class Palette
{
    async Task DeveloperGallery()
    {
        if(app.Root==Brand.Home || !Path.GetFileName(app.Root).StartsWith("gallery",StringComparison.OrdinalIgnoreCase))return;
        var results=new List<string>();
        void Check(bool condition,string label)
        {
            if(!condition)throw new InvalidOperationException(label);
            results.Add("PASS "+label);
        }
        var dialog=new DeveloperWindow("Format JSON",0){Owner=this};
        async Task WaitResult()
        {
            for(int i=0;i<200 && !dialog.Ready;i++)await Task.Delay(20);
            if(!dialog.Ready)throw new TimeoutException("Developer preview");
        }
        dialog.Show();
        try
        {
            Check(dialog.InputText=="" && dialog.OutputText=="","no automatic clipboard or selection read");
            dialog.UseExample();
            await WaitResult();
            Check(dialog.OutputText==Developer.ConvertText("Format JSON",Developer.Example("Format JSON")),"live JSON formatting");
            await DrawSurface(dialog,"Developer-JSON",app.Root);
            dialog.Reverse();
            await WaitResult();
            Check(dialog.CurrentTool=="Minify JSON" && dialog.OutputText==Developer.Example("Format JSON"),"reverse conversion");
            dialog.InputText="{";
            Check(dialog.OutputText=="","stale result unavailable immediately");
            await WaitResult();
            Check(dialog.Issue.StartsWith("Line 1, byte") && dialog.OutputText=="","parse error with location");
            dialog.InputText="{\r\n  \"名💡\": ?\r\n}";await WaitResult();dialog.GoToError();
            Check(dialog.SelectedError=="?","diagnostic selects correct character after multi-byte Unicode");
            await DrawSurface(dialog,"Developer-Error",app.Root);
            dialog.CurrentTool="Base64 encode";
            for(int i=0;i<60;i++)dialog.InputText="draft "+i;
            dialog.InputText="東京 and لاہور";
            await WaitResult();
            dialog.Reverse();await WaitResult();
            Check(dialog.OutputText=="東京 and لاہور" && dialog.Issue=="","rapid input resolves to newest text");
            dialog.InputText="AA==";await WaitResult();
            Check(dialog.OutputText=="" && dialog.Issue.Contains("null character"),"null character cannot be silently truncated");
            dialog.CurrentTool="Base64 encode";
            dialog.InputText=new string('x',83_000);await WaitResult();
            Check(dialog.OutputText.Length>65_536 && dialog.OutputText==Developer.ConvertText("Base64 encode",dialog.InputText),"full output retained behind preview limit");
            dialog.CurrentTool="New UUID";await WaitResult();
            Check(Guid.TryParse(dialog.OutputText,out _),"UUID tool ignores previous input");
            dialog.Width=600;dialog.Height=438;
            dialog.CurrentTool="Convert Color";dialog.UseExample();await WaitResult();
            Check(dialog.OutputText.StartsWith("#8AB4FF"),"color conversion after resize");
            await DrawSurface(dialog,"Developer-Color",app.Root);
            dialog.InputText="bad color";
        }
        finally {dialog.Close();}
        await Task.Delay(180);
        Check(dialog.OutputText=="" && dialog.Issue=="" && dialog.Ready,"closing cancels a pending edit");
        await File.WriteAllLinesAsync(Path.Combine(app.Root,"developer-checks.txt"),results);
    }
}
