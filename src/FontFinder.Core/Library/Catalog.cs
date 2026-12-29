using System.Globalization;
using System.Text;
using FontFinder.Core.Classify;
using FontFinder.Core.Fonts;
using FontFinder.Core.Index;
using FontFinder.Core.Type;

namespace FontFinder.Core.Library;

public enum FontStatus { Installed, PreviewOnly, Unavailable, Unknown }

/// <summary>One distinct face with every place it was found.</summary>
public sealed class CatalogFace
{
    public required FaceId Id { get; init; }
    public required FaceInfo Info { get; init; }
    public required string[] Paths { get; init; }
    public long Stamp { get; init; }
    public FontStatus Status { get; init; }
    /// <summary>A different build with this name is the one Windows has installed.</summary>
    public bool OtherVersionInstalled { get; set; }
    public bool Favorite { get; init; }
    public bool FormCorrected { get; init; }
    public string Form { get; init; } = "";
    public IReadOnlyCollection<string> Tags { get; init; } = [];
    public long Added { get; init; }
    /// <summary>Set when another face in the family has the same style name, so the two can be told apart.</summary>
    public string Distinction { get; set; } = "";
    public CatalogFamily Family { get; internal set; } = null!;
    // Everything outside the Windows folder is drawn from memory, so the app never stands in the way of deleting or replacing a font.
    public string StyleLabel => Distinction.Length > 0 ? $"{Info.Style} · {Distinction}" : Info.Style;
    public FaceRef Ref(IReadOnlyDictionary<string, double>? axes = null) => new(Paths[0], Id.Index, Stamp, axes, Status != FontStatus.Installed || !Index.FontRemover.IsWindows(Paths[0]));
}

public sealed class CatalogFamily
{
    public required string Name { get; init; }
    public required CatalogFace[] Faces { get; init; }
    public CatalogFace Default { get; internal set; } = null!;
    public int StyleCount { get; internal set; }
    public bool Favorite => Faces.Any(f => f.Favorite);
    public bool Variable => Faces.Any(f => f.Info.IsVariable);
    public FontStatus Status { get; internal set; }
    public HashSet<string> Tags { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal string SearchText = "";
}

public sealed class Catalog
{
    public CatalogFamily[] Families { get; private init; } = [];
    public Dictionary<FaceId, CatalogFace> Faces { get; private init; } = [];
    public List<(string Path, string Error)> Problems { get; private init; } = [];
    public static readonly Catalog Empty = new();

    public static Catalog Build(IndexStore index, LibraryStore library, IReadOnlySet<string>? installed)
    {
        var marks = library.Marks(); var tags = library.Tags(); var keep = library.ReferencedHashes();
        var files = index.Files();
        var byHash = files.Where(f => f.Error is null).ToLookup(f => f.Hash);
        var faces = new Dictionary<FaceId, CatalogFace>();
        foreach (var f in index.Faces())
        {
            var all = byHash[f.Hash].ToList();
            var here = all.Where(x => !x.Missing).OrderByDescending(x => installed?.Contains(x.Path) == true).ThenBy(x => x.Path, StringComparer.OrdinalIgnoreCase).ToList();
            if (all.Count == 0 && !keep.Contains(f.Hash)) continue;
            var id = new FaceId(f.Hash, f.Info.Index);
            var mark = marks.GetValueOrDefault(id);
            var paths = (here.Count > 0 ? here : all).Select(x => x.Path).ToArray();
            faces[id] = new CatalogFace
            {
                Id = id, Info = f.Info, Paths = paths.Length > 0 ? paths : ["(file no longer available)"], Stamp = here.Count > 0 ? here[0].Stamp : 0,
                Status = here.Count == 0 ? FontStatus.Unavailable : installed is null ? FontStatus.Unknown : installed.Contains(here[0].Path) ? FontStatus.Installed : FontStatus.PreviewOnly,
                Favorite = mark?.Favorite ?? false, Form = mark?.Form ?? f.Info.Form, FormCorrected = mark?.Form is not null,
                Tags = tags.GetValueOrDefault(id) ?? (IReadOnlyCollection<string>)[], Added = all.Count > 0 ? all.Min(x => x.Added) : 0,
            };
        }
        var families = faces.Values.GroupBy(f => f.Info.Family, StringComparer.OrdinalIgnoreCase).ToArray().AsParallel().WithDegreeOfParallelism(4).Select(Group).ToArray();
        Array.Sort(families, (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
        return new Catalog { Families = families, Faces = faces, Problems = files.Where(f => f.Error is not null && !f.Missing).Select(f => (f.Path, f.Error!)).ToList() };
    }

    private static CatalogFamily Group(IGrouping<string, CatalogFace> g)
    {
        var family = new CatalogFamily
        {
            Name = g.First().Info.Family,
            Faces = [.. g.OrderBy(f => f.Info.IsVariable).ThenBy(f => f.Info.WidthClass == 5 ? 0 : f.Info.WidthClass).ThenBy(f => f.Info.Weight).ThenBy(f => f.Info.IsUpright ? 0 : 1).ThenBy(f => f.Info.Style, StringComparer.OrdinalIgnoreCase)],
        };
        foreach (var same in family.Faces.GroupBy(f => f.Info.Style, StringComparer.OrdinalIgnoreCase).Where(s => s.Count() > 1))
        {
            var l = same.ToList();
            Func<CatalogFace, string>[] ways = [f => f.Info.IsVariable ? "Variable" : "Static", f => ShortVersion(f.Info.Version), f => f.Info.Foundry, f => System.IO.Path.GetFileName(f.Paths[0]), f => f.Id.Hash[..6]];
            var chosen = new List<Func<CatalogFace, string>>();
            foreach (var way in ways)
            {
                if (l.Select(way).Distinct().Count() == 1) continue;
                chosen.Add(way);
                if (l.Select(f => string.Join('|', chosen.Select(c => c(f)))).Distinct().Count() == l.Count) break;
            }
            foreach (var f in l)
            {
                f.Distinction = string.Join(" · ", chosen.Select(c => c(f)).Where(s => s.Length > 0));
                f.OtherVersionInstalled = f.Status == FontStatus.PreviewOnly && l.Any(o => o.Status == FontStatus.Installed);
            }
        }
        foreach (var f in family.Faces) { f.Family = family; family.Tags.UnionWith(f.Tags); family.Tags.UnionWith(f.Info.Moods); }
        family.Default = family.Faces.OrderBy(f => f.Status == FontStatus.Unavailable).ThenBy(f => Math.Abs(f.Info.WidthClass - 5)).ThenBy(f => f.Info.IsUpright ? 0 : 1).ThenBy(f => Math.Abs(f.Info.Weight - 400)).ThenByDescending(f => f.Status == FontStatus.Installed).First();
        family.StyleCount = family.Faces.Sum(f => Math.Max(1, f.Info.Instances.Length));
        family.Status = family.Faces.Any(f => f.Status == FontStatus.Installed) ? FontStatus.Installed : family.Faces.Min(f => f.Status);
        family.SearchText = Fold(string.Join('\n', family.Faces.SelectMany(f => f.Info.Aliases.Concat([f.Info.Family, f.Info.Foundry, f.Info.PostScript, f.Form]).Concat(f.Info.FineTags).Concat(f.Paths.Select(p => System.IO.Path.GetFileName(p)!))).Concat(family.Tags).Distinct()));
        return family;
    }

    private static string ShortVersion(string v) => v.StartsWith("Version ", StringComparison.OrdinalIgnoreCase) ? "v" + v[8..].Split(';', ' ')[0] : v.Split(';')[0];

    /// <summary>Lower case without accents, so “cafe” finds “Café”.</summary>
    public static string Fold(string s)
    {
        if (Ascii.IsValid(s)) return s.ToLowerInvariant();
        var b = new StringBuilder(s.Length);
        foreach (var c in string.Concat(s.EnumerateRunes()).Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(char.ToLowerInvariant(c));
        return b.ToString();
    }
}
