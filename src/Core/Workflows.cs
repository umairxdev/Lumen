using System.Text.Json;
using System.Text.RegularExpressions;

namespace Lumen.Core;

public sealed record CommandResult(string Text,ChoiceItem[]? Items=null)
{
    public static CommandResult Read(string mode,string output)
    {
        if(mode=="text")return new(output.TrimEnd('\r','\n'));
        var result=JsonSerializer.Deserialize<CommandResult>(output,Manifest.Json);
        if(result?.Text is null || result.Items is not { Length:<=200 } || result.Items.Any(x=>x==null || !Manifest.Title(x.Title)
            || x.Subtitle==null || x.Value==null || x.Value.Length>65536))throw new InvalidDataException("Invalid list response.");
        return result;
    }
}
public sealed record ChoiceItem(string Title,string Value,string Subtitle="")
{
    public string Display=>Title+(Subtitle!=""?"   ·   "+Subtitle:"");
}
public sealed record Step(string Command,Dictionary<string,string> Arguments,string When="success",bool ContinueOnError=false);
public sealed record Workflow(string Id,string Name,Argument[] Inputs,Step[] Steps,bool Enabled=true)
{
    // These strings are rendered as plain text. Keep user-facing Unicode readable.
    static readonly JsonSerializerOptions Display=new(){Encoder=System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)};
    static readonly Regex Tokens=new(@"\{(previous|input:[A-Za-z][\w-]{0,63})\}",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(200));
    public void Validate()
    {
        if(!Manifest.Key(Id) || !Manifest.Title(Name) || Steps is not {Length:>0 and <=16})throw new FormatException("Use a name and one to sixteen steps.");
        Manifest.Fields(Inputs);
        foreach(var step in Steps)
        {
            if(step==null || step.Command==null || step.Command.Split('/') is not [var group,var command] || !Manifest.Key(group) ||
                !Manifest.Key(command) || step.When is not ("always" or "success" or "failure") || step.Arguments==null || step.Arguments.Count>16 ||
                step.Arguments.Any(x=>!Manifest.Key(x.Key) || x.Value is null or {Length:>16384}))throw new FormatException("Invalid workflow step.");
            foreach(var template in step.Arguments.Values)
                foreach(System.Text.RegularExpressions.Match m in Tokens.Matches(template))
                    if(m.Groups[1].Value.StartsWith("input:") && !Inputs.Any(f=>f.Name==m.Groups[1].Value[6..]))throw new FormatException("Unknown workflow input.");
        }
    }
    static Dictionary<string,string> Expand(Step step,Dictionary<string,string> input,string previous)
    {
        var arguments=new Dictionary<string,string>();
        foreach(var pair in step.Arguments)
        {
            int length=pair.Value.Length;
            string value=Tokens.Replace(pair.Value,m=>
            {
                string token=m.Groups[1].Value;
                var result=token=="previous"?previous:input[token[6..]];
                length+=result.Length-m.Length;
                if(length>16384)throw new FormatException("Step input exceeds 16 Ki characters.");
                return result;
            });
            arguments.Add(pair.Key,value);
        }
        return arguments;
    }
    public string Preview(Library lib,Dictionary<string,string> input,bool offline)=>Plan(lib,input,offline);
    public string Describe(Library lib,bool offline)=>Plan(lib,null,offline);
    string Plan(Library lib,Dictionary<string,string>? input,bool offline)
    {
        Validate();
        var fields=input!=null?Manifest.Read(Inputs,input):Inputs.ToDictionary(x=>x.Name,x=>"["+x.Label+"]");
        var lines=new List<string>();
        foreach(var step in Steps)
        {
            var (addon,command)=lib.Resolve(step.Command,offline);
            var mapped=Expand(step,fields,"[previous output]");
            if(mapped.Keys.Except(command.Inputs.Select(x=>x.Name)).Any())throw new FormatException("Unsupported argument in "+command.Name);
            // Reject known bad values before an earlier step can make any changes.
            // Values depending on live output still get checked just before their step.
            int fixedSize=0;
            foreach(var field in command.Inputs)
            {
                var template=step.Arguments.GetValueOrDefault(field.Name);
                bool dynamic=template!=null && (input==null?Tokens.IsMatch(template):template.Contains("{previous}",StringComparison.Ordinal));
                if(!dynamic)fixedSize+=field.Read(mapped.GetValueOrDefault(field.Name)).Length;
                if(template==null && field.Default!="")mapped[field.Name]=field.Default;
            }
            if(fixedSize>24576)throw new FormatException("Reduce the combined input size in "+command.Name+".");
            var vars=string.Join(", ",mapped.Select(x=>x.Key+" = "+JsonSerializer.Serialize(x.Value,Display)));
            lines.Add($"{lines.Count+1}. {addon.Package.Name} / {command.Name}  ·  {command.Runtime}  ·  {command.Timeout}s\n{(step.When=="always"?"Always":step.When=="success"?"On success":"On failure")}  ·  {(step.ContinueOnError?"Continue":"Stop")} on error\n{vars}");
        }
        return string.Join("\n\n",lines);
    }
    public async Task<CommandResult> Execute(Library lib,Dictionary<string,string> input,bool offline,
        Func<Addon,AddonCommand,Dictionary<string,string>,CancellationToken,Task<CommandResult>> invoke,CancellationToken token,IProgress<string>? progress=null)
    {
        if(!Enabled)throw new InvalidOperationException("Review and enable this workflow first.");
        Preview(lib,input,offline);
        var fields=Manifest.Read(Inputs,input);
        bool success=true;
        CommandResult result=new("");
        using var span=CancellationTokenSource.CreateLinkedTokenSource(token);
        span.CancelAfter(TimeSpan.FromMinutes(10));
        foreach(var step in Steps)
        {
            span.Token.ThrowIfCancellationRequested();
            if(step.When=="success" && !success || step.When=="failure" && success)continue;
            var (addon,command)=lib.Resolve(step.Command,offline);
            progress?.Report(command.Name);
            try
            {
                var args=Manifest.Read(command.Inputs,Expand(step,fields,result.Text));
                result=await invoke(addon,command,args,span.Token).ConfigureAwait(false);
                success=true;
            }
            catch(Exception ex) when(ex is not OperationCanceledException && step.ContinueOnError)
            {
                // A failed step never injects exception details or stderr into a later command.
                success=false;result=new("");
            }
        }
        if(!success)throw new InvalidOperationException("The last executed step failed.");
        return result;
    }
}

public sealed record Library
{
    public Addon[] Installed {get;init;}=[];
    public Workflow[] Workflows {get;init;}=[];
    public bool SafeMode {get;init;}
    public void Validate()
    {
        if(Installed==null || Workflows==null || Installed.Any(x=>x?.Package==null) || Workflows.Any(x=>x==null) ||
            Installed.DistinctBy(x=>x.Package.Id,StringComparer.OrdinalIgnoreCase).Count()!=Installed.Length ||
            Workflows.DistinctBy(x=>x.Id,StringComparer.OrdinalIgnoreCase).Count()!=Workflows.Length)
            throw new InvalidDataException("Invalid command library.");
        foreach(var item in Installed)item.Validate();
        foreach(var chain in Workflows)chain.Validate();
    }
    public (Addon Addon,AddonCommand Command) Resolve(string key,bool offline)
    {
        if(SafeMode)throw new InvalidOperationException("Safe mode is on.");
        if(key.Split('/') is not [var id,var name])throw new FormatException("Expected an extension ID and command ID.");
        var addon=Installed.SingleOrDefault(a=>a.Package.Id==id && a.Enabled)??throw new InvalidOperationException("The extension is missing or disabled.");
        if(offline && addon.Package.Permissions.Contains("network"))throw new InvalidOperationException("This extension declares network access. Strict offline mode is on.");
        var command=addon.Package.Commands.SingleOrDefault(c=>c.Id==name)??throw new InvalidOperationException("Command unavailable.");
        return (addon,command);
    }
    public IEnumerable<Entry> Catalog(bool offline)
    {
        if(SafeMode)yield break;
        foreach(var addon in Installed)
        {
            if(!addon.Enabled || offline && addon.Package.Permissions.Contains("network"))continue;
            foreach(var cmd in addon.Package.Commands)
            {
                string id=addon.Package.Id+"/"+cmd.Id;
                yield return new Entry("addon:"+id,Kind.Command,cmd.Name,id,addon.Package.Name,null,"addon:"+cmd.Icon);
            }
        }
        foreach(var flow in Workflows.Where(w=>w.Enabled))
        {
            if(flow.Steps.All(s=>Installed.Any(a=>a.Enabled && a.Package.Commands.Any(c=>a.Package.Id+"/"+c.Id==s.Command) &&
                (!offline || !a.Package.Permissions.Contains("network")))))
                yield return new("chain:"+flow.Id,Kind.Command,flow.Name,flow.Id,$"Workflow · {flow.Steps.Length} steps");
        }
    }
}
