using FontFinder.App.Model;
using FontFinder.App.Ui;
using FontFinder.Core.Library;

namespace FontFinder.App.Render;

/// <summary>Turns a pick and the shared sample into drawing requests and plain-language findings.</summary>
public static class Specimens
{
    private static uint QuietInk => Theme.Dark ? 0xFFA9A9A9 : 0xFF5E5E5E;
    public static uint Ink(AppModel m) => m.IsPlaceholder ? QuietInk : Theme.InkArgb;

    /// <summary>A request with a fixed box, so every row has the same height and baseline. Null when the file is gone.</summary>
    public static RenderRequest? ForRow(AppModel m, Pick p, CatalogFace face, double width, double height, double scale)
    {
        if (m.Ref(p) is not { } font) return null;
        var (text, own) = m.TextFor(face); var excerpt = m.ListExcerpt; var zoom = m.Sample.Zoom;
        var spec = m.Spec(p, Ink(m), own ? text : excerpt.Shown);
        return new RenderRequest(font, spec)
        {
            BoxWidth = width / zoom, BoxHeight = height / zoom, Baseline = spec.SizePx * 1.08, Scale = scale * zoom, Limit = Limit(m, p), Warning = Theme.BadArgb,
            Fit = m.Sample.Fit, Rest = own ? "" : excerpt.Rest,
        };
    }

    /// <summary>A request that shows the text at its full height, up to a bounded bitmap.</summary>
    public static RenderRequest? ForDetail(AppModel m, Pick p, CatalogFace face, double width, double maxHeight, double scale, string? text = null)
    {
        if (m.Ref(p) is not { } font) return null;
        var (shown, own) = m.TextFor(face); var zoom = m.Sample.Zoom;
        var spec = m.Spec(p, Ink(m), text ?? (own ? shown : p.Own.Text ?? m.ShownText));
        var lines = spec.Text.Count(c => c == '\n') + 1.0;
        var h = Math.Min(maxHeight / zoom, spec.Width > 0 || lines > 1 ? 0 : spec.SizePx * (spec.LineHeight > 0 ? Math.Max(1.5, spec.LineHeight) : 1.5));
        return new RenderRequest(font, spec) { BoxWidth = width / zoom, BoxHeight = h, Baseline = h > 0 ? spec.SizePx * 1.1 : null, Scale = scale * zoom, Limit = Limit(m, p), Warning = Theme.BadArgb, Fit = m.Sample.Fit };
    }

    public static double Limit(AppModel m, Pick p) => m.Sample.ShowWidth ? p.Own.Width ?? m.Sample.Width : 0;

    /// <summary>What the user must know before committing. Empty when nothing is wrong.</summary>
    public static string Problems(AppModel m, Pick p, RenderResult r)
    {
        if (r.Error is { } e) return e;
        var parts = new List<string>(); var x = r.Measure;
        if (x.Missing.Count > 0)
        {
            var subs = x.Substitutions.Count > 0 ? ", shown in " + string.Join(", ", x.Substitutions.Select(s => s.Family).Distinct().Take(2)) : "";
            parts.Add(Words.Missing(x.Missing) + subs);
        }
        if (x.Uncertain.Count > 0) parts.Add($"{string.Join(' ', x.Uncertain.Take(3))} may not form correctly");
        if (r.TooWide) parts.Add(r.Over > 0.5 ? $"{Math.Ceiling(r.Over):N0} px too wide" : "a word is wider than the line");
        return string.Join(" · ", parts);
    }

    /// <summary>Measured facts, such as the real width or the size that fit mode had to use.</summary>
    public static string Facts(AppModel m, Pick p, RenderResult r)
    {
        if (r.Error is not null || r.Measure.LineWidths.Count == 0) return "";
        var asked = p.Own.SizePx ?? m.Sample.SizePx; var parts = new List<string>();
        if (m.Sample.Fit && r.SizePx < asked - 0.05) parts.Add($"fits at {Kit.Number(m.Sample.Points ? r.SizePx * 0.75 : r.SizePx)} {(m.Sample.Points ? "pt" : "px")}");
        parts.Add($"{Math.Ceiling(r.Measure.Width):N0} px");
        if (r.Measure.LineWidths.Count > 1) parts.Add($"{r.Measure.LineWidths.Count} lines");
        return string.Join(" · ", parts);
    }

    /// <summary>A plain-text specification someone else can follow.</summary>
    public static string Spec(AppModel m, Pick p, CatalogFace f)
    {
        var s = m.Spec(p, Theme.InkArgb); var b = new System.Text.StringBuilder();
        b.AppendLine($"{f.Info.Family}, {p.Style}");
        b.AppendLine($"Size: {Kit.Number(s.SizePx)} px ({Kit.Number(s.SizePx * 0.75)} pt)");
        b.AppendLine($"Tracking: {Kit.Number(s.Tracking)} (thousandths of an em)");
        b.AppendLine($"Line height: {(s.LineHeight > 0 ? Kit.Number(s.LineHeight) : "from the font")}");
        if (s.Case != Core.Type.TextCase.AsTyped) b.AppendLine($"Case: {CaseName(s.Case)}");
        if (Limit(m, p) is > 0 and var w) b.AppendLine($"Target width: {Kit.Number(w)} px{(s.Width > 0 ? ", wrapped" : ", one line")}");
        if (m.ExactAxes(p, f) is { Count: > 0 } axes) b.AppendLine($"Axes: {Pick.AxisText(axes)}");
        if (p.Features.Count > 0) b.AppendLine($"OpenType features: {string.Join(", ", p.Features.OrderBy(x => x.Key).Select(x => $"{x.Key} {(x.Value == 0 ? "off" : x.Value == 1 ? "on" : x.Value.ToString())}"))}");
        if ((p.Own.Foreground ?? m.Sample.Foreground) is { } fg) b.AppendLine($"Text color: #{fg & 0xFFFFFF:X6}");
        if ((p.Own.Background ?? m.Sample.Background) is { } bg) b.AppendLine($"Background: #{bg & 0xFFFFFF:X6}");
        b.AppendLine($"PostScript name: {f.Info.PostScript}");
        if (f.Info.Version.Length > 0) b.AppendLine($"Version: {f.Info.Version}");
        b.Append($"Status on this computer: {Words.Status(f)}");
        return b.ToString();
    }

    public static string CaseName(Core.Type.TextCase c) => c switch { Core.Type.TextCase.Upper => "Upper case", Core.Type.TextCase.Lower => "Lower case", Core.Type.TextCase.Title => "Title case", _ => "As typed" };
}
