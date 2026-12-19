#nullable enable
using Windows.Media.Capture;
using Windows.Media.MediaProperties;
using Windows.Storage.Streams;

internal static class Microphone
{
    // One explicit push-to-talk session per worker. Never create an audio file.
    internal static async Task<int> Record()
    {
        try
        {
            using var capture=new MediaCapture();
            using var pcm=new InMemoryRandomAccessStream();
            var failed=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            capture.Failed+=(_,_)=>failed.TrySetResult();
            capture.RecordLimitationExceeded+=_=>failed.TrySetResult();
            await capture.InitializeAsync(new MediaCaptureInitializationSettings { StreamingCaptureMode=StreamingCaptureMode.Audio });
            var profile=MediaEncodingProfile.CreateWav(AudioEncodingQuality.Low);
            profile.Audio=AudioEncodingProperties.CreatePcm(16000,1,16);
            await capture.StartRecordToStreamAsync(profile,pcm);
            await Console.Error.WriteLineAsync("listening");
            var stop=Console.In.ReadLineAsync();
            var completed=await Task.WhenAny(stop,failed.Task);
            await capture.StopRecordAsync();
            if(completed!=stop || await stop!="stop")return 12;
            if(pcm.Size<44 || pcm.Size>268435456)return 13;
            pcm.Seek(0);
            using var source=pcm.AsStreamForRead();
            using var destination=Console.OpenStandardOutput();
            await source.CopyToAsync(destination);
            return 0;
        }
        catch(UnauthorizedAccessException){return 11;}
        catch(Exception){return 12;}
    }
}
