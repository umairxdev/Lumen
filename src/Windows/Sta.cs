using System.Collections.Concurrent;

namespace Lumen.Windows;

public sealed class Sta : IDisposable
{
    readonly BlockingCollection<Action> jobs = new(128);
    public Sta(string label)
    {
        Thread thread = new(() => { foreach (var job in jobs.GetConsumingEnumerable()) job(); })
            { Name = label, IsBackground = true, Priority = ThreadPriority.BelowNormal };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }
    public Task<T> Run<T>(Func<T> work, CancellationToken token = default)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!jobs.TryAdd(() =>
        {
            try { token.ThrowIfCancellationRequested(); tcs.TrySetResult(work()); }
            catch (OperationCanceledException) { tcs.TrySetCanceled(); }
            catch (Exception e) { tcs.TrySetException(e); }
        })) tcs.TrySetException(new InvalidOperationException("Shell queue busy. Try again."));
        return tcs.Task;
    }
    public void Dispose() => jobs.CompleteAdding();
}
