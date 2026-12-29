using FontFinder.Core.Classify;
using FontFinder.Core.Library;

namespace FontFinder.Core.Search;

public enum Group { Form, Detail, Weight, Width, Slant, Variable, Spacing, OpticalSize, Color, Feature, Numerals, Script, FamilyWide, Mood, Status, Collection, Folder, Foundry, Project, Text }

/// <summary>One filter value. Values in the same group are alternatives; different groups must all hold.</summary>
public readonly record struct Filter(Group Group, string Value)
{
    public override string ToString() => $"{Group}={Value}";
    public static Filter? Parse(string s) => s.IndexOf('=') is var i and > 0 && Enum.TryParse<Group>(s[..i], out var g) ? new Filter(g, s[(i + 1)..]) : null;
}

/// <summary>Things about the library that single faces cannot know.</summary>
public sealed class FilterContext
{
    public HashSet<FaceId> Tried { get; init; } = [];
    public ILookup<string, FaceId> ProjectFaces { get; init; } = Array.Empty<(string, FaceId)>().ToLookup(x => x.Item1, x => x.Item2);
    /// <summary>Faces that can draw the current sample; null while unknown or when there is no sample.</summary>
    public IReadOnlySet<FaceId>? Supporting { get; init; }
    public string[] Folders { get; init; } = [];
    public long RecentSince { get; init; }
}

/// <summary>A family that passed, with the one real style that satisfied every style-level filter.</summary>
public sealed record Match(CatalogFamily Family, CatalogFace Face, IReadOnlyDictionary<string, double>? Axes, string Label, bool Custom)
{
    /// <summary>The style is the closest this family has, not the weight that was asked for.</summary>
    public bool Nearest { get; init; }
}

public static class FilterEngine
{
    public static readonly (string Name, int Low, int High)[] Weights =
        [("Thin", 1, 149), ("ExtraLight", 150, 249), ("Light", 250, 349), ("Regular", 350, 449), ("Medium", 450, 549), ("SemiBold", 550, 649), ("Bold", 650, 749), ("ExtraBold", 750, 849), ("Black", 850, 1000)];
    // OpenType width axis percentages.
    public static readonly (string Name, double Low, double High)[] Widths = [("Condensed", 1, 89.9), ("Normal width", 90, 111), ("Extended", 111.1, 1000)];
    public static readonly string[] Slants = ["Upright", "Italic", "Oblique"];
    private static readonly double[] ClassToPercent = [100, 50, 62.5, 75, 87.5, 100, 112.5, 125, 150, 200];

    public static readonly (string Value, string[] Tags)[] Features =
        [("Ligatures", ["liga", "dlig", "hlig"]), ("Small caps", ["smcp", "c2sc"]), ("Stylistic sets", [.. Enumerable.Range(1, 20).Select(i => $"ss{i:00}")]), ("Alternates", ["salt", "calt", "aalt", .. Enumerable.Range(1, 20).Select(i => $"cv{i:00}")]), ("Swashes", ["swsh", "cswh"]), ("Fractions", ["frac", "afrc"])];
    public static readonly (string Value, string Tag)[] Numerals = [("Oldstyle figures", "onum"), ("Lining figures", "lnum"), ("Tabular figures", "tnum"), ("Proportional figures", "pnum")];

    public static double WidthPercent(CatalogFace f) => ClassToPercent[Math.Clamp(f.Info.WidthClass, 1, 9)];

    private static bool IsStyleLevel(Group g) => g is Group.Weight or Group.Width or Group.Slant or Group.Variable or Group.Spacing or Group.OpticalSize or Group.Color or Group.Feature or Group.Numerals or Group.Script or Group.Text;

    public static List<Match> Run(Catalog catalog, string search, IReadOnlyCollection<Filter> filters, FilterContext context)
    {
        var words = Catalog.Fold(search).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var groups = filters.GroupBy(f => f.Group).ToDictionary(g => g.Key, g => g.Select(f => f.Value).ToArray());
        var result = new List<Match>();
        foreach (var family in catalog.Families)
            if (MatchesWords(family, words) && Try(family, groups, context) is { } m) result.Add(m);
        return result;
    }

    /// <summary>Families with no exact weight, shown in the closest weight they really have. Every other filter still holds.</summary>
    public static List<Match> RunNearest(Catalog catalog, string search, IReadOnlyCollection<Filter> filters, FilterContext context, IReadOnlyCollection<Match> exact)
    {
        var words = Catalog.Fold(search).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var groups = filters.GroupBy(f => f.Group).ToDictionary(g => g.Key, g => g.Select(f => f.Value).ToArray());
        if (!groups.TryGetValue(Group.Weight, out var asked)) return [];
        var places = asked.Select(a => Array.FindIndex(Weights, w => w.Name == a)).ToArray();
        var others = Enumerable.Range(0, Weights.Length).Except(places).OrderBy(i => places.Min(p => Math.Abs(p - i))).Select(i => Weights[i].Name).ToArray();
        var done = exact.Select(m => m.Family).ToHashSet();
        var result = new List<Match>();
        foreach (var family in catalog.Families)
        {
            if (done.Contains(family) || !MatchesWords(family, words)) continue;
            foreach (var weight in others)
            {
                groups[Group.Weight] = [weight];
                if (Try(family, groups, context) is not { } m) continue;
                result.Add(m with { Nearest = true });
                break;
            }
        }
        return result;
    }

    private static bool MatchesWords(CatalogFamily f, string[] words) { foreach (var w in words) if (!f.SearchText.Contains(w, StringComparison.Ordinal)) return false; return true; }

    private static Match? Try(CatalogFamily family, Dictionary<Group, string[]> groups, FilterContext context)
    {
        var styleLevel = false;
        foreach (var (g, values) in groups)
        {
            if (IsStyleLevel(g)) { styleLevel = true; continue; }
            var any = false;
            foreach (var v in values) if (FamilyHas(family, g, v, context)) { any = true; break; }
            if (!any) return null;
        }
        if (!styleLevel) return new Match(family, family.Default, DefaultAxes(family.Default), DefaultLabel(family.Default), false);
        Match? best = null; var bestScore = double.MaxValue;
        foreach (var face in family.Faces)
        {
            if (!FacePasses(face, groups, context) || Achieve(face, groups) is not { } style) continue;
            var score = (face.Status == FontStatus.Unavailable ? 1e6 : 0) + (style.Custom ? 5e3 : 0) + (face == family.Default ? 0 : 1) + Math.Abs(style.Weight - 400) + Math.Abs(style.Width - 100) * 5 + (face.Info.IsUpright ? 0 : 200);
            if (score < bestScore) { bestScore = score; best = new Match(family, face, style.Axes, style.Label, style.Custom); }
        }
        return best;
    }

    private static bool FamilyHas(CatalogFamily f, Group g, string v, FilterContext c) => g switch
    {
        Group.Form => f.Faces.Any(x => x.Form == v),
        Group.Detail => f.Faces.Any(x => x.Info.FineTags.Contains(v, StringComparer.OrdinalIgnoreCase)),
        Group.Mood => f.Tags.Contains(v),
        Group.FamilyWide => v switch
        {
            "Has true italic" => f.Faces.Any(x => x.Info.Italic || x.Info.Axes.Any(a => a.Tag == "ital" && a.Max >= 1)),
            "Has regular and bold" => Reaches(f, 350, 449) && Reaches(f, 650, 749),
            _ => false,
        },
        Group.Status => f.Faces.Any(x => v switch { "Installed" => x.Status == FontStatus.Installed, "Preview only" => x.Status == FontStatus.PreviewOnly, "Unavailable" => x.Status == FontStatus.Unavailable, _ => false }),
        Group.Collection => v switch
        {
            "Favorites" => f.Favorite,
            "Untagged" => f.Faces.All(x => x.Tags.Count == 0),
            "Duplicates" => f.Faces.Any(x => x.Paths.Length > 1 || x.Distinction.Length > 0),
            "Recently added" => f.Faces.Any(x => x.Added >= c.RecentSince),
            "Recently tried" => f.Faces.Any(x => c.Tried.Contains(x.Id)),
            _ => false,
        },
        Group.Folder => f.Faces.Any(x => x.Paths.Any(p => p.StartsWith(v, StringComparison.OrdinalIgnoreCase))),
        Group.Foundry => f.Faces.Any(x => x.Info.Foundry.Equals(v, StringComparison.OrdinalIgnoreCase)),
        Group.Project => f.Faces.Any(x => c.ProjectFaces[v].Contains(x.Id)),
        _ => true,
    };

    private static bool Reaches(CatalogFamily f, int low, int high) => f.Faces.Any(x => x.Info.IsUpright && (x.Info.Axes.FirstOrDefault(a => a.Tag == "wght") is { } a ? a.Min <= high && a.Max >= low : x.Info.Weight >= low && x.Info.Weight <= high));

    private static bool FacePasses(CatalogFace f, Dictionary<Group, string[]> groups, FilterContext c)
    {
        foreach (var (g, values) in groups)
        {
            var ok = g switch
            {
                Group.Variable => values.Any(v => v == "Variable" == f.Info.IsVariable),
                Group.Spacing => f.Info.Mono,
                Group.OpticalSize => f.Info.Axes.Any(a => a.Tag == "opsz") || f.Info.Features.Contains("size"),
                Group.Color => f.Info.ColorFormats.Length > 0,
                Group.Feature => values.Any(v => Features.First(x => x.Value == v).Tags.Any(t => f.Info.Features.Contains(t))),
                Group.Numerals => values.Any(v => f.Info.Features.Contains(Numerals.First(x => x.Value == v).Tag)),
                Group.Script => values.Any(v => f.Info.Scripts.Contains(v)),
                Group.Text => c.Supporting is null || c.Supporting.Contains(f.Id),
                _ => true,
            };
            if (!ok) return false;
        }
        return true;
    }

    private sealed record Style(IReadOnlyDictionary<string, double>? Axes, string Label, bool Custom, double Weight, double Width);

    /// <summary>Finds one real position in this face that satisfies weight, width and slant together.</summary>
    private static Style? Achieve(CatalogFace f, Dictionary<Group, string[]> groups)
    {
        var weights = groups.GetValueOrDefault(Group.Weight); var widths = groups.GetValueOrDefault(Group.Width); var slants = groups.GetValueOrDefault(Group.Slant);
        bool Fits(double wght, double wdth, bool italic, bool oblique) =>
            (weights is null || weights.Any(v => { var (_, lo, hi) = Weights.First(w => w.Name == v); return wght >= lo && wght < hi + 1; }))
            && (widths is null || widths.Any(v => { var (_, lo, hi) = Widths.First(w => w.Name == v); return wdth >= lo && wdth <= hi; }))
            && (slants is null || slants.Any(v => v switch { "Italic" => italic, "Oblique" => oblique, _ => !italic && !oblique }));

        var axes = f.Info.Axes;
        if (axes.Length == 0)
            return Fits(f.Info.Weight, WidthPercent(f), f.Info.Italic, f.Info.Oblique) ? new Style(null, f.StyleLabel, false, f.Info.Weight, WidthPercent(f)) : null;

        Style? At(double[] c, string label, bool custom)
        {
            double V(string tag, double otherwise) { var i = Array.FindIndex(axes, a => a.Tag == tag); return i < 0 ? otherwise : c[i]; }
            double wght = V("wght", f.Info.Weight), wdth = V("wdth", WidthPercent(f));
            var italic = f.Info.Italic || V("ital", 0) >= 0.5; var oblique = !italic && (f.Info.Oblique || Math.Abs(V("slnt", 0)) > 1);
            return Fits(wght, wdth, italic, oblique) ? new Style(Coordinates(axes, c), label, custom, wght, wdth) : null;
        }

        var start = axes.Select(a => a.Default).ToArray();
        if (At(start, DefaultLabel(f), false) is { } asIs) return asIs;
        foreach (var i in f.Info.Instances.Where(i => i.Coords.Length == axes.Length).OrderBy(i => i.Coords.Select((c, k) => Math.Abs(c - start[k])).Sum()))
            if (At(i.Coords, i.Name, false) is { } named) return named;

        // No named style fits, so look for the nearest position the axes really allow.
        foreach (var w in weights ?? [""])
            foreach (var d in widths ?? [""])
                foreach (var s in slants ?? [""])
                {
                    var c = (double[])start.Clone();
                    for (var k = 0; k < axes.Length; k++)
                        c[k] = Math.Clamp(axes[k].Tag switch
                        {
                            "wght" when w.Length > 0 => Weights.First(x => x.Name == w) is var b && c[k] >= b.Low && c[k] <= b.High ? c[k] : Nearest(axes[k], b.Low, b.High, Array.FindIndex(Weights, x => x.Name == w) * 100 + 100),
                            "wdth" when d.Length > 0 => Widths.First(x => x.Name == d) is var b && c[k] >= b.Low && c[k] <= b.High ? c[k] : Nearest(axes[k], b.Low, b.High, d == "Condensed" ? 75 : d == "Extended" ? 125 : 100),
                            "ital" when s.Length > 0 => s == "Italic" ? 1 : 0,
                            "slnt" when s.Length > 0 => s == "Upright" ? 0 : s == "Oblique" ? Math.Abs(axes[k].Min) >= Math.Abs(axes[k].Max) ? axes[k].Min : axes[k].Max : c[k],
                            _ => c[k],
                        }, axes[k].Min, axes[k].Max);
                    if (At(c, CustomLabel(axes, c), true) is { } custom) return custom;
                }
        return null;
    }

    private static double Nearest(Core.Fonts.AxisInfo a, double low, double high, double typical) => Math.Clamp(Math.Clamp(typical, a.Min, a.Max), low, high);

    public static IReadOnlyDictionary<string, double> Coordinates(Core.Fonts.AxisInfo[] axes, double[] c) => axes.Select((a, i) => (a.Tag, c[i])).DistinctBy(x => x.Tag).ToDictionary(x => x.Tag, x => x.Item2);
    public static IReadOnlyDictionary<string, double>? DefaultAxes(CatalogFace f) => f.Info.IsVariable ? Coordinates(f.Info.Axes, f.Info.Axes.Select(a => a.Default).ToArray()) : null;
    public static string DefaultLabel(CatalogFace f) => f.Info.Instances.FirstOrDefault(i => i.Coords.SequenceEqual(f.Info.Axes.Select(a => a.Default)))?.Name is { } n ? f.Distinction.Length > 0 ? $"{n} · {f.Distinction}" : n : f.StyleLabel;
    public static string CustomLabel(Core.Fonts.AxisInfo[] axes, double[] c) => "Custom · " + string.Join(", ", axes.Select((a, i) => (a, v: c[i])).Where(x => !x.a.Hidden && x.v != x.a.Default).Select(x => $"{x.a.Tag} {x.v:0.##}"));

    /// <summary>For each offered value: how many families it would leave, given every filter in other groups.</summary>
    public static Dictionary<Filter, int> Count(Catalog catalog, string search, IReadOnlyCollection<Filter> active, IEnumerable<Filter> offered, FilterContext context, CancellationToken cancel = default)
    {
        var words = Catalog.Fold(search).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var pool = catalog.Families.Where(f => MatchesWords(f, words)).ToArray();
        var all = active.GroupBy(f => f.Group).ToDictionary(g => g.Key, g => g.Select(f => f.Value).ToArray());
        var counts = new Dictionary<Filter, int>();
        foreach (var byGroup in offered.GroupBy(o => o.Group))
        {
            var others = all.Where(a => a.Key != byGroup.Key).ToDictionary(a => a.Key, a => a.Value);
            // Families already ruled out by the other groups cannot come back, so test them once.
            var possible = others.Count == 0 ? pool : pool.Where(f => Try(f, others, context) is not null).ToArray();
            foreach (var o in byGroup)
            {
                cancel.ThrowIfCancellationRequested();
                others[o.Group] = [o.Value];
                counts[o] = possible.Count(f => Try(f, others, context) is not null);
            }
        }
        return counts;
    }

    /// <summary>For an empty result: which single filter, once removed, brings families back.</summary>
    public static List<(Filter Remove, int Gains)> Explain(Catalog catalog, string search, IReadOnlyCollection<Filter> active, FilterContext context) =>
        active.Select(f => (f, Run(catalog, search, active.Where(x => x != f).ToArray(), context).Count)).Where(x => x.Count > 0).OrderByDescending(x => x.Count).ToList();

    public static readonly string[] Moods = ["Logo", "Headline", "Body", "Caption", "Packaging", "Poster", "Editorial", "Elegant", "Luxury", "Playful", "Bold", "Minimalist", "Retro", "Vintage", "Y2K", "Futuristic", "Technical"];
    public static readonly string[] Collections = ["Favorites", "Recently added", "Recently tried", "Untagged", "Duplicates"];

    /// <summary>Words that are filter names, so typing “elegant serif bold” can become three filters.</summary>
    public static Filter? FromWord(string word, Catalog catalog)
    {
        bool Is(string s) => s.Equals(word, StringComparison.OrdinalIgnoreCase);
        if (Weights.FirstOrDefault(w => Is(w.Name)) is { Name: not null } weight) return new(Group.Weight, weight.Name);
        if (Is("condensed") || Is("narrow")) return new(Group.Width, "Condensed");
        if (Is("extended") || Is("wide")) return new(Group.Width, "Extended");
        if (Slants.FirstOrDefault(Is) is { } slant) return new(Group.Slant, slant);
        if (Is("sans")) return new(Group.Form, Forms.Sans);
        if (Is("slab")) return new(Group.Form, Forms.Slab);
        if (Forms.All.FirstOrDefault(Is) is { } form) return new(Group.Form, form);
        if (Is("variable")) return new(Group.Variable, "Variable");
        if (Is("monospaced") || Is("mono")) return new(Group.Spacing, "Monospaced");
        if (Moods.FirstOrDefault(Is) is { } mood) return new(Group.Mood, mood);
        return catalog.Families.SelectMany(f => f.Tags).FirstOrDefault(Is) is { } tag ? new(Group.Mood, tag) : null;
    }
}
