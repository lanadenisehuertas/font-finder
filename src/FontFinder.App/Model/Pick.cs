using System.Globalization;
using FontFinder.Core.Library;
using FontFinder.Core.Search;
using FontFinder.Core.Type;

namespace FontFinder.App.Model;

/// <summary>Settings that differ from the shared sample for one compared specimen. Null follows the sample.</summary>
public sealed record Overrides
{
    public string? Text { get; init; }
    public double? SizePx { get; init; }
    public double? Tracking { get; init; }
    public double? LineHeight { get; init; }
    public double? Width { get; init; }
    public TextCase? Case { get; init; }
    public TextAlign? Align { get; init; }
    public bool? Wrap { get; init; }
    public uint? Foreground { get; init; }
    public uint? Background { get; init; }
    public static readonly Overrides None = new();
}

/// <summary>One exact style the user is considering: face, axis position, features and any own settings.</summary>
public sealed record Pick
{
    public required FaceId Face { get; init; }
    public required string Family { get; init; }
    public required string Style { get; init; }
    public IReadOnlyDictionary<string, double>? Axes { get; init; }
    public bool Custom { get; init; }
    /// <summary>The optical size axis follows the type size.</summary>
    public bool AutoOptical { get; init; }
    public IReadOnlyDictionary<string, int> Features { get; init; } = new Dictionary<string, int>();
    public Overrides Own { get; init; } = Overrides.None;

    public string StyleKey => $"{Face.Hash}|{Face.Index}|{AxisText(Axes)}";
    public string Key => $"{StyleKey}|{string.Join(",", Features.OrderBy(f => f.Key).Select(f => f.Key + f.Value))}|{Own}";
    public string Title => $"{Family} {Style}";

    public static string AxisText(IReadOnlyDictionary<string, double>? axes) => axes is null ? "" : string.Join(", ", axes.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => $"{a.Key} {a.Value.ToString("0.###", CultureInfo.InvariantCulture)}"));

    public static Pick From(CatalogFace f, IReadOnlyDictionary<string, double>? axes, string label, bool custom) => new()
    {
        Face = f.Id, Family = f.Family.Name, Style = label, Axes = axes, Custom = custom,
        AutoOptical = f.Info.Axes.FirstOrDefault(a => a.Tag == "opsz") is { } o && (axes is null || !axes.TryGetValue("opsz", out var v) || v == o.Default),
    };
    public static Pick From(Match m) => From(m.Face, m.Axes, m.Label, m.Custom);

    /// <summary>Every real style of a face: its named instances, or itself.</summary>
    public static IEnumerable<Pick> Styles(CatalogFace f)
    {
        if (!f.Info.IsVariable) { yield return From(f, null, f.StyleLabel, false); yield break; }
        var named = f.Info.Instances.Where(i => i.Coords.Length == f.Info.Axes.Length).ToList();
        if (named.Count == 0) { yield return From(f, FilterEngine.DefaultAxes(f), FilterEngine.DefaultLabel(f), false); yield break; }
        foreach (var i in named) yield return From(f, FilterEngine.Coordinates(f.Info.Axes, i.Coords), f.Distinction.Length > 0 ? $"{i.Name} · {f.Distinction}" : i.Name, false);
    }
}

/// <summary>The shared sample. The text itself is never written to disk from here.</summary>
public sealed record Sample
{
    [System.Text.Json.Serialization.JsonIgnore] public string Text { get; init; } = "";
    public double SizePx { get; init; } = 32;
    public bool Points { get; init; }
    public double Tracking { get; init; }
    public double LineHeight { get; init; }
    public TextAlign Align { get; init; }
    public TextCase Case { get; init; }
    public uint? Foreground { get; init; }
    public uint? Background { get; init; }
    /// <summary>Target width in logical pixels.</summary>
    public double Width { get; init; } = 320;
    public bool ShowWidth { get; init; } = true;
    public bool Wrap { get; init; }
    public bool Fit { get; init; }
    public bool Fallback { get; init; }
    public double Zoom { get; init; } = 1;
    public bool Grid { get; init; }
    public bool NearestWeight { get; init; }
}
