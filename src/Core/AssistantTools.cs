using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumen.Core;

public enum ToolEffect { Read, CreateNote, Extension, Server }
public enum ToolOrigin { Interactive, Manual, Suggestion, Scheduled }
public enum ToolResult { Complete, Blocked, Declined, Cancelled, Timeout, Failed }
public sealed record ToolEvent(long Utc, string Category, ToolResult Outcome);
public sealed record ToolStep(string Tool, Dictionary<string,string> Arguments)
{
    public void Validate()
    {
        if(!ValidName(Tool) || Arguments is not {Count:<=16} ||
            Arguments.Any(p=>!Manifest.Key(p.Key) || p.Value is null or {Length:>16384} || p.Value.Contains('\0')) ||
            Arguments.Values.Sum(x=>x.Length)>24576) throw new FormatException("Invalid tool step.");
    }
    public static bool ValidName(string? id)=>id is {Length:>0 and <=256} &&
        id.All(c=>char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or ':' or '-' or '/');
}
public sealed record Skill(string Id, string Name, string Instruction, ToolStep[] Steps, bool Enabled=false)
{
    public void Validate()
    {
        if(!Guid.TryParseExact(Id,"N",out _) || !Manifest.Title(Name) ||
            Instruction is null or {Length:>16384} || Instruction.Contains('\0'))
            throw new FormatException("Invalid skill name or instruction.");
        ToolPlan.Validate(Steps);
    }
    [JsonIgnore] public bool CanSchedule=>Steps.All(step=>AssistantTool.Automatic(step.Tool) &&
        step.Arguments.Values.All(v=>!v.Contains("{input}",StringComparison.Ordinal)));
}

public sealed record DailySkill(string SkillId,TimeOnly At)
{
    public DateTimeOffset Next(DateTimeOffset now,TimeZoneInfo zone)
    {
        DateTime current=TimeZoneInfo.ConvertTime(now,zone).Date;
        for(int day=0;day<3;day++)
        {
            var local=DateTime.SpecifyKind(current.AddDays(day)+At.ToTimeSpan(),DateTimeKind.Unspecified);
            while(zone.IsInvalidTime(local))local=local.AddMinutes(1);
            var candidate=new DateTimeOffset(local,zone.GetUtcOffset(local));
            if(candidate>now)return candidate;
        }
        throw new ArgumentException("Could not resolve a local time.");
    }
}

public sealed record AssistantTool(string Id,string Name,string Description,ToolEffect Effect,Argument[] Inputs)
{
    public static readonly AssistantTool[] Local=[
        new("calculate","Calculate","Use the offline calculator.",ToolEffect.Read,[new("expression","Expression",Required:true)]),
        new("agenda","Upcoming events","Read event titles and times for the next 24 hours.",ToolEffect.Read,[]),
        new("find-note","Find a note","Search your library. Only the note you select is attached.",ToolEffect.Read,[new("query","Search notes")]),
        new("find-file","Find files","Look up file names and paths in your local index. No file contents.",ToolEffect.Read,[new("query","File name or filter",Required:true)]),
        new("new-note","Create a note","Save the reviewed text as a new local note.",ToolEffect.CreateNote,[new("text","Note text",Required:true)])];

    public static bool Automatic(string id)=>id is "agenda" or "calculate";
    [JsonIgnore] public string Category=>Effect switch {
        ToolEffect.Extension=>"Extension",ToolEffect.Server=>"Local MCP",ToolEffect.CreateNote=>"New note",
        _=>Id switch{"find-note"=>"Notes","find-file"=>"Files","agenda"=>"Calendar","calculate"=>"Calculator",_=>"Tool"}};

    public static IEnumerable<AssistantTool> Extensions(Library library,bool offline)
    {
        if(offline || library.SafeMode)yield break;
        foreach(var item in library.Installed.Where(x=>x.Enabled && x.Package.Permissions.Contains("tools")))
            foreach(var command in item.Package.Commands.Where(x=>x.Output=="text"))
                yield return new($"addon:{item.Package.Id}/{command.Id}",item.Package.Name+" · "+command.Name,
                    $"Run trusted {command.Runtime} code with the permissions of your Windows account. {command.File}",ToolEffect.Extension,command.Inputs);
    }
}

public sealed record ToolCall(AssistantTool Definition,Dictionary<string,string> Arguments)
{
    public string Preview=>Definition.Description+"\n\n"+string.Join("\n",Definition.Inputs.Select(x=>x.Label+"\n"+Arguments[x.Name]+"\n"));
}
public sealed record ToolPolicy(bool Enabled,string[] Allowed,AssistantTool[] Available)
{
    public AssistantTool Resolve(string id,ToolOrigin origin)
    {
        var item=Available.SingleOrDefault(x=>x.Id==id);
        if(!Enabled || !Allowed.Contains(id,StringComparer.Ordinal) || item==null ||
            origin==ToolOrigin.Suggestion && item.Effect!=ToolEffect.Read ||
            origin==ToolOrigin.Scheduled && (item.Effect!=ToolEffect.Read || !AssistantTool.Automatic(id)))
            throw new UnauthorizedAccessException("This tool isn’t available for this request. Check AI tool permissions.");
        return item;
    }
}

/// <summary>Model output is never an execution channel. Only a separate user gesture may present a proposal.</summary>
public static class ToolPlan
{
    public const int MaxSteps=6;
    public static void Validate(ToolStep[] steps)
    {
        if(steps is not {Length:>=1 and <=MaxSteps} || steps.Any(x=>x==null))
            throw new FormatException("Choose between one and six steps.");
        foreach(var step in steps)step.Validate();
    }

    public static ToolStep[] ParseSuggestion(string json,ToolPolicy policy)
    {
        if(json.Length>32768)throw new FormatException("Tool proposal is too large.");
        string trimmed=json.Trim();
        if(trimmed.StartsWith("```",StringComparison.Ordinal) && trimmed.EndsWith("```",StringComparison.Ordinal))
        {
            int nl=trimmed.IndexOf('\n');
            if(nl>0 && trimmed.Length-3>nl+1) trimmed=trimmed[(nl+1)..^3].Trim();
        }
        using var doc=JsonDocument.Parse(trimmed,new JsonDocumentOptions{MaxDepth=6,AllowDuplicateProperties=false});
        var list=doc.RootElement;
        if(list.ValueKind!=JsonValueKind.Array || list.GetArrayLength() is <1 or >MaxSteps)
            throw new FormatException("Expected a short list of read-only steps.");
        var steps=new List<ToolStep>();
        foreach(var step in list.EnumerateArray())
        {
            if(step.ValueKind!=JsonValueKind.Object || step.EnumerateObject().Count()!=2 ||
                !step.TryGetProperty("tool",out var id) || id.ValueKind!=JsonValueKind.String ||
                !step.TryGetProperty("arguments",out var args) || args.ValueKind!=JsonValueKind.Object ||
                args.EnumerateObject().Any(x=>x.Value.ValueKind!=JsonValueKind.String))
                throw new FormatException("Invalid tool proposal.");
            var tool=policy.Resolve(id.GetString()!,ToolOrigin.Suggestion);
            var fields=args.EnumerateObject().ToDictionary(x=>x.Name,x=>x.Value.GetString()!,StringComparer.Ordinal);
            // Model suggestions have literal string values. They cannot bind private context or prior results.
            var next=new ToolStep(tool.Id,Manifest.Read(tool.Inputs,fields));
            next.Validate();
            steps.Add(next);
        }
        return [..steps];
    }

    public static string SuggestionPrompt(ToolPolicy policy)
    {
        if(!policy.Enabled)throw new InvalidOperationException("AI tools are off.");
        var tools=policy.Available.Where(x=>x.Effect==ToolEffect.Read && policy.Allowed.Contains(x.Id)).ToArray();
        if(tools.Length==0)throw new InvalidOperationException("Enable a read-only tool first.");
        return "Propose up to six read-only steps. Return a JSON array and no prose or code fences. "+
            "Each object has only tool (an exact tool ID) and arguments (an object with string values). No placeholders. "+
            "An empty arguments object is required for tools with no fields. Available tools:\n"+
            string.Join("\n",tools.Select(t=>t.Id+" ("+string.Join(", ",t.Inputs.Select(f=>f.Name))+") "+t.Description));
    }

    public static string Expand(string template,string input,string previous)
    {
        // Replace a template once. Text returned by a tool is never reparsed as a directive.
        var result=new StringBuilder();
        for(int i=0;i<template.Length;)
        {
            if(template.AsSpan(i).StartsWith("{input}")){result.Append(input);i+=7;}
            else if(template.AsSpan(i).StartsWith("{previous}")){result.Append(previous);i+=10;}
            else result.Append(template[i++]);
            if(result.Length>16384)throw new FormatException("The next tool’s input is too large.");
        }
        return result.ToString();
    }

    public static async Task<string> Run(ToolStep[] steps,ToolOrigin origin,string input,Func<ToolPolicy> policy,
        Func<ToolCall,CancellationToken,Task<bool>> review,Func<ToolCall,CancellationToken,Task<string>> execute,
        Action<ToolEvent> record,CancellationToken token,TimeSpan? timeout=null)
    {
        using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(token);
        lifetime.CancelAfter(TimeSpan.FromMinutes(5));
        string category="Tool";
        void Log(ToolResult status)=>record(new(DateTimeOffset.UtcNow.ToUnixTimeSeconds(),category,status));
        var output=new StringBuilder();
        string previous="";
        try
        {
            Validate(steps);
            foreach(var step in steps)
            {
                var target=policy().Resolve(step.Tool,origin);
                if(step.Arguments.Keys.Except(target.Inputs.Select(x=>x.Name)).Any())
                    throw new FormatException("Unrecognized tool argument.");
            }
            foreach(var step in steps)
            {
                lifetime.Token.ThrowIfCancellationRequested();
                var tool=policy().Resolve(step.Tool,origin);
                category=tool.Category;
                var values=step.Arguments.ToDictionary(x=>x.Key,x=>origin is ToolOrigin.Suggestion or ToolOrigin.Manual?x.Value:Expand(x.Value,input,previous));
                var call=new ToolCall(tool,Manifest.Read(tool.Inputs,values));
                if(origin!=ToolOrigin.Scheduled && !await review(call,lifetime.Token).WaitAsync(lifetime.Token))
                {
                    Log(ToolResult.Declined);
                    throw new ToolDeclinedException();
                }
                lifetime.Token.ThrowIfCancellationRequested();
                // Permission or installation can change while an owned review dialog is open.
                var current=policy().Resolve(step.Tool,origin);
                if(current.Name!=tool.Name || current.Description!=tool.Description || current.Effect!=tool.Effect ||
                    !current.Inputs.SequenceEqual(tool.Inputs))throw new UnauthorizedAccessException("The tool changed. Review it again.");
                using var limit=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                limit.CancelAfter(timeout??TimeSpan.FromSeconds(30));
                try
                {
                    previous=await execute(call,limit.Token).WaitAsync(limit.Token);
                    limit.Token.ThrowIfCancellationRequested();
                }
                catch(OperationCanceledException) when(limit.IsCancellationRequested && !lifetime.IsCancellationRequested)
                {throw new TimeoutException("Tool operation timed out.");}
                if(previous.Length>65536 || previous.Length+output.Length>100000)
                    throw new InvalidDataException("Tool results are too large for this request.");
                if(output.Length>0)output.AppendLine().AppendLine();
                output.Append(tool.Name).AppendLine().Append(previous);
                Log(ToolResult.Complete);
            }
            return output.ToString();
        }
        catch(ToolDeclinedException){throw;}
        catch(UnauthorizedAccessException){Log(ToolResult.Blocked);throw;}
        catch(OperationCanceledException)when(lifetime.IsCancellationRequested && !token.IsCancellationRequested)
        {Log(ToolResult.Timeout);throw new TimeoutException("Tool operation timed out.");}
        catch(OperationCanceledException){Log(ToolResult.Cancelled);throw;}
        catch(TimeoutException){Log(ToolResult.Timeout);throw;}
        catch{Log(ToolResult.Failed);throw;}
    }
}
public sealed class ToolDeclinedException():OperationCanceledException("Action declined.");
