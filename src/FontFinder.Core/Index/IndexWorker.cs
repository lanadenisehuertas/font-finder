using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FontFinder.Core.Classify;
using FontFinder.Core.Fonts;
using FontFinder.Core.Type;

namespace FontFinder.Core.Index;

/// <summary>The body of the worker process: one JSON path per line in, one JSON report per line out.</summary>
public static class IndexWorker
{
    private const long MaxFileBytes = 200L << 20;

    public static void Run(Stream input, Stream output)
    {
        using var reader = new StreamReader(input, new UTF8Encoding(false));
        using var writer = new StreamWriter(output, new UTF8Encoding(false)) { AutoFlush = true };
        using var engine = new TypeEngine();
        var n = 0;
        while (reader.ReadLine() is { } line)
        {
            var path = JsonSerializer.Deserialize(line, FontJson.Default.String)!;
            writer.WriteLine(JsonSerializer.Serialize(Examine(path, engine), FontJson.Default.FileReport));
            if (++n % 50 == 0) engine.ReleaseFonts();
        }
    }

    public static FileReport Examine(string path, TypeEngine engine)
    {
        try
        {
            byte[] data;
            using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1))
            {
                if (s.Length > MaxFileBytes) return Fail($"The file is larger than {MaxFileBytes >> 20} MB.");
                data = new byte[s.Length];
                s.ReadExactly(data);
            }
            var hash = Convert.ToHexString(SHA256.HashData(data));
            List<FaceInfo> faces;
            try { faces = SfntReader.Read(data); }
            catch (SfntReader.BadFontException e) { return Fail(e.Message, hash); }
            foreach (var f in faces)
            {
                // A trial drawing. If this face can crash the text engine, it crashes here and not in the palette.
                try { engine.Render(new FaceRef(path, f.Index), new TypeSpec { Text = f.SampleGlyphs.Length > 0 ? f.SampleGlyphs : "Ag1", SizePx = 24 }); }
                catch (FontLoadException) { return Fail("Windows cannot draw this font.", hash); }
            }
            return new FileReport { Path = path, Hash = hash, Faces = faces.Select(Classifier.Apply).ToArray(), Ranges = faces.Select(f => f.Ranges).ToArray() };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Fail(e is UnauthorizedAccessException ? "Windows denied access to this file." : "The file could not be read: " + e.Message); }

        FileReport Fail(string why, string hash = "") => new() { Path = path, Hash = hash, Error = why };
    }
}

/// <summary>Runs one worker process with a memory cap and a time limit per file, and replaces it when it fails.</summary>
public sealed class WorkerClient(string executable, TimeSpan? limit = null, params string[] arguments) : IDisposable
{
    private readonly TimeSpan _limit = limit ?? TimeSpan.FromSeconds(20);
    private Process? _process;
    private IntPtr _job;

    public async Task<FileReport> ExamineAsync(string path, CancellationToken cancel)
    {
        for (var attempt = 0; ; attempt++)
        {
            // A new worker has to start before it can read. On a busy computer that is slow, and it is not the font's fault.
            var starting = _process is null; var p = _process ??= Start();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(starting ? _limit + TimeSpan.FromSeconds(30) : _limit);
            try
            {
                await p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(path, FontJson.Default.String).AsMemory(), timeout.Token);
                await p.StandardInput.FlushAsync(timeout.Token);
                if (await p.StandardOutput.ReadLineAsync(timeout.Token) is { } line)
                    return JsonSerializer.Deserialize(line, FontJson.Default.FileReport)!;
            }
            catch (OperationCanceledException)
            {
                Stop();
                cancel.ThrowIfCancellationRequested();
                return new FileReport { Path = path, Error = $"Reading this font took longer than {_limit.TotalSeconds:0} seconds, so it was skipped." };
            }
            catch (Exception e) when (e is IOException or JsonException) { }
            Stop();
            cancel.ThrowIfCancellationRequested();
            if (attempt == 1) return new FileReport { Path = path, Error = "This font crashed the font reader, so it was skipped." };
        }
    }

    private Process Start()
    {
        var p = Process.Start(new ProcessStartInfo(executable, arguments)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = new UTF8Encoding(false),
        }) ?? throw new InvalidOperationException("The font reader did not start.");
        try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        _job = Job.Create(1L << 30);
        Job.AssignProcessToJobObject(_job, p.Handle);
        return p;
    }

    private void Stop()
    {
        if (_job != IntPtr.Zero) { Job.CloseHandle(_job); _job = IntPtr.Zero; } // The job kills its process on close.
        _process?.Dispose();
        _process = null;
    }

    public void Dispose() => Stop();

    private static class Job
    {
        [StructLayout(LayoutKind.Sequential)] private struct Basic { public long PerProcessTime, PerJobTime; public uint Flags; public nuint MinWs, MaxWs; public uint Active; public nuint Affinity; public uint Priority, Scheduling; }
        [StructLayout(LayoutKind.Sequential)] private struct Extended { public Basic Basic; public ulong R1, R2, R3, R4, R5, R6; public nuint ProcessMemory, JobMemory, PeakProcess, PeakJob; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateJobObject(IntPtr attributes, string? name);
        [DllImport("kernel32.dll")] private static extern bool SetInformationJobObject(IntPtr job, int kind, ref Extended info, int size);
        [DllImport("kernel32.dll")] public static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);
        public static IntPtr Create(long memory)
        {
            var job = CreateJobObject(IntPtr.Zero, null);
            var info = new Extended { ProcessMemory = (nuint)memory };
            info.Basic.Flags = 0x2000 | 0x100 | 0x400; // Kill on close, process memory cap, no crash dialog.
            SetInformationJobObject(job, 9, ref info, Marshal.SizeOf<Extended>());
            return job;
        }
    }
}
