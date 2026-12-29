using System.Diagnostics;
using System.Globalization;
using System.Windows.Threading;
using FontFinder.App.Model;
using FontFinder.App.Ui;

namespace FontFinder.App;

/// <summary>Measures the packaged app itself: “FontFinder.exe --bench result.txt”. Used for the test report.</summary>
public sealed class Bench
{
    private readonly AppModel _model; private readonly PaletteWindow _window; private readonly List<string> _lines = []; private readonly string _file; private readonly long _started;

    public Bench(AppModel model, PaletteWindow window, string file, long started)
    {
        (_model, _window, _file, _started) = (model, window, file, started); model.ResultsChanged += First;
    }

    private void Note(string name, double value, string unit) { _lines.Add(string.Create(CultureInfo.InvariantCulture, $"{name}\t{value:0.##}\t{unit}")); File.WriteAllLines(_file, _lines); }
    private bool _seen;
    private async void First()
    {
        if (_seen || _model.Matches.Count == 0) return; _seen = true;
        await Settled(); var process = Process.GetCurrentProcess(); Note("Launch to visible specimens", (DateTime.Now - process.StartTime).TotalMilliseconds, "ms"); Note("Families", _model.Catalog.Families.Length, ""); Note("Faces", _model.Catalog.Faces.Count, "");
        var scan = Stopwatch.StartNew(); await Task.Delay(500); while (_model.Progress.Running) await Task.Delay(100); Note("Start-up check of all sources", scan.Elapsed.TotalMilliseconds, "ms"); await Task.Delay(1500); await Settled();

        var edits = new List<double>(); var text = "";
        foreach (var c in "Peña & Co. — Café ₱250 every morning until eleven, except on the last Sunday") { text += c; var clock = Stopwatch.StartNew(); _window.SetText(text); await Settled(); edits.Add(clock.Elapsed.TotalMilliseconds); await Task.Delay(60); }
        edits.Sort(); Note("Text edit, median", edits[edits.Count / 2], "ms"); Note("Text edit, 95th percentile", edits[(int)(edits.Count * 0.95)], "ms"); Note("Text edit, slowest", edits[^1], "ms");

        var reveals = new List<double>();
        for (var i = 0; i < 12; i++) { _window.HidePalette(); await Task.Delay(250); var clock = Stopwatch.StartNew(); _window.Peek(); await Settled(); reveals.Add(clock.Elapsed.TotalMilliseconds); await Task.Delay(100); }
        reveals.Sort(); Note("Reveal, median", reveals[reveals.Count / 2], "ms"); Note("Reveal, slowest", reveals[^1], "ms");
        _window.SetText("Café ₱250"); await Task.Delay(8000);
        process.Refresh(); var cpu = process.TotalProcessorTime; var idle = Stopwatch.StartNew(); await Task.Delay(60000); process.Refresh(); Note("Idle CPU over 60 s, share of one core", (process.TotalProcessorTime - cpu).TotalMilliseconds / idle.ElapsedMilliseconds * 100, "%");
        Note("Private memory, settled", process.PrivateMemorySize64 / 1048576.0, "MB"); Note("Working set, settled", process.WorkingSet64 / 1048576.0, "MB"); Note("Private working set, settled", PrivateWorkingSet(), "MB"); Note("Peak working set", process.PeakWorkingSet64 / 1048576.0, "MB"); Note("Managed heap", GC.GetTotalMemory(false) / 1048576.0, "MB"); Note("Done", 1, "");
        _window.Quit();
    }

    /// <summary>Resolves once the interface has laid out and every visible specimen has been drawn.</summary>
    private async Task Settled()
    {
        for (var calm = 0; calm < 2;) { await _window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded); if (_model.Renderer.Idle) calm++; else { calm = 0; await _window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle); } }
    }

    /// <summary>The figure Task Manager shows as memory.</summary>
    private static double PrivateWorkingSet()
    {
        var c = new Counters { Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Counters>() };
        return K32GetProcessMemoryInfo(Process.GetCurrentProcess().Handle, ref c, c.Size) ? c.PrivateWorkingSet / 1048576.0 : -1;
    }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Counters { public uint Size, Faults; public nuint PeakWorkingSet, WorkingSet, PeakPaged, Paged, PeakNonPaged, NonPaged, Pagefile, PeakPagefile, Private, PrivateWorkingSet; public ulong SharedCommit; }
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool K32GetProcessMemoryInfo(IntPtr process, ref Counters counters, uint size);
}
