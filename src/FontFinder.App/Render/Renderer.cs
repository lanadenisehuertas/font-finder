using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FontFinder.App.Model;
using FontFinder.Core.Type;

namespace FontFinder.App.Render;

/// <summary>Everything needed to draw one specimen away from the UI thread.</summary>
public sealed record RenderRequest(FaceRef Face, TypeSpec Spec)
{
    /// <summary>Box in logical pixels before zoom. Height 0 fits the text.</summary>
    public double BoxWidth { get; init; }
    public double BoxHeight { get; init; }
    public double? Baseline { get; init; }
    public double Pad { get; init; }
    public double Scale { get; init; } = 1;
    /// <summary>Target width; ink past it is drawn in <see cref="Warning"/>. 0 turns the check off.</summary>
    public double Limit { get; init; }
    public uint Warning { get; init; }
    public bool Fit { get; init; }
    /// <summary>Characters outside the excerpt that still need checking.</summary>
    public string Rest { get; init; } = "";
    public ushort? Glyph { get; init; }
    private string? _key;
    public string Key => _key ??= string.Join('\u001f', Face.Key, Spec.Text, Spec.SizePx, Spec.Tracking, Spec.LineHeight, Spec.Align, Spec.Case, Spec.Width, Spec.AllowFallback, Spec.Foreground, Spec.Background,
        string.Join(',', Spec.Features.Select(f => f.Key + f.Value)), BoxWidth, BoxHeight, Baseline, Pad, Scale, Limit, Warning, Fit, Rest, Glyph);
}

public sealed record RenderResult(BitmapSource? Image, Measure Measure, double SizePx, string? Error)
{
    public bool TooWide { get; init; }
    public double Over { get; init; }
}

/// <summary>Draws specimens on a few background threads. Newest requests go first and superseded ones are dropped.</summary>
public sealed class Renderer : IDisposable
{
    private const int CacheBytes = 14 << 20;
    private sealed class Job { public required RenderRequest Request; public required Action<RenderResult> Done; public long Order; }

    private readonly TypeEngine _engine;
    private readonly Dispatcher _ui;
    private readonly object _gate = new();
    private readonly Dictionary<object, Job> _waiting = [];
    private readonly LinkedList<(string Key, RenderResult Result, int Bytes)> _recent = new();
    private readonly Dictionary<string, LinkedListNode<(string Key, RenderResult Result, int Bytes)>> _cache = [];
    private readonly List<(object Owner, Job Job, RenderResult Result)> _finished = [];
    private long _order; private int _bytes, _running; private bool _posted, _stop;

    public bool Idle { get { lock (_gate) return _waiting.Count == 0 && _running == 0 && _finished.Count == 0; } }

    public Renderer(TypeEngine engine, Dispatcher ui)
    {
        (_engine, _ui) = (engine, ui);
        for (var i = 0; i < Math.Clamp(Environment.ProcessorCount / 3, 2, 4); i++)
            new Thread(Loop) { IsBackground = true, Name = "Specimen " + i, Priority = ThreadPriority.BelowNormal }.Start();
    }

    /// <summary>Returns at once when the same drawing is still in memory. Otherwise the result arrives on the UI thread.</summary>
    public RenderResult? Request(object owner, RenderRequest request, Action<RenderResult> done)
    {
        lock (_gate)
        {
            if (_cache.TryGetValue(request.Key, out var node)) { _waiting.Remove(owner); _recent.Remove(node); _recent.AddFirst(node); return node.Value.Result; }
            _waiting[owner] = new Job { Request = request, Done = done, Order = ++_order };
            Monitor.Pulse(_gate);
            return null;
        }
    }

    public void Cancel(object owner) { lock (_gate) _waiting.Remove(owner); }
    public void Clear() { lock (_gate) { _waiting.Clear(); _cache.Clear(); _recent.Clear(); _bytes = 0; } }

    private void Loop()
    {
        while (true)
        {
            object owner; Job job;
            lock (_gate)
            {
                while (_waiting.Count == 0 && !_stop) Monitor.Wait(_gate);
                if (_stop) return;
                (owner, job) = _waiting.MaxBy(w => -w.Value.Order) is var w ? (w.Key, w.Value) : default;
                _waiting.Remove(owner); _running++;
            }
            var result = Draw(job.Request);
            lock (_gate)
            {
                _running--;
                if (result.Image is { } b)
                {
                    var bytes = b.PixelWidth * b.PixelHeight * 4;
                    if (bytes < CacheBytes / 4 && !_cache.ContainsKey(job.Request.Key))
                    {
                        _cache[job.Request.Key] = _recent.AddFirst((job.Request.Key, result, bytes)); _bytes += bytes;
                        while (_bytes > CacheBytes && _recent.Last is { } old) { _bytes -= old.Value.Bytes; _cache.Remove(old.Value.Key); _recent.RemoveLast(); }
                    }
                }
                _finished.Add((owner, job, result));
                if (_posted) continue;
                _posted = true;
            }
            _ui.BeginInvoke(DispatcherPriority.Render, Deliver);
        }
    }

    private void Deliver()
    {
        (object Owner, Job Job, RenderResult Result)[] batch;
        lock (_gate) { batch = [.. _finished]; _finished.Clear(); _posted = false; }
        foreach (var (_, job, result) in batch) job.Done(result);
    }

    private RenderResult Draw(RenderRequest r)
    {
        try
        {
            if (r.Glyph is { } glyph) { var g = _engine.RenderGlyph(r.Face, glyph, r.BoxWidth, r.Scale, r.Spec.Foreground); return new RenderResult(Bitmap(g), g.Measure, r.Spec.SizePx, null); }
            var spec = r.Spec;
            if (r.Fit && r.Limit > 0)
            {
                // Hinting-free outlines scale linearly, so one correction is enough and a second one absorbs rounding.
                for (var i = 0; i < 2; i++)
                {
                    var w = _engine.Measure(r.Face, spec with { Width = 0 }).Width;
                    if (w <= r.Limit || w <= 0) break;
                    spec = spec with { SizePx = Math.Max(1, spec.SizePx * r.Limit / w * (i == 0 ? 1 : 0.999)) };
                }
            }
            var s = r.BoxHeight > 0 ? _engine.Render(r.Face, spec, r.Scale, (r.BoxWidth, r.BoxHeight), r.Pad, r.Baseline) : _engine.Render(r.Face, spec, r.Scale, null, r.Pad);
            var m = s.Measure;
            if (r.Rest.Length > 0)
            {
                var more = _engine.Measure(r.Face, spec with { Text = r.Rest, Width = 0, AllowFallback = false });
                m = m with { Missing = [.. m.Missing.Union(more.Missing)], Uncertain = [.. m.Uncertain.Union(more.Uncertain)] };
            }
            var over = r.Limit > 0 ? m.Width - r.Limit : 0;
            var wide = over > 0.5 || m.Overflows;
            if (wide && spec.Width <= 0) Recolor(s, (int)Math.Round((r.Limit + r.Pad) * r.Scale), r.Warning);
            return new RenderResult(Bitmap(s), m, spec.SizePx, null) { TooWide = wide, Over = Math.Max(0, over) };
        }
        catch (FontLoadException e) { return new RenderResult(null, new Measure(), r.Spec.SizePx, e.Message); }
        catch (Exception e) when (e is SharpGen.Runtime.SharpGenException or IOException or UnauthorizedAccessException) { return new RenderResult(null, new Measure(), r.Spec.SizePx, "Windows could not draw this font."); }
    }

    private static BitmapSource Bitmap(Specimen s) { var b = BitmapSource.Create(s.PixelWidth, s.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, s.Bgra, s.PixelWidth * 4); b.Freeze(); return b; }

    private static void Recolor(Specimen s, int from, uint color)
    {
        uint r = color >> 16 & 255, g = color >> 8 & 255, b = color & 255;
        for (var y = 0; y < s.PixelHeight; y++)
            for (var x = Math.Max(0, from); x < s.PixelWidth; x++)
            {
                var i = (y * s.PixelWidth + x) * 4; uint a = s.Bgra[i + 3];
                if (a == 0) continue;
                s.Bgra[i] = (byte)(b * a / 255); s.Bgra[i + 1] = (byte)(g * a / 255); s.Bgra[i + 2] = (byte)(r * a / 255);
            }
    }

    public void Dispose() { lock (_gate) { _stop = true; Monitor.PulseAll(_gate); } }
}
