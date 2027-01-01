using System.Text.Json;
using System.Windows.Threading;
using FontFinder.App.Render;
using FontFinder.Core.Fonts;
using FontFinder.Core.Index;
using FontFinder.Core.Library;
using FontFinder.Core.Search;
using FontFinder.Core.Type;

namespace FontFinder.App.Model;

public sealed record Notice(string Text, string? Action = null, Action? Run = null);

/// <summary>The palette's state. Lives on the UI thread; slow work runs elsewhere and only its latest result is applied.</summary>
public sealed class AppModel : IDisposable
{
    public const string Placeholder = "Type your line";
    private readonly Dispatcher _ui;
    private readonly DispatcherTimer _saveSample;
    private CancellationTokenSource _search = new();
    private bool _loading, _loadAgain, _visible = true, _stale;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(FaceId, string), bool> _shapeChecks = [];

    public string Folder { get; }
    public TypeEngine Engine { get; } = new();
    public Renderer Renderer { get; }
    public IndexStore Index { get; }
    public LibraryStore Library { get; }
    public Indexer Indexer { get; }

    public Catalog Catalog { get; private set; } = Catalog.Empty;
    public bool Loaded { get; private set; }
    public Sample Sample { get; private set; }
    public string Search { get; private set; } = "";
    public HashSet<Filter> Filters { get; } = [];
    public List<Match> Matches { get; private set; } = [];
    /// <summary>Families that can draw the sample, given the other filters. Null until known.</summary>
    public int? SupportCount { get; private set; }
    /// <summary>Set while complex text is still being shaped against each candidate.</summary>
    public bool CheckingSupport { get; private set; }
    public List<Pick> Shortlist { get; } = [];
    public IndexProgress Progress { get; private set; } = new("", 0, 0, false, false);
    public FilterContext Context { get; private set; } = new();

    public event Action? SampleChanged, ResultsChanged, ShortlistChanged, ProgressChanged, CatalogChanged, LookChanged;
    public event Action<Notice>? Noticed;

    public AppModel(string folder, Dispatcher ui)
    {
        (Folder, _ui) = (folder, ui);
        Directory.CreateDirectory(folder);
        Library = new LibraryStore(Path.Combine(folder, "library.db"));
        Index = new IndexStore(Path.Combine(folder, "index.db"));
        Renderer = new Renderer(Engine, ui);
        Indexer = new Indexer(Index, Library, Environment.ProcessPath!, null, Program.ReadFonts);
        Sample = Read<Sample>("sample") ?? new Sample();
        _saveSample = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(1) };
        _saveSample.Tick += (_, _) => { _saveSample.Stop(); Library.Set("sample", JsonSerializer.Serialize(Sample)); };
        Indexer.Progress += p => ui.BeginInvoke(DispatcherPriority.Background, () => { Progress = p; ProgressChanged?.Invoke(); });
        Indexer.Changed += () => ui.BeginInvoke(DispatcherPriority.Background, Reload);
        Library.Changed += () => ui.BeginInvoke(Reload);
        Indexer.Arrived += names => ui.BeginInvoke(DispatcherPriority.Background, () => Say(names.Count == 1 ? $"New font: {names[0]}" : $"{names.Count:N0} new families: {string.Join(", ", names.Take(3))}{(names.Count > 3 ? " and more" : "")}", "Show", () => { Search = ""; SetFilters([new Filter(Group.Collection, "Recently added")]); }));
        Indexer.Failed += e => ui.BeginInvoke(DispatcherPriority.Background, () => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e)); // Handled with every other unexpected error, in Program.
        Indexer.ArchiveArrived += zip => ui.BeginInvoke(DispatcherPriority.Background, () => Archive(zip));
        // Downloads is where new fonts turn up. It is added once, listed under Fonts and folders, and stays away if removed there.
        if (Library.Get("downloads") is null) { Library.Set("downloads", "added"); if (Shell.Native.Downloads() is { } d && Directory.Exists(d)) Library.AddSource(d, true); }
    }

    public T? Read<T>(string key) where T : class { try { return Library.Get(key) is { } s ? JsonSerializer.Deserialize<T>(s) : null; } catch (JsonException) { return null; } }
    /// <summary>A message that arrives while the palette is hidden waits until it is seen.</summary>
    public void Say(string text, string? action = null, Action? run = null) { var n = new Notice(text, action, run); if (_visible) Noticed?.Invoke(n); else _held = n; }
    private Notice? _held; private readonly HashSet<string> _offered = new(StringComparer.OrdinalIgnoreCase);

    private async void Archive(string zip)
    {
        if (!_offered.Add(zip)) return;
        // A download may still be arriving, so give it a little time before deciding it holds no fonts.
        var count = 0; for (var i = 0; i < 5 && count == 0; i++) { await Task.Delay(1000 * (i + 1)); count = await Task.Run(() => FontArchive.Count(zip)); }
        if (count == 0) { _offered.Remove(zip); return; }
        Say($"{Path.GetFileName(zip)} holds {(count == 1 ? "1 font" : $"{count} fonts")}", "Extract", async () =>
        {
            try { var folder = await Task.Run(() => FontArchive.Extract(zip)); Say($"Extracted to {Path.GetFileName(folder)}. The ZIP was kept.", "Show folder", () => Shell.Native.Reveal(folder)); Indexer.Nudge(200); }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { Say($"Could not extract it: {e.Message}"); _offered.Remove(zip); }
        });
    }
    public void SayUndo() { if (Library.UndoLabel is { } l) Say(l, "Undo", Library.Undo); }

    // Sample
    public string ShownText => Sample.Text.Length == 0 || string.IsNullOrWhiteSpace(Sample.Text) ? Placeholder : Sample.Text;
    public bool IsPlaceholder => string.IsNullOrWhiteSpace(Sample.Text);

    public void SetSample(Func<Sample, Sample> change)
    {
        var old = Sample; Sample = change(old);
        if (Sample == old) return;
        SampleChanged?.Invoke();
        if (old.NearestWeight != Sample.NearestWeight) Refresh();
        if (old.Text != Sample.Text || old.Case != Sample.Case) { _shapeChecks.Clear(); Refresh(150); }
        if (old with { Text = "" } != Sample with { Text = "" }) { _saveSample.Stop(); _saveSample.Start(); }
    }

    public void NotifyLook() { Renderer.Clear(); LookChanged?.Invoke(); SampleChanged?.Invoke(); }

    /// <summary>The shared sample as it applies to one pick.</summary>
    public TypeSpec Spec(Pick p, uint ink, string? text = null)
    {
        var s = Sample; var o = p.Own; var size = o.SizePx ?? s.SizePx; var width = o.Width ?? s.Width;
        return new TypeSpec
        {
            Text = (text ?? o.Text ?? ShownText).ReplaceLineEndings("\n"), SizePx = size, Tracking = o.Tracking ?? s.Tracking, LineHeight = o.LineHeight ?? s.LineHeight, Align = o.Align ?? s.Align, Case = o.Case ?? s.Case,
            Width = o.Wrap ?? s.Wrap ? width : 0, Target = s.ShowWidth ? width : 0, Features = p.Features, AllowFallback = s.Fallback, Foreground = o.Foreground ?? s.Foreground ?? ink,
        };
    }

    /// <summary>The exact face and axis position, with optical size following the type size where that is on.</summary>
    public FaceRef? Ref(Pick p)
    {
        if (!Catalog.Faces.TryGetValue(p.Face, out var face) || face.Status == FontStatus.Unavailable) return null;
        return face.Ref(ExactAxes(p, face));
    }

    public IReadOnlyDictionary<string, double>? ExactAxes(Pick p, CatalogFace face)
    {
        if (!p.AutoOptical || face.Info.Axes.FirstOrDefault(a => a.Tag == "opsz") is not { } opsz) return p.Axes;
        return new Dictionary<string, double>(p.Axes ?? FilterEngine.DefaultAxes(face)!) { ["opsz"] = Math.Clamp((p.Own.SizePx ?? Sample.SizePx) * 0.75, opsz.Min, opsz.Max) };
    }

    /// <summary>What a row draws for this face: the user's text, or the font's own characters when it has no letters at all.</summary>
    public (string Text, bool Own) TextFor(CatalogFace f)
    {
        var glyphs = f.Info.SampleGlyphs;
        if (glyphs.Length > 0 && (f.Info.SymbolOnly && ShownText.Any(char.IsLetter) || IsPlaceholder && !f.Info.Scripts.Contains("Latin"))) return (glyphs, true);
        return (ShownText, false);
    }

    private (string Text, Excerpt Excerpt)? _excerpt;
    public Excerpt ListExcerpt { get { if (_excerpt is not { } e || !ReferenceEquals(e.Text, ShownText)) _excerpt = (ShownText, Excerpt.Of(ShownText)); return _excerpt!.Value.Excerpt; } }

    // Shortlist: survives searches, filters and rescans because it holds identities, not rows.
    public bool IsShortlisted(Pick p) => Shortlist.Any(x => x.StyleKey == p.StyleKey);
    public void ToggleShortlist(Pick p) { if (Shortlist.RemoveAll(x => x.StyleKey == p.StyleKey) == 0) Add(p); else ShortlistChanged?.Invoke(); }
    public void Add(params Pick[] picks) { foreach (var p in picks) if (Shortlist.All(x => x.Key != p.Key)) { Shortlist.Add(p); Library.Tried(p.Face); } ShortlistChanged?.Invoke(); }
    public void Remove(Pick p) { Shortlist.RemoveAll(x => x.Key == p.Key); ShortlistChanged?.Invoke(); }
    public void Replace(Pick old, Pick now) { var i = Shortlist.FindIndex(x => x.Key == old.Key); if (i >= 0) { Shortlist[i] = now; ShortlistChanged?.Invoke(); } }
    public void ClearShortlist()
    {
        var old = Shortlist.ToArray(); Shortlist.Clear(); ShortlistChanged?.Invoke();
        Say("Shortlist cleared", "Undo", () => Add(old));
    }

    // Search and filters
    public void SetSearch(string s) { if (s == Search) return; Search = s; Refresh(60); }
    public void Toggle(Filter f) { if (!Filters.Remove(f)) Filters.Add(f); Refresh(); }
    public void SetFilters(IEnumerable<Filter> f) { Filters.Clear(); Filters.UnionWith(f); Refresh(); }
    public void ResetFilters() { Filters.Clear(); Search = ""; Refresh(); }
    public static readonly Filter SupportsText = new(Group.Text, "Supports my text");

    public void SetVisible(bool visible)
    {
        _visible = visible;
        if (visible && _held is { } n) { _held = null; Noticed?.Invoke(n); }
        if (visible && _stale) { _stale = false; Reload(); }
    }

    public async void Reload()
    {
        if (!_visible && Loaded) { _stale = true; return; }
        if (_loading) { _loadAgain = true; return; }
        _loading = true;
        try
        {
            do
            {
                _loadAgain = false;
                var installed = Indexer.Installed ?? (IReadOnlySet<string>?)_guess;
                Catalog = await Task.Run(() => Catalog.Build(Index, Library, installed));
                Bench.Reached("Catalog"); Loaded = true;
                CatalogChanged?.Invoke();
                Refresh();
            } while (_loadAgain);
        }
        finally { _loading = false; }
    }

    // Until Windows has been asked, last session's answer is a better guess than "Unknown".
    private HashSet<string>? _guess;
    /// <summary>Reads the cached library while the window is still being built. The result is applied once the message loop runs.</summary>
    public void Preload()
    {
        _guess = Read<HashSet<string>>("installed") is { } g ? new HashSet<string>(g, StringComparer.OrdinalIgnoreCase) : null;
        Reload();
    }
    public void Start()
    {
        // Reading the disk waits until the cached library is on screen.
        _ui.BeginInvoke(DispatcherPriority.ApplicationIdle, async () => { await Indexer.ReconcileAsync(); if (Indexer.Installed is { } i) Library.Set("installed", JsonSerializer.Serialize(i));
            // Loading leaves a lot of short-lived memory behind. The palette sits in the background all day, so it is handed back once.
            await Task.Delay(3000); await Task.Run(() => { GC.Collect(2, GCCollectionMode.Aggressive, true, true); GC.WaitForPendingFinalizers(); }); });
    }

    public async void Refresh(int delay = 0)
    {
        _search.Cancel();
        var cancel = _search = new CancellationTokenSource(); var token = cancel.Token;
        var catalog = Catalog; var search = Search; var filters = Filters.ToArray(); var nearest = Sample.NearestWeight; var text = IsPlaceholder ? "" : Spec(Dummy, 0).ShapedText;
        try
        {
            if (delay > 0) await Task.Delay(delay, token);
            var (context, matches, support, candidates) = await Task.Run(() =>
            {
                var need = new Coverage.Need(text);
                var supporting = need.IsEmpty ? null : Index.Covering(need).Select(x => new FaceId(x.Item1, x.Item2)).ToHashSet();
                var pending = new List<CatalogFace>();
                if (supporting is not null && need.NeedsShaping)
                    foreach (var id in supporting.ToArray())
                        if (_shapeChecks.TryGetValue((id, text), out var ok)) { if (!ok) supporting.Remove(id); }
                        else if (catalog.Faces.TryGetValue(id, out var f) && f.Status != FontStatus.Unavailable) pending.Add(f);
                token.ThrowIfCancellationRequested();
                var c = new FilterContext
                {
                    Tried = Library.RecentlyTried(), Supporting = supporting, RecentSince = DateTime.UtcNow.AddDays(-14).Ticks,
                    ProjectFaces = Library.Choices().Join(Library.Projects(), x => x.Project, p => p.Id, (x, p) => (p.Name, x.Face)).ToLookup(x => x.Name, x => x.Face),
                };
                var m = FilterEngine.Run(catalog, search, filters, c);
                if (nearest) m.AddRange(FilterEngine.RunNearest(catalog, search, filters, c, m));
                token.ThrowIfCancellationRequested();
                var n = supporting is null ? (int?)null : filters.Contains(SupportsText) ? m.Count : FilterEngine.Run(catalog, search, [.. filters, SupportsText], c).Count;
                return (c, m, n, pending);
            }, token);
            if (token.IsCancellationRequested) return;
            (Context, Matches, SupportCount, CheckingSupport) = (context, matches, support, candidates.Count > 0);
            Bench.Reached("Results"); ResultsChanged?.Invoke();
            if (candidates.Count > 0) await Shape(candidates, text, token);
        }
        catch (OperationCanceledException) { }
    }

    private static readonly Pick Dummy = new() { Face = new FaceId("", 0), Family = "", Style = "" };

    /// <summary>A character map cannot prove that a complex sequence forms correctly, so each candidate is shaped for real.</summary>
    private async Task Shape(List<CatalogFace> candidates, string text, CancellationToken token)
    {
        var results = new System.Collections.Concurrent.ConcurrentDictionary<FaceId, bool>(); var probe = Excerpt.Of(text);
        var sample = probe.Shortened ? probe.Shown + "\n" + probe.Rest : text;
        await Task.Run(() => Parallel.ForEach(candidates, new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = token }, f =>
        {
            try { results[f.Id] = Engine.Measure(f.Ref(), new TypeSpec { Text = sample }).Supported; } catch (Exception e) when (e is FontLoadException or SharpGen.Runtime.SharpGenException) { results[f.Id] = false; }
        }), token);
        foreach (var (id, ok) in results) _shapeChecks[(id, text)] = ok;
        if (!token.IsCancellationRequested) Refresh();
    }

    /// <summary>The filters on offer, with how many families each would leave.</summary>
    public Task<Dictionary<Filter, int>> CountAsync(IReadOnlyList<Filter> offered, CancellationToken cancel)
    {
        var (catalog, search, filters, context) = (Catalog, Search, Filters.ToArray(), Context);
        return Task.Run(() => FilterEngine.Count(catalog, search, filters, offered, context, cancel), cancel);
    }

    // Sources
    public void AddSources(IEnumerable<string> paths)
    {
        var added = new List<string>(); string? zip = null; var refused = 0;
        foreach (var p in paths)
        {
            if (Directory.Exists(p) || FolderWalker.IsFont(p)) { Library.AddSource(Path.GetFullPath(p), true); added.Add(p); }
            else if (Path.GetExtension(p).ToLowerInvariant() is ".zip" or ".rar" or ".7z") zip = p;
            else refused++;
        }
        if (added.Count > 0) _ = Indexer.ReconcileAsync();
        if (zip is not null) Say($"{Path.GetFileName(zip)} is an archive. Extract it first, then add the folder.", "Show archive", () => Shell.Native.Reveal(zip));
        else if (added.Count > 0) Say(added.Count == 1 ? $"Added {Path.GetFileName(added[0].TrimEnd('\\'))}. The files stay where they are." : $"Added {added.Count} folders and files. They stay where they are.");
        else if (refused > 0) Say("Font Finder reads TTF, OTF, TTC and OTC files, and folders that hold them.");
    }

    public void Dispose()
    {
        _search.Cancel();
        if (_saveSample.IsEnabled) Library.Set("sample", JsonSerializer.Serialize(Sample));
        Indexer.Dispose(); Renderer.Dispose(); Index.Dispose(); Library.Dispose();
    }
}
