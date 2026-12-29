using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using SharpGen.Runtime;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;
using Vortice.WIC;
using D2DFactoryType = Vortice.Direct2D1.FactoryType;

namespace FontFinder.Core.Type;

/// <summary>Shapes and draws text with one exact face. Safe to call from several threads.</summary>
public sealed class TypeEngine : IDisposable
{
    private const int MaxPixels = 4096;
    private readonly FaceCache _faces = new();
    private readonly IDWriteFontFallback _noFallback;
    private readonly IDWriteFontFallback _systemFallback;
    private readonly ID2D1Factory _d2d = D2D1.D2D1CreateFactory<ID2D1Factory>(D2DFactoryType.MultiThreaded, DebugLevel.None);
    private readonly IWICImagingFactory _wic = new();

    public TypeEngine()
    {
        using var builder = _faces.Factory.CreateFontFallbackBuilder();
        _noFallback = builder.CreateFontFallback();
        _systemFallback = _faces.Factory.SystemFontFallback;
    }

    public void ReleaseFonts() => _faces.Clear();

    public Measure Measure(FaceRef face, TypeSpec spec)
    {
        using var f = _faces.Acquire(face);
        using var layout = Layout(f, spec, spec.AllowFallback);
        return Inspect(f, spec, layout);
    }

    /// <summary>Draws the sample. <paramref name="box"/> fixes the bitmap size in logical pixels; otherwise it fits the text.</summary>
    public Specimen Render(FaceRef face, TypeSpec spec, double scale = 1, (double Width, double Height)? box = null, double pad = 0, double? baseline = null)
    {
        using var f = _faces.Acquire(face);
        using var layout = Layout(f, spec, spec.AllowFallback);
        var m = Inspect(f, spec, layout);
        var w = box?.Width ?? Math.Max(m.Width, spec.Width) + pad * 2;
        var h = box?.Height ?? m.Height + pad * 2;
        var y = baseline is { } b ? b - m.Baseline : pad;
        return Draw(w, h, scale, spec.Background, m, (rt, brush) =>
        {
            brush.Color = Color(spec.Foreground);
            rt.DrawTextLayout(new Vector2((float)pad, (float)y), layout, brush, DrawTextOptions.EnableColorFont);
        });
    }

    /// <summary>Draws a single glyph by id, centred in a square cell.</summary>
    public Specimen RenderGlyph(FaceRef face, ushort glyph, double cell, double scale, uint color, uint background = 0)
    {
        using var f = _faces.Acquire(face);
        var metrics = f.FontFace.Metrics;
        var size = cell * 0.62;
        var advance = f.FontFace.GetDesignGlyphMetrics([glyph], false)[0].AdvanceWidth * size / metrics.DesignUnitsPerEm;
        var run = new GlyphRun { FontFace = f.FontFace, FontEmSize = (float)size, Indices = [glyph], Advances = [(float)advance], Offsets = [default] };
        return Draw(cell, cell, scale, background, new Measure { Width = advance }, (rt, brush) =>
        {
            brush.Color = Color(color);
            rt.DrawGlyphRun(new Vector2((float)((cell - advance) / 2), (float)(cell * 0.7)), run, brush, MeasuringMode.Natural);
        });
    }

    private Specimen Draw(double w, double h, double scale, uint background, Measure m, Action<ID2D1RenderTarget, ID2D1SolidColorBrush> paint)
    {
        var pw = (uint)Math.Clamp(Math.Ceiling(w * scale), 1, MaxPixels);
        var ph = (uint)Math.Clamp(Math.Ceiling(h * scale), 1, MaxPixels);
        using var bitmap = _wic.CreateBitmap(pw, ph, Vortice.WIC.PixelFormat.Format32bppPBGRA, BitmapCreateCacheOption.CacheOnLoad);
        var props = new RenderTargetProperties(RenderTargetType.Software, new Vortice.DCommon.PixelFormat(Vortice.DXGI.Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied), (float)(96 * scale), (float)(96 * scale), RenderTargetUsage.None, FeatureLevel.Default);
        using var rt = _d2d.CreateWicBitmapRenderTarget(bitmap, props);
        rt.TextAntialiasMode = Vortice.Direct2D1.TextAntialiasMode.Grayscale;
        using var brush = rt.CreateSolidColorBrush(Color(0xFF000000));
        rt.BeginDraw();
        rt.Clear(Color(background));
        paint(rt, brush);
        rt.EndDraw();
        var pixels = GC.AllocateUninitializedArray<byte>((int)(pw * ph * 4));
        bitmap.CopyPixels(pw * 4, pixels);
        return new Specimen((int)pw, (int)ph, pixels, m);
    }

    private static Color4 Color(uint argb) => new((argb >> 16 & 255) / 255f, (argb >> 8 & 255) / 255f, (argb & 255) / 255f, (argb >> 24) / 255f);

    private IDWriteTextLayout4 Layout(FaceCache.Face f, TypeSpec spec, bool fallback)
    {
        var text = spec.ShapedText;
        var size = (float)Math.Clamp(spec.SizePx, 1, 2000);
        using var format = _faces.Factory.CreateTextFormat(f.Family, f.Collection, f.Weight, f.Style, f.Stretch, size, CultureInfo.CurrentUICulture.Name is { Length: > 0 } n ? n : "en-US");
        format.WordWrapping = spec.Width > 0 ? WordWrapping.WholeWord : WordWrapping.NoWrap;
        using var basic = _faces.Factory.CreateTextLayout(text, format, spec.Width > 0 ? (float)spec.Width : 0, 0);
        var layout = basic.QueryInterface<IDWriteTextLayout4>();
        var all = new TextRange(0, (uint)text.Length);
        layout.FontFallback = fallback ? _systemFallback : _noFallback;
        layout.AutomaticFontAxes = AutomaticFontAxes.None;
        if (f.Axes.Length > 0) layout.SetFontAxisValues(f.Axes, (uint)f.Axes.Length, all);
        if (spec.Width > 0)
            layout.TextAlignment = spec.Align switch { TextAlign.Center => TextAlignment.Center, TextAlign.Right => TextAlignment.Trailing, _ => TextAlignment.Leading };
        if (spec.Tracking != 0) layout.SetCharacterSpacing(0, (float)(spec.Tracking / 1000 * size), 0, all);
        if (spec.LineHeight > 0)
            layout.SetLineSpacing(LineSpacingMethod.Uniform, (float)(spec.LineHeight * size), (float)(spec.LineHeight * size * 0.8));
        if (spec.Features.Count > 0)
        {
            using var typography = _faces.Factory.CreateTypography();
            foreach (var (tag, value) in spec.Features)
                typography.AddFontFeature(new FontFeature { NameTag = (FontFeatureTag)FaceCache.Tag(tag), Parameter = (uint)value });
            layout.SetTypography(typography, all);
        }
        return layout;
    }

    private Measure Inspect(FaceCache.Face f, TypeSpec spec, IDWriteTextLayout4 layout)
    {
        var text = spec.ShapedText;
        var metrics = layout.Metrics;
        var lines = layout.LineMetrics;
        var clusters = layout.ClusterMetrics;
        var widths = new List<double>();
        var c = 0;
        foreach (var line in lines)
        {
            double width = 0, trailing = 0;
            for (var used = 0u; used < line.Length && c < clusters.Length; c++)
            {
                used += clusters[c].Length;
                if (clusters[c].IsWhitespace) trailing += clusters[c].Width; else { width += trailing + clusters[c].Width; trailing = 0; }
            }
            widths.Add(width);
        }
        var overflow = spec.Width > 0 && (widths.Any(w => w > spec.Width + 0.5) || layout.OverhangMetrics.Right > 1);

        // Coverage always comes from a strict pass, so a fallback run can never count as support.
        using var probe = new RunProbe(f.FontFace);
        if (spec.AllowFallback)
        {
            using var strict = Layout(f, spec, false);
            strict.Draw(probe, 0, 0);
        }
        else layout.Draw(probe, 0, 0);
        var (missing, uncertain) = probe.Judge(text);

        var subs = new List<Substitution>();
        if (spec.AllowFallback && missing.Count > 0)
        {
            using var loose = new RunProbe(f.FontFace);
            layout.Draw(loose, 0, 0);
            subs.AddRange(loose.Foreign.Select(r => new Substitution(text.Substring(r.Start, r.Length).Trim(), r.Family)).Where(s => s.Text.Length > 0).Distinct());
        }
        return new Measure
        {
            Width = widths.Count > 0 ? widths.Max() : 0, Height = metrics.Height, Baseline = lines.Length > 0 ? lines[0].Baseline : 0,
            LineWidths = widths, Overflows = overflow, Missing = missing, Uncertain = uncertain, Substitutions = subs, Synthesized = probe.Simulated,
        };
    }

    public void Dispose()
    {
        _noFallback.Dispose(); _systemFallback.Dispose(); _wic.Dispose(); _d2d.Dispose(); _faces.Dispose();
    }

    /// <summary>Collects glyph runs instead of drawing them, then maps glyph 0 back to user-perceived characters.</summary>
    private sealed class RunProbe(IDWriteFontFace5 expected) : TextRendererBase
    {
        public readonly List<(int Start, int Length, string Family)> Foreign = [];
        public bool Simulated;
        private readonly Dictionary<int, (bool Missing, int Inked)> _clusters = [];

        public override RawBool IsPixelSnappingDisabled(IntPtr c) => true;
        public override Matrix3x2 GetCurrentTransform(IntPtr c) => Matrix3x2.Identity;
        public override float GetPixelsPerDip(IntPtr c) => 1;

        public override void DrawGlyphRun(IntPtr ctx, float x, float y, MeasuringMode mode, GlyphRun run, GlyphRunDescription d, IUnknown effect)
        {
            if (run.FontFace is null || run.Indices is null || d.Text is null) return;
            using var face = run.FontFace.QueryInterface<IDWriteFontFace3>();
            if (face.Simulations != FontSimulations.None) Simulated = true;
            var start = (int)d.TextPosition;
            var length = d.Text.Length;
            if (!expected.Equals(run.FontFace))
            {
                using var names = face.FamilyNames;
                Foreign.Add((start, length, names.GetString(0)));
            }
            if (d.ClusterMap == IntPtr.Zero) return;
            var map = new short[length];
            Marshal.Copy(d.ClusterMap, map, 0, length);
            for (var i = 0; i < length;)
            {
                var g = (ushort)map[i];
                var j = i + 1;
                while (j < length && (ushort)map[j] == g) j++;
                var end = j < length ? (ushort)map[j] : run.Indices.Length;
                bool missing = false; var inked = 0;
                for (var k = g; k < Math.Max(end, g + 1) && k < run.Indices.Length; k++)
                {
                    if (run.Indices[k] == 0) missing = true;
                    if (run.Advances is { } adv && k < adv.Length && adv[k] > 0.01f) inked++;
                }
                for (var k = i; k < j; k++) _clusters[start + k] = (missing, k == i ? inked : 0);
                i = j;
            }
        }

        public (List<string> Missing, List<string> Uncertain) Judge(string text)
        {
            var missing = new List<string>(); var uncertain = new List<string>();
            for (var i = 0; i < text.Length;)
            {
                var len = StringInfo.GetNextTextElementLength(text, i);
                var element = text.Substring(i, len);
                bool lost = false, seen = false; var inked = 0;
                for (var k = i; k < i + len; k++)
                    if (_clusters.TryGetValue(k, out var c)) { seen = true; lost |= c.Missing; inked += c.Inked; }
                i += len;
                if (!seen || IsInvisible(element)) continue;
                if (lost) { if (!missing.Contains(element)) missing.Add(element); }
                else if (inked > 1 && ShouldResolveToOneForm(element) && !uncertain.Contains(element)) uncertain.Add(element);
            }
            return (missing, uncertain);
        }

        private static bool IsInvisible(string s) => s.EnumerateRunes().All(r => Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator);

        private static bool ShouldResolveToOneForm(string s)
        {
            var runes = s.EnumerateRunes().ToArray();
            if (runes.Length < 2) return false;
            var first = runes[0].Value;
            var simpleBase = first < 0x530 || first is >= 0x1E00 and < 0x2000;
            return runes.Skip(1).Any(r => r.Value is 0x200D or (>= 0x1F3FB and <= 0x1F3FF) or (>= 0x1F1E6 and <= 0x1F1FF))
                || simpleBase && runes.Skip(1).Any(r => Rune.GetUnicodeCategory(r) == UnicodeCategory.NonSpacingMark && r.Value is not (>= 0xFE00 and <= 0xFE0F));
        }
    }
}
