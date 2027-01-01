using System.Threading.Channels;
using FontFinder.Core.Fonts;
using FontFinder.Core.Library;

namespace FontFinder.Core.Index;

public sealed record IndexProgress(string Stage, int Done, int Total, bool Running, bool Paused);

/// <summary>Keeps the index in step with the disk. Only new or changed files are read.</summary>
public sealed class Indexer : IDisposable
{
    private readonly IndexStore _index;
    private readonly LibraryStore _library;
    private readonly string _worker;
    private readonly string[] _workerArguments;
    private readonly Func<HashSet<string>> _installed;
    private readonly SemaphoreSlim _one = new(1, 1);
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly Timer _debounce;
    private readonly ManualResetEventSlim _go = new(true);
    private CancellationTokenSource _cancel = new();
    private volatile bool _again;

    public WalkResult LastWalk { get; private set; } = new();
    public HashSet<string>? Installed { get; private set; }
    public event Action<IndexProgress>? Progress;
    public event Action? Changed;
    /// <summary>Families that appeared since the last pass. Not raised for the first scan.</summary>
    public event Action<IReadOnlyList<string>>? Arrived;
    /// <summary>A ZIP file landed in a watched folder.</summary>
    public event Action<string>? ArchiveArrived;
    /// <summary>A pass that started by itself could not finish.</summary>
    public event Action<Exception>? Failed;

    public Indexer(IndexStore index, LibraryStore library, string workerExecutable, Func<HashSet<string>>? installed = null, params string[] workerArguments)
    {
        (_index, _library, _worker, _workerArguments, _installed) = (index, library, workerExecutable, workerArguments, installed ?? InstalledFonts.Paths);
        _debounce = new Timer(async _ => { try { await ReconcileAsync(); } catch (Exception e) { Failed?.Invoke(e); } });
    }

    public bool Paused { get => !_go.IsSet; set { if (value) _go.Reset(); else _go.Set(); } }
    public void Cancel() { _go.Set(); _cancel.Cancel(); }

    /// <summary>Coalesces bursts of file events into one pass.</summary>
    public void Nudge(int milliseconds = 1500) { try { _debounce.Change(milliseconds, Timeout.Infinite); } catch (ObjectDisposedException) { } }

    public async Task ReconcileAsync(bool retryProblems = false)
    {
        if (!await _one.WaitAsync(0)) { _again = true; return; }
        try
        {
            do
            {
                _again = false;
                if (_cancel.IsCancellationRequested) _cancel = new CancellationTokenSource();
                try { await Task.Run(() => PassAsync(retryProblems, _cancel.Token)); }
                catch (OperationCanceledException) { }
            } while (_again);
        }
        finally
        {
            _one.Release();
            // A request can arrive between the last look at the flag and the release.
            if (_again) Nudge(0);
            Progress?.Invoke(new IndexProgress("", 0, 0, false, false));
        }
    }

    private async Task PassAsync(bool retryProblems, CancellationToken cancel)
    {
        Progress?.Invoke(new IndexProgress("Looking for changes", 0, 0, true, false));
        // Watching starts before looking, so nothing that lands in between is missed.
        var sources = _library.Sources(); Watch(sources);
        try { Installed = _installed(); } catch (Exception e) when (e is SharpGen.Runtime.SharpGenException or DllNotFoundException) { Installed = null; }
        var walk = new WalkResult();
        foreach (var s in sources) FolderWalker.Walk(s.Path, s.Recursive, walk, cancel);
        foreach (var p in Installed ?? [])
            if (FolderWalker.IsFont(p) && !walk.Fonts.ContainsKey(p) && new FileInfo(p) is { Exists: true } f) walk.Fonts[p] = new FoundFile(p, f.Length, f.LastWriteTimeUtc.Ticks);
        LastWalk = walk;

        var known = _index.Files().ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
        var back = walk.Fonts.Values.Where(f => known.TryGetValue(f.Path, out var k) && k.Missing && k.Size == f.Size && k.Stamp == f.Stamp).Select(f => f.Path).ToList();
        if (back.Count > 0) _index.SetMissing(back, false);
        var todo = walk.Fonts.Values.Where(f => !known.TryGetValue(f.Path, out var k) || k.Size != f.Size || k.Stamp != f.Stamp || retryProblems && k.Error is not null).ToList();
        // Changed first, then new files, so the visible library corrects itself quickly.
        Changed?.Invoke();
        if (todo.Count > 0) await ReadAsync(todo, known, cancel);
        var fresh = todo.Where(f => !known.ContainsKey(f.Path)).Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (known.Count > 0 && fresh.Count is > 0 and <= 500)
        {
            var hashes = _index.Files().Where(f => fresh.Contains(f.Path) && f.Error is null).Select(f => f.Hash).ToHashSet();
            var names = _index.Faces().Where(f => hashes.Contains(f.Hash)).Select(f => f.Info.Family).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToList();
            if (names.Count > 0) Arrived?.Invoke(names);
        }

        // Only now, with moved files already found again under their content, is anything treated as gone.
        var gone = known.Values.Where(k => !walk.Fonts.ContainsKey(k.Path)).ToList();
        if (Installed is null) gone.RemoveAll(g => !sources.Any(s => Under(g.Path, s.Path)));
        var offline = gone.Where(g => walk.Offline.Any(o => Under(g.Path, o)) || walk.Unreadable.Any(o => Under(g.Path, o)) || walk.OnlineOnly.Contains(g.Path)).ToList();
        _index.SetMissing(offline.Where(g => !g.Missing).Select(g => g.Path), true);
        _index.Remove(gone.Except(offline).Select(g => g.Path));
        _index.Prune(_library.ReferencedHashes());
        Changed?.Invoke();
        LookAgain(walk);
    }

    private async Task ReadAsync(List<FoundFile> todo, Dictionary<string, IndexedFile> known, CancellationToken cancel)
    {
        var queue = Channel.CreateUnbounded<FoundFile>();
        foreach (var f in todo) queue.Writer.TryWrite(f);
        queue.Writer.Complete();
        var batch = new List<(FileReport, long, long, long)>();
        var done = 0; var announced = Environment.TickCount64;
        void Flush()
        {
            if (batch.Count == 0) return;
            _index.Save(batch);
            batch.Clear();
        }
        async Task Work()
        {
            using var worker = new WorkerClient(_worker, null, _workerArguments);
            await foreach (var f in queue.Reader.ReadAllAsync(cancel))
            {
                _go.Wait(cancel);
                var report = await worker.ExamineAsync(f.Path, cancel);
                lock (batch)
                {
                    // A replaced file under the same path is a different font until the user says otherwise.
                    if (known.TryGetValue(f.Path, out var old) && old.Hash.Length > 0 && old.Hash != report.Hash && report.Error is null && _library.ReferencedHashes().Contains(old.Hash)
                        && !known.Values.Any(k => k.Path != f.Path && k.Hash == old.Hash && !k.Missing))
                        _library.AddReview(old.Hash, report.Hash, f.Path, report.Faces[0].Family);
                    batch.Add((report, f.Size, f.Stamp, DateTime.UtcNow.Ticks));
                    done++;
                    var now = Environment.TickCount64;
                    if (batch.Count >= 64) Flush();
                    if (now - announced > (done < 200 ? 400 : 4000)) { announced = now; Flush(); Changed?.Invoke(); }
                    if (done % 8 == 0 || done == todo.Count) Progress?.Invoke(new IndexProgress("Reading fonts", done, todo.Count, true, Paused));
                }
            }
        }
        try { await Task.WhenAll(Enumerable.Range(0, Math.Clamp(Environment.ProcessorCount / 4, 1, Math.Min(3, todo.Count))).Select(_ => Work())); }
        finally { lock (batch) Flush(); }
    }

    private static bool Under(string path, string source) => path.Equals(source, StringComparison.OrdinalIgnoreCase) || path.StartsWith(source.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    /// <summary>Tests switch this off so the machine's own fonts do not disturb them.</summary>
    public bool WatchSystem { get; init; } = true;

    /// <summary>A busy folder such as Downloads changes all day. Only fonts and folders are worth a look at the disk.</summary>
    private void Seen(string path, WatcherChangeTypes what)
    {
        if (FolderWalker.IsFont(path)) { if (what != WatcherChangeTypes.Deleted) lock (_expected) { _expected.Add(path); _looks = 0; } Nudge(); return; }
        if (what == WatcherChangeTypes.Changed) return;
        if (Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase)) { if (what != WatcherChangeTypes.Deleted) ArchiveArrived?.Invoke(path); return; }
        if (what == WatcherChangeTypes.Deleted ? !Path.HasExtension(path) : Directory.Exists(path)) Nudge();
    }

    private readonly HashSet<string> _expected = new(StringComparer.OrdinalIgnoreCase); private int _looks;

    /// <summary>Windows can take a while to activate a font after its file appears, so a new file that is not listed yet earns a few more looks.</summary>
    private void LookAgain(WalkResult walk)
    {
        lock (_expected)
        {
            _expected.RemoveWhere(p => walk.Fonts.ContainsKey(p) || !File.Exists(p));
            if (_expected.Count == 0 || _looks >= 6) { _expected.Clear(); _looks = 0; return; }
            Nudge(1500 << _looks++);
        }
    }

    private string _watched = "";
    private void Watch(List<Source> sources)
    {
        lock (_watchers)
        {
            // Rebuilding on every pass would leave short gaps with nobody watching.
            var now = string.Join('|', sources.Where(s => Directory.Exists(s.Path)).Select(s => s.Path + s.Recursive)); if (now == _watched && _watchers.Count > 0) return; _watched = now;
            foreach (var w in _watchers) w.Dispose();
            _watchers.Clear();
            // Installers do not always announce a new font, so the two folders Windows installs into are watched as well.
            foreach (var s in sources.Concat(WatchSystem ? [new Source(FontRemover.WindowsFolder, false), new Source(FontRemover.UserFolder, false)] : []).DistinctBy(s => s.Path, StringComparer.OrdinalIgnoreCase).Where(s => Directory.Exists(s.Path)))
            {
                try
                {
                    var w = new FileSystemWatcher(s.Path) { IncludeSubdirectories = s.Recursive, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size, InternalBufferSize = 32768 };
                    w.Created += (_, e) => Seen(e.FullPath, e.ChangeType); w.Changed += (_, e) => Seen(e.FullPath, e.ChangeType); w.Deleted += (_, e) => Seen(e.FullPath, e.ChangeType); w.Renamed += (_, e) => { Seen(e.OldFullPath, WatcherChangeTypes.Deleted); Seen(e.FullPath, e.ChangeType); }; w.Error += (_, _) => { lock (_watchers) _watched = ""; Nudge(5000); };
                    w.EnableRaisingEvents = true;
                    _watchers.Add(w);
                }
                catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { }
            }
        }
    }

    public void Dispose() { Cancel(); lock (_watchers) foreach (var w in _watchers) w.Dispose(); _debounce.Dispose(); }
}
