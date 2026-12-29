using FontFinder.Core.Fonts;
using FontFinder.Core.Library;
using FontFinder.Core.Search;
using FontFinder.Core.Type;
namespace FontFinder.Tests;

public class FilterTests
{
    private static readonly FilterContext None = new();
    private static async Task<(Lab, Catalog)> Load(params string[] f) { var lab = new Lab(f); await lab.Scan(); return (lab, lab.Catalog()); }
    private static Dictionary<string, Match> Run(Catalog c, string search, params Filter[] f) => FilterEngine.Run(c, search, f, None).Where(m => m.Family.Name.StartsWith("FFX")).ToDictionary(m => m.Family.Name);
    private static Filter W(string v) => new(Group.Weight, v);

    [Fact] public async Task Bold_italic_needs_one_real_style()
    {
        var (lab, c) = await Load("Quad-Regular.ttf", "Quad-Bold.ttf", "Quad-Italic.ttf"); using var _ = lab;
        Assert.Contains("FFX Quad", Run(c, "", W("Bold"))); Assert.Contains("FFX Quad", Run(c, "", new Filter(Group.Slant, "Italic")));
        Assert.DoesNotContain("FFX Quad", Run(c, "", W("Bold"), new Filter(Group.Slant, "Italic")));
        Assert.Equal("Bold", Run(c, "", W("Bold"))["FFX Quad"].Label);
        Assert.Contains("FFX Quad", Run(c, "", new Filter(Group.FamilyWide, "Has regular and bold"), new Filter(Group.FamilyWide, "Has true italic")));
    }

    [Fact] public async Task Variable_font_matches_only_inside_its_real_range()
    {
        var (lab, c) = await Load("Odd-Variable.ttf"); using var _ = lab;
        Assert.DoesNotContain("FFX Odd", Run(c, "", W("Bold"))); Assert.DoesNotContain("FFX Odd", Run(c, "", W("Thin")));
        var named = Run(c, "", W("SemiBold"), new Filter(Group.Width, "Condensed"))["FFX Odd"];
        Assert.Equal(("Narrow Heavy", false), (named.Label, named.Custom)); Assert.Equal(60, named.Axes!["wdth"]);
        var custom = Run(c, "", W("Light"))["FFX Odd"]; Assert.True(custom.Custom); Assert.InRange(custom.Axes!["wght"], 250, 349);
        Assert.Contains("FFX Odd", Run(c, "", W("Thin"), W("Regular")));
    }

    [Fact] public async Task Search_ignores_case_and_accents_and_finds_tags_and_files()
    {
        var (lab, c) = await Load("Solo-Regular.ttf"); using var _ = lab;
        lab.Library.SetTag([c.Families.First(f => f.Name == "FFX Solo").Faces[0].Id], "Café Peña", true); c = lab.Catalog();
        foreach (var q in (string[])["SOLO", "cafe pena", "solo-regular", "font finder fixtures"]) Assert.Contains("FFX Solo", Run(c, q));
        Assert.Empty(Run(c, "solo zebra"));
    }

    [Fact] public async Task Nearest_weight_is_offered_and_marked_and_other_filters_still_hold()
    {
        var (lab, c) = await Load("Quad-Regular.ttf", "Quad-Bold.ttf", "Narrow-Bold.ttf", "Wide-Black.ttf"); using var _ = lab;
        List<Match> Near(params Filter[] f) => FilterEngine.RunNearest(c, "FFX", f, None, FilterEngine.Run(c, "FFX", f, None));
        var black = Near(W("Black")); Assert.All(black, m => Assert.True(m.Nearest));
        Assert.Equal("Bold", black.Single(m => m.Family.Name == "FFX Quad").Label);
        Assert.DoesNotContain(black, m => m.Family.Name == "FFX Wide");
        Assert.Equal(["FFX Narrow"], Near(W("Black"), new Filter(Group.Width, "Condensed")).Select(m => m.Family.Name));
        Assert.Empty(Near(new Filter(Group.Width, "Condensed")));
    }

    [Fact] public async Task Known_faces_are_reread_after_a_new_scan()
    {
        using var lab = new Lab("Solo-Regular.ttf"); await lab.Scan();
        var first = lab.Index.Faces(); Assert.Same(first, lab.Index.Faces());
        lab.Add("Narrow-Bold.ttf"); await lab.Scan();
        Assert.Contains(lab.Index.Faces(), f => f.Info.Family == "FFX Narrow");
    }

    [Fact] public async Task Counts_and_zero_result_help_agree_with_the_filter()
    {
        var (lab, c) = await Load("Quad-Regular.ttf", "Quad-Bold.ttf", "Narrow-Bold.ttf", "Wide-Black.ttf", "Solo-Regular.ttf"); using var _ = lab;
        Filter condensed = new(Group.Width, "Condensed"), extended = new(Group.Width, "Extended");
        var counts = FilterEngine.Count(c, "FFX", [W("Bold")], [condensed, extended, W("Black")], None);
        Assert.Equal((1, 0, 1), (counts[condensed], counts[extended], counts[W("Black")]));
        var help = FilterEngine.Explain(c, "FFX", [W("Bold"), extended], None);
        Assert.Equal([(extended, 2), (W("Bold"), 1)], help);
    }

    [Fact] public async Task Supports_my_text_uses_real_coverage()
    {
        var (lab, c) = await Load("NoPeso-Bold.ttf", "Narrow-Bold.ttf", "NoEnye-Regular.ttf"); using var _ = lab;
        var ok = lab.Index.Covering(new Coverage.Need("Peña & Co. — Café ₱250")).Select(x => new FaceId(x.Item1, x.Item2)).ToHashSet();
        var m = FilterEngine.Run(c, "FFX", [new Filter(Group.Text, "Supports my text")], new FilterContext { Supporting = ok });
        Assert.Equal(["FFX Narrow"], m.Select(x => x.Family.Name));
    }

    [Fact] public void Words_become_filters()
    {
        string[] words = ["Elegant", "serif", "CONDENSED", "bold", "italic"];
        Assert.Equal([Group.Mood, Group.Form, Group.Width, Group.Weight, Group.Slant], words.Select(w => FilterEngine.FromWord(w, Catalog.Empty)!.Value.Group));
        Assert.Null(FilterEngine.FromWord("garamond", Catalog.Empty));
    }
}
