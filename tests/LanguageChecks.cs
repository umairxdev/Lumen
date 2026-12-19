using System.Diagnostics;
using System.Text;
using Lumen.Core;
using Lumen.Windows;
using Lang=Lumen.Windows.Language;

static class LanguageChecks
{
    public static async Task Run(Action<bool,string> check,bool integration)
    {
        var style=new VoiceStyle("a","Test","• ","","studio=Studio\nnew york=New York\nYork=Town",true);
        check(style.Apply("the studio in new york")=="• The Studio in New York.","dictation corrections run once and add punctuation");
        check(VoiceStyle.Original.Apply("Hello there?")=="Hello there?" && style.Apply("")=="","dictation preserves terminal punctuation and silence");
        check(Lang.MicError(11).Contains("denied") && Lang.MicError(12).Contains("unavailable"),"microphone errors explained without opening the device");
        var temp=Directory.CreateTempSubdirectory("Lumen-language-");
        try
        {
            using var incorrect=new MemoryStream(Encoding.ASCII.GetBytes("lmgghello"));
            try {await ModelStore.Import(temp.FullName,"test","Whisper","test",incorrect,incorrect.Length,new string('0',64),null,default);check(false,"checksum");}
            catch(InvalidDataException){check(!Directory.EnumerateFileSystemEntries(Path.Combine(temp.FullName,"models")).Any(),"failed model checksum leaves no install");}
            try{await ModelStore.Download(temp.FullName,ModelStore.Options[0],true,null,default);check(false,"download");}
            catch(InvalidOperationException){check(true,"offline prevents model download");}
            try{await Lang.Translate(temp.FullName,new(),"Hello","en","fr",default);check(false,"pair");}
            catch(InvalidOperationException){check(true,"no translator fallback for a missing language pair");}
            try{await EnginePackages.Download(temp.FullName,EnginePackages.Whisper,true,null,default);check(false,"runtime download");}
            catch(InvalidOperationException){check(true,"offline prevents runtime download");}
            try{await EnginePackages.Import(temp.FullName,EnginePackages.Llama,new MemoryStream([1,2,3]),null,default);check(false,"invalid archive");}
            catch(InvalidDataException){check(!Directory.Exists(Path.Combine(temp.FullName,"runtimes")),"invalid runtime bytes rejected before extraction");}
            if(!integration)return;
            string root=Path.GetFullPath(".tools/local");
            async Task<LocalModel> Import(string name,int i)
            {
                var source=ModelStore.Options.Where(x=>x.Kind!="GGUF").ElementAt(i);
                await using var file=File.OpenRead(Path.Combine(root,name));
                return await ModelStore.Import(temp.FullName,source.Name,source.Kind,source.License,file,file.Length,source.Sha256,null,default);
            }
            var whisper=await Import("ggml-tiny.en-q5_1.bin",0);
            var pack=await Import("en-es.argosmodel",2);
            check(pack.From=="en" && pack.To=="es" && Directory.EnumerateFiles(pack.Location(temp.FullName),"*.pt",SearchOption.AllDirectories).Count()==0,"only required SentencePiece and translation data installed");
            string engine=Path.Combine(root,"whisper","Release","whisper-cli.exe");
            if(File.Exists(Path.Combine(root,"whisper.zip")))
            {
                await using var zip=File.OpenRead(Path.Combine(root,"whisper.zip"));
                engine=await EnginePackages.Import(temp.FullName,EnginePackages.Whisper,zip,null,default);
                check(EnginePackages.Managed(temp.FullName,engine,EnginePackages.Whisper) && File.Exists(engine),"verified Whisper runtime import");
            }
            var models=new ModelSettings {Installed=[whisper,pack],Whisper=engine,
                Translation=Environment.GetEnvironmentVariable("LUMEN_TEST_TRANSLATOR")??Path.Combine(root,"translation","Scripts","python.exe")};
            var watch=Stopwatch.StartNew();
            var speech=await Lang.Transcribe(temp.FullName,models,whisper,File.ReadAllBytes(Path.Combine(root,"test-speech.wav")),"en",default);
            check(speech.Contains("Windows",StringComparison.OrdinalIgnoreCase) && speech.Contains("speech recognition",StringComparison.OrdinalIgnoreCase),"local Whisper CLI on synthetic speech");
            Console.WriteLine("Local transcription with worker startup "+watch.ElapsedMilliseconds+" ms");
            if(EnginePackages.Managed(temp.FullName,engine,EnginePackages.Whisper))
            {
                EnginePackages.Remove(temp.FullName,engine,EnginePackages.Whisper);
                check(!File.Exists(engine),"managed runtime removal");
            }
            var script=Path.GetFullPath("workers/translate.py");
            watch.Restart();
            var translated=await Lang.Translate(temp.FullName,models,"Good morning, my friend.","en","es",default,script);
            Console.WriteLine("Local translation with worker startup "+watch.ElapsedMilliseconds+" ms");
            check(translated.Output.Contains("amig",StringComparison.OrdinalIgnoreCase),"Argos English to Spanish translation on CPU");
            var detected=await Lang.Translate(temp.FullName,models,"Good morning and welcome to the new library.","auto","es",default,script);
            check(detected.Source=="en" && detected.Output.Contains("biblioteca",StringComparison.OrdinalIgnoreCase),"automatic language detection and offline translation");
            foreach(var m in models.Installed)ModelStore.Remove(temp.FullName,m);
            check(!Directory.EnumerateFileSystemEntries(Path.Combine(temp.FullName,"models")).Any(),"managed model removal");
        }
        finally { temp.Delete(true); }
    }
}
