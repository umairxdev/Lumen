using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Lumen;

// Enabled only with an isolated test profile. No input hook or sampling in normal use.
public partial class Palette
{
    [DllImport("psapi", SetLastError = true)] static extern bool QueryWorkingSet(nint process, [Out] nint[] pages, int bytes);
    bool measuringVisible;
    internal async Task Probe(string[] args)
    {
        int count = int.Parse(args[1]), seconds = int.Parse(args[2]);
        List<string> report = ["workload,n,ms,valid,privateWS,privateBytes,cpu,handles,threads"];
        var timings = new List<string> { "cycle,stage,ms" };
        var path = Path.Combine(app.Root,"probe.csv");
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            for (int i = 0; i < 150 && app.Catalog.Length == 0; i++) await Task.Delay(100);
            Open();
            await Task.Delay(1000);
            Dismiss(false);
            for (int i = 0; i < count; i++)
            {
                var frame = new TaskCompletionSource<double>(TaskCreationOptions.RunContinuationsAsynchronously);
                long start = Stopwatch.GetTimestamp();
                Stage = label => timings.Add(FormattableString.Invariant($"{i},{label},{Stopwatch.GetElapsedTime(start).TotalMilliseconds:F3}"));
                void Render(object? o, EventArgs a)
                {
                    if (IsVisible && Input.IsKeyboardFocused && selected != null && Descendants<ResultLine>(Results).Any(h => h.ActualWidth > 0 && h.DrawnResult == selected && h.DrawnTitle == h.Result?.Title && h.Result?.Item.Id == selected.Item.Id))
                        frame.TrySetResult(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                }
                CompositionTarget.Rendering += Render;
                PostMessage(hwnd, 0x312, app.PrimaryId, 0);
                try
                {
                    var ms = await frame.Task.WaitAsync(TimeSpan.FromMilliseconds(600));
                    report.Add(FormattableString.Invariant($"open,{i},{ms:F3},1,,,,,"));
                }
                catch (TimeoutException) { report.Add($"open,{i},,0,,,,,"); }
                finally { CompositionTarget.Rendering -= Render; }
                if (IsVisible) Dismiss(false);
                await Task.Delay(25);
            }
            if (args.Length >= 4)
            {
                var cases = await File.ReadAllLinesAsync(Path.Combine(app.Root,args[3]));
                Open();
                await Task.Delay(200);
                for (int i=1;i<cases.Length && i <= (args.Length >= 5 ? int.Parse(args[4]) : 1000);i++)
                {
                    var fields = cases[i].Split(',');
                    long draw=0;
                    int draws=0;
                    ResultLine.MeasureDraw=t=>{draw+=Stopwatch.GetTimestamp()-t; draws++;};
                    var frame = new TaskCompletionSource<double>(TaskCreationOptions.RunContinuationsAsynchronously);
                    long start = Stopwatch.GetTimestamp();
                    Stage = label => timings.Add(FormattableString.Invariant($"q{i},{label},{Stopwatch.GetElapsedTime(start).TotalMilliseconds:F3}"));
                    void Render(object? o,EventArgs a)
                    {
                        if (!IsVisible || !Input.IsKeyboardFocused || Input.Text != fields[2] || completeGeneration != generation) return;
                        bool correct = fields[5] == "" ? selected == null && Empty.IsVisible && Empty.ActualWidth > 0 :
                            selected?.Item.Id == fields[5] && Descendants<ResultLine>(Results).Any(h => h.ActualWidth > 0 && h.DrawnResult == selected && h.DrawnTitle == h.Result?.Title && h.Result?.Item.Id == fields[5]);
                        if (correct) frame.TrySetResult(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                        else if ((selected?.Item.Id ?? "") != fields[5])
                        {
                            Stage?.Invoke("mismatch " + (selected?.Item.Id ?? "empty"));
                            frame.TrySetResult(-1);
                        }
                    }
                    CompositionTarget.Rendering += Render;
                    Input.Text = fields[2];
                    Input.CaretIndex = Input.Text.Length;
                    Stage("input");
                    try
                    {
                        var ms = await frame.Task.WaitAsync(TimeSpan.FromSeconds(2));
                        timings.Add(FormattableString.Invariant($"q{i},drawTime,{1000.0*draw/Stopwatch.Frequency:F3}"));
                        timings.Add(FormattableString.Invariant($"q{i},drawCount,{draws}"));
                        report.Add(FormattableString.Invariant($"{fields[1]},{i},{ms:F3},{(ms >= 0 ? 1 : 0)},,,,,"));
                    }
                    catch (TimeoutException) { report.Add($"{fields[1]},{i},,0,,,,,"); }
                    finally { CompositionTarget.Rendering -= Render;ResultLine.MeasureDraw=null; }
                    if (!IsVisible) throw new InvalidOperationException("Focus lost");
                    await Task.Delay(15);
                }
                Dismiss(false);
            }
            Stage = null;
            await File.WriteAllLinesAsync(Path.Combine(app.Root,"stages.csv"),timings);
            await File.WriteAllLinesAsync(path,report);
            if (seconds > 0)
            {
                await Task.Run(() => Idle(report, "hidden", seconds));
                measuringVisible=true;
                Open();
                Topmost=false;
                if(glass!=null)Native.SetWindowPos(glass.Handle,-2,0,0,0,0,0x13);
                await Task.Run(() => Idle(report, "visible", seconds));
                measuringVisible=false;
                if (!IsVisible) report.Add("visible-lost,0,,0,,,,,");
            }
        }
        catch (Exception ex) { report.Add("error,0,,0," + ex.GetType().Name); }
        await File.WriteAllLinesAsync(path,report);
        app.Quit();
    }
    static async Task Idle(List<string> report, string state, int seconds)
    {
        await Task.Delay(5000);
        using var process = Process.GetCurrentProcess();
        var pages = new nint[131072];
        long last = Stopwatch.GetTimestamp();
        var cpu = process.TotalProcessorTime;
        for (int i = 0; i < seconds; i++)
        {
            await Task.Delay(1000);
            process.Refresh();
            double elapsed = Stopwatch.GetElapsedTime(last).TotalMilliseconds;
            var next = process.TotalProcessorTime;
            double percent = 100 * (next - cpu).TotalMilliseconds / elapsed / Environment.ProcessorCount;
            last = Stopwatch.GetTimestamp();
            cpu = next;
            long bytes = 0;
            if (!QueryWorkingSet(process.Handle, pages, pages.Length * IntPtr.Size)) throw new System.ComponentModel.Win32Exception();
            for (int p = 1; p <= pages[0]; p++) if ((pages[p] & 256) == 0) bytes += Environment.SystemPageSize;
            report.Add(FormattableString.Invariant($"{state},{i},{elapsed:F2},1,{bytes},{process.PrivateMemorySize64},{percent:F4},{process.HandleCount},{process.Threads.Count}"));
        }
    }
}
