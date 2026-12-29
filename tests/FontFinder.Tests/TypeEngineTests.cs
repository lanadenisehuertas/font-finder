using FontFinder.Core.Type;
namespace FontFinder.Tests;

public static class Fx
{
    public static readonly string Dir = Find();
    private static string Find()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "tests", "fixtures"))) return Path.Combine(d.FullName, "tests", "fixtures");
        throw new DirectoryNotFoundException("tests/fixtures");
    }
    public static string File(string n) => Path.Combine(Dir, n);
    public static FaceRef Face(string n, int index = 0, params (string, double)[] axes) => new(File(n), index, 0, axes.Length == 0 ? null : axes.ToDictionary(a => a.Item1, a => a.Item2));
    public static int Ink(this Specimen s) { var n = 0; for (var i = 3; i < s.Bgra.Length; i += 4) if (s.Bgra[i] > 100) n++; return n; }
    public static bool Same(Specimen a, Specimen b) => a.PixelWidth == b.PixelWidth && a.PixelHeight == b.PixelHeight && a.Bgra.AsSpan().SequenceEqual(b.Bgra);
}

public sealed class TypeEngineTests : IDisposable
{
    private readonly TypeEngine _e = new();
    public void Dispose() => _e.Dispose();
    private static TypeSpec T(string s, double size = 40) => new() { Text = s, SizePx = size };
    private const string Cafe = "Peña & Co. — Café ₱250";

    [Fact] public void Draws_a_font_that_is_not_installed()
    {
        var s = _e.Render(Fx.Face("Solo-Regular.ttf"), T(Cafe));
        Assert.True(s.Ink() > 500); Assert.Empty(s.Measure.Missing); Assert.False(s.Measure.Synthesized);
    }

    [Fact] public void Same_name_conflicts_draw_their_own_outlines() =>
        Assert.False(Fx.Same(_e.Render(Fx.Face("Clash-v1.ttf"), T("Hamburg")), _e.Render(Fx.Face("Clash-v2.ttf"), T("Hamburg"))));

    [Theory]
    [InlineData("wght", 640)] [InlineData("wdth", 60)] [InlineData("BUZZ", 50)]
    public void Each_axis_changes_the_outlines(string axis, double value)
    {
        (string, double)[] rest = [("wght", 380), ("wdth", 100), ("BUZZ", 0)];
        var a = _e.Render(Fx.Face("Odd-Variable.ttf", 0, rest), T("Hamburg"));
        var b = _e.Render(Fx.Face("Odd-Variable.ttf", 0, [.. rest.Where(r => r.Item1 != axis), (axis, value)]), T("Hamburg"));
        Assert.False(Fx.Same(a, b)); Assert.False(b.Measure.Synthesized);
    }

    [Fact] public void Width_axis_is_applied_exactly()
    {
        double W(double v) => _e.Measure(Fx.Face("Odd-Variable.ttf", 0, ("wdth", v)), T("Hamburg", 100)).Width;
        Assert.Equal(0.6, W(60) / W(100), 2); Assert.Equal(0.8, W(80) / W(100), 2);
    }

    [Theory]
    [InlineData("NoPeso-Bold.ttf", "₱")] [InlineData("NoEnye-Regular.ttf", "ñ")]
    public void Names_the_missing_character(string file, string missing) =>
        Assert.Equal([missing], _e.Measure(Fx.Face(file), T(Cafe)).Missing);

    [Fact] public void Fallback_view_names_the_substitute_and_still_fails_coverage()
    {
        var m = _e.Measure(Fx.Face("NoPeso-Bold.ttf"), T(Cafe) with { AllowFallback = true });
        Assert.Equal(["₱"], m.Missing); Assert.False(m.Supported);
        var s = Assert.Single(m.Substitutions); Assert.Equal("₱", s.Text); Assert.NotEqual("FFX NoPeso", s.Family); Assert.NotEmpty(s.Family);
    }

    [Fact] public void Collection_faces_are_distinct()
    {
        var s = Enumerable.Range(0, 3).Select(i => _e.Render(Fx.Face("Pack.ttc", i), T("Hamburg"))).ToArray();
        Assert.False(Fx.Same(s[0], s[1])); Assert.False(Fx.Same(s[0], s[2]));
    }

    [Fact] public void Cff_outlines_draw() => Assert.True(_e.Render(Fx.Face("Cff-Regular.otf"), T("Ham")).Ink() > 200);

    [Fact] public void Features_change_the_result()
    {
        TypeSpec F(string s, string t, int v) => T(s) with { Features = new Dictionary<string, int> { [t] = v } };
        var f = Fx.Face("Features-Regular.ttf");
        Assert.False(Fx.Same(_e.Render(f, F("fin", "liga", 1)), _e.Render(f, F("fin", "liga", 0))));
        Assert.False(Fx.Same(_e.Render(f, F("aaa", "ss01", 0)), _e.Render(f, F("aaa", "ss01", 1))));
        Assert.True(Fx.Same(_e.Render(f, F("xyz", "ss01", 0)), _e.Render(f, F("xyz", "ss01", 1))));
    }

    [Fact] public void Reports_overflow_at_a_fixed_width()
    {
        Assert.True(_e.Measure(Fx.Face("Wide-Black.ttf"), T("Restaurant", 48) with { Width = 320 }).Overflows);
        var ok = _e.Measure(Fx.Face("Narrow-Bold.ttf"), T(Cafe, 40) with { Width = 320 });
        Assert.False(ok.Overflows); Assert.All(ok.LineWidths, w => Assert.True(w <= 320.5));
    }

    [Theory]
    [InlineData("Cafe\u0301")] [InlineData("العربية 123")] [InlineData("नमस्ते")] [InlineData("東京")] [InlineData("👩🏽‍💻")] [InlineData("   ")] [InlineData("")] [InlineData("a\nb\n\nc")]
    public void Difficult_text_never_throws_and_never_claims_support_it_lacks(string text)
    {
        var m = _e.Measure(Fx.Face("Solo-Regular.ttf"), T(text));
        if (text.Any(c => c > 0x0590)) { Assert.False(m.Supported); Assert.NotEmpty(m.Missing); }
        if (text == "a\nb\n\nc") Assert.Equal(4, m.LineWidths.Count);
    }

    [Fact] public void Emoji_sequence_is_reported_as_one_character() =>
        Assert.Equal(["👩🏽‍💻"], _e.Measure(Fx.Face("Solo-Regular.ttf"), T("👩🏽‍💻")).Missing);

    [Fact] public void Files_are_not_locked_after_drawing()
    {
        var tmp = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".ttf"); File.Copy(Fx.File("Solo-Regular.ttf"), tmp);
        _e.Render(new FaceRef(tmp, 0), T("Ham"));
        File.Delete(tmp); Assert.False(File.Exists(tmp));
    }

    [Theory] [InlineData("Broken-junk.ttf")] [InlineData("Broken-truncated.ttf")] [InlineData("Broken-offsets.ttf")]
    public void Malformed_files_fail_cleanly(string f) => Assert.Throws<FontLoadException>(() => _e.Render(Fx.Face(f), T("Ham")));
}
