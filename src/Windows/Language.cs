using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using Lumen.Core;

namespace Lumen.Windows;

public static class Language
{
    public static string MicError(int code)=>code switch
    {
        11=>"Microphone access was denied. Check Windows microphone privacy settings.",
        13=>"This recording exceeds the in-memory audio limit. Record a shorter session.",
        _=>"Microphone unavailable. Check your input device and Windows privacy settings."
    };
    public static async Task<byte[]> Record(Task released,IProgress<string> state,CancellationToken token)
    {
        var info=new ProcessStartInfo(MediaClient.Executable)
        {UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        info.ArgumentList.Add("record");
        token.ThrowIfCancellationRequested();
        using var worker=Process.Start(info)??throw new IOException("Recording worker missing.");
        void Stop(){try{if(!worker.HasExited)worker.Kill();}catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}}
        using var cancel=token.Register(Stop);
        try
        {
            var exit=worker.WaitForExitAsync(token);
            var ready=await worker.StandardError.ReadLineAsync(token).AsTask().WaitAsync(TimeSpan.FromSeconds(20),token).ConfigureAwait(false);
            if(ready!="listening")
            {
                await exit.WaitAsync(TimeSpan.FromSeconds(3),token).ConfigureAwait(false);
                throw new InvalidOperationException(MicError(worker.ExitCode));
            }
            state.Report("Listening… Release to transcribe.");
            await Task.WhenAny(exit,released).WaitAsync(token).ConfigureAwait(false);
            if(!worker.HasExited)
            {
                await worker.StandardInput.WriteLineAsync("stop").ConfigureAwait(false);
                worker.StandardInput.Close();
            }
            state.Report("Finishing recording…");
            using var buffer=new MemoryStream();
            var drain=worker.StandardOutput.BaseStream.CopyToAsync(buffer,token);
            await Task.WhenAll(drain,exit).WaitAsync(TimeSpan.FromSeconds(30),token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if(worker.ExitCode!=0)throw new InvalidOperationException(MicError(worker.ExitCode));
            if(buffer.Length<3200)throw new InvalidOperationException("Hold to speak a little longer.");
            var audio=buffer.ToArray();
            Array.Clear(buffer.GetBuffer());
            return audio;
        }
        finally{Stop();}
    }
    public static async Task<string> Transcribe(string root,ModelSettings settings,LocalModel model,byte[] wave,string language,CancellationToken token)
    {
        if(model.Kind!="Whisper" || !settings.Installed.Contains(model) || !LocalModel.Language(language))throw new InvalidDataException("Choose an installed speech model and language.");
        if(wave.Length<44 || !wave.AsSpan(0,4).SequenceEqual("RIFF"u8) || !wave.AsSpan(8,4).SequenceEqual("WAVE"u8))
            throw new InvalidDataException("Choose a 16 kHz mono PCM WAV.");
        var executable=settings.Whisper;
        var info=LocalProcess.StartInfo(executable,Path.GetDirectoryName(executable)??"");
        foreach(string arg in new[]{"-m",model.PathTo(root),"-ng","-nt","-np","-l",language,"-otxt","-of","-","-f","-"})
            info.ArgumentList.Add(arg);
        var text=await LocalProcess.Run(info,"",TimeSpan.FromHours(2),token,4*1024*1024,binary:wave).ConfigureAwait(false);
        if(string.IsNullOrWhiteSpace(text))throw new InvalidOperationException("No speech recognized. Check your language and whisper.cpp version.");
        return text.Trim();
    }
    public static async Task<(string Source,string Output)> Translate(string root,ModelSettings settings,string text,string from,string to,CancellationToken token,string? script=null)
    {
        if(string.IsNullOrWhiteSpace(text))throw new FormatException("Enter text to translate.");
        if(from==to || !settings.Installed.Any(m=>m.Kind=="Translation" && (m.From==from || from=="auto") && m.To==to))
            throw new InvalidOperationException("This language pair is not installed.");
        var exe=settings.Translation;
        var info=LocalProcess.StartInfo(exe,Path.GetDirectoryName(exe)??"");
        foreach(string arg in new[]{"-I","-B","-X","utf8",script??Path.Combine(AppContext.BaseDirectory,"workers","translate.py")})info.ArgumentList.Add(arg);
        var models=settings.Installed.Where(m=>m.Kind=="Translation").Select(m=>new {from=m.From,to=m.To,dir=m.Location(root)});
        string input=JsonSerializer.Serialize(new{text,source=from,target=to,models});
        var json=await LocalProcess.Run(info,input,TimeSpan.FromMinutes(5),token,4*1024*1024).ConfigureAwait(false);
        using var doc=JsonDocument.Parse(json);
        if(doc.RootElement.TryGetProperty("error",out var problem))throw new InvalidOperationException(problem.GetString());
        return (doc.RootElement.GetProperty("source").GetString()!,doc.RootElement.GetProperty("text").GetString()!);
    }
}
