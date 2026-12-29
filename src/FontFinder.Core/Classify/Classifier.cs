using System.Text.RegularExpressions;
using FontFinder.Core.Fonts;

namespace FontFinder.Core.Classify;

public static class Forms
{
    public const string Serif = "Serif", Slab = "Slab serif", Sans = "Sans serif", Script = "Script", Hand = "Handwritten",
        Black = "Blackletter", Decorative = "Decorative", Symbols = "Symbols", Unclassified = "Unclassified";
    public static readonly string[] All = [Serif, Slab, Sans, Script, Hand, Black, Decorative, Symbols, Unclassified];
}

/// <summary>
/// Suggests a form and a few tags from the font's own data. Every answer carries its evidence, and weak or
/// conflicting evidence stays unclassified. The user's corrections live elsewhere and always win.
/// </summary>
public static partial class Classifier
{
    private sealed record Known(string Form, string[] Fine, string[] Moods);
    private static readonly Dictionary<string, Known> Families = Load();

    private static Dictionary<string, Known> Load()
    {
        using var s = new StreamReader(typeof(Classifier).Assembly.GetManifestResourceStream("FontFinder.Core.Classify.known-families.tsv")!);
        var d = new Dictionary<string, Known>(StringComparer.OrdinalIgnoreCase);
        while (s.ReadLine() is { } line)
            if (line.Length > 0 && line[0] != '#' && line.Split('\t') is { Length: 4 } p)
                d[p[0]] = new(p[1], p[2].Split(' ', StringSplitOptions.RemoveEmptyEntries), p[3].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Cap).ToArray());
        return d;
    }

    private static string Cap(string s) => char.ToUpperInvariant(s[0]) + s[1..];

    public static FaceInfo Apply(FaceInfo f)
    {
        var fine = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var name = f.Family + " " + f.Style;
        foreach (var (rx, tag) in NameTags) if (rx.IsMatch(name)) fine.Add(tag);
        if (f.Mono) fine.Add("Monospaced");
        var known = Lookup(f.Family) ?? Lookup(f.LegacyFamily);
        var (form, evidence) = known is not null ? (known.Form, "Built-in list of well-known families, matched by name") : Guess(f, fine);
        if (known is not null) foreach (var k in known.Fine) fine.Add(Cap(k));
        return f with { Form = form, FormEvidence = evidence, FineTags = [.. fine], Moods = known?.Moods ?? [] };
    }

    private static Known? Lookup(string family) => Families.TryGetValue(family, out var k) || Families.TryGetValue(VariableSuffix().Replace(family, ""), out k) ? k : null;

    private static (string, string) Guess(FaceInfo f, SortedSet<string> fine)
    {
        if (f.SymbolOnly) return (Forms.Symbols, "No letters from a writing system; only symbols or private-use glyphs");
        var byName = NameForms.FirstOrDefault(n => n.Rx.IsMatch(f.Family));
        if (f.Scripts.Length > 0 && !f.Scripts.Contains("Latin") && byName.Form is null)
            return (Forms.Unclassified, "Latin categories are not applied to fonts for other scripts");
        var (cls, clsTag) = FromClass(f.FamilyClass);
        var pan = FromPanose(f.Panose);
        if (byName.Form is not null)
            return (byName.Form, "Family name" + (pan == byName.Form ? " and PANOSE data" : cls == byName.Form ? " and OS/2 family class" : ""));
        if (cls is not null && pan is not null && cls != pan && !(cls == Forms.Slab && pan == Forms.Serif))
            return (Forms.Unclassified, $"The file disagrees with itself: OS/2 class says {cls}, PANOSE says {pan}");
        if (cls is not null) { if (clsTag is not null) fine.Add(clsTag); return (cls, "OS/2 family class" + (pan is not null ? " and PANOSE data" : "")); }
        return pan is not null ? (pan, "PANOSE data") : (Forms.Unclassified, "No reliable classification data in the file");
    }

    private static (string?, string?) FromClass(int c) => (c >> 8) switch
    {
        1 => (Forms.Serif, "Oldstyle"), 2 => (Forms.Serif, "Transitional"), 3 => (Forms.Serif, "Didone"), 4 => (Forms.Slab, "Clarendon"), 5 => (Forms.Slab, null),
        7 => (Forms.Serif, null), 8 => (Forms.Sans, null), 9 => (Forms.Decorative, null), 10 => (Forms.Script, null), 12 => (Forms.Symbols, null), _ => (null, null),
    };

    private static string? FromPanose(byte[] p) => p.Length < 2 ? null : (p[0], p[1]) switch
    {
        (2, >= 2 and <= 10) => Forms.Serif, (2, >= 11 and <= 15) => Forms.Sans, (3, _) => Forms.Script, (4, _) => Forms.Decorative, (5, _) => Forms.Symbols, _ => null,
    };

    private static Regex R(string s) => new(s, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly (Regex Rx, string Form)[] NameForms =
    [
        (R(@"\b(icons?|dingbats|symbols?|emoji|ornaments|wingdings)\b"), Forms.Symbols),
        (R(@"blackletter|fraktur|textura\b|old english"), Forms.Black),
        (R(@"\bslab\b"), Forms.Slab),
        (R(@"\b(handwriting|handwritten|handwrite|signature|signatures|marker)\b|\bhand\b"), Forms.Hand),
        (R(@"\b(script|brush|calligraphy)\b"), Forms.Script),
        (R(@"\bsans\b|grotesk|grotesque"), Forms.Sans),
        (R(@"\bserif\b"), Forms.Serif),
        (R(@"\b(pixel|stencil|bitmap|glitch|decorative)\b"), Forms.Decorative),
    ];

    private static readonly (Regex Rx, string Tag)[] NameTags =
    [
        (R("grotesk|grotesque"), "Grotesque"), (R(@"\bgeometric|\bgeo\b"), "Geometric"), (R("humanist"), "Humanist"), (R("didone|bodoni|didot"), "Didone"),
        (R(@"\bbrush\b"), "Brush"), (R("stencil"), "Stencil"), (R("pixel|bitmap|8.?bit"), "Pixel"), (R(@"\bmono(space|spaced)?\b"), "Monospaced"),
        (R(@"\bround(ed)?\b"), "Rounded"), (R(@"\b(outline|inline|shadow|shade)\b"), "Outline or shadow"), (R(@"typewriter"), "Typewriter"),
    ];

    [GeneratedRegex(@"\s+(variable|vf|var|roman|\d+pt|display|text)$", RegexOptions.IgnoreCase)] private static partial Regex VariableSuffix();
}
