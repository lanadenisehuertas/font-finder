using FontFinder.Core.Classify;
using FontFinder.Core.Fonts;
namespace FontFinder.Tests;

public class ReaderTests
{
    private static List<FaceInfo> Read(string f) => SfntReader.Read(File.ReadAllBytes(Fx.File(f)));

    [Fact] public void Reads_axes_instances_and_hidden_flag()
    {
        var f = Read("Odd-Variable.ttf")[0];
        Assert.Equal(["wght", "wdth", "BUZZ", "HIDE"], f.Axes.Select(a => a.Tag));
        Assert.Equal((250, 380, 640), (f.Axes[0].Min, f.Axes[0].Default, f.Axes[0].Max));
        Assert.True(f.Axes[3].Hidden); Assert.Equal("Buzz", f.Axes[2].Name);
        Assert.Equal(["Regular", "Heavy", "Narrow Heavy"], f.Instances.Select(i => i.Name));
    }

    [Fact] public void Reads_every_face_in_a_collection()
    {
        var f = Read("Pack.ttc");
        Assert.Equal([("FFX Pack One", "Regular"), ("FFX Pack One", "Bold"), ("FFX Pack Two", "Regular")], f.Select(x => (x.Family, x.Style)));
        Assert.Equal([0, 1, 2], f.Select(x => x.Index)); Assert.True(f[2].Mono);
    }

    [Fact] public void Prefers_typographic_names()
    {
        var f = Read("Narrow-Bold.ttf")[0];
        Assert.Equal(("FFX Narrow", "Condensed Bold", "FFX Narrow Condensed Bold"), (f.Family, f.Style, f.LegacyFamily));
    }

    [Fact] public void Lists_features_and_coverage()
    {
        var f = Read("Features-Regular.ttf")[0];
        Assert.Superset(new HashSet<string> { "liga", "ss01", "smcp" }, f.Features.ToHashSet());
        Assert.True(Coverage.Has(f.Ranges, '₱')); Assert.False(Coverage.Has(Read("NoPeso-Bold.ttf")[0].Ranges, '₱'));
        Assert.Contains("Latin", f.Scripts); Assert.DoesNotContain("Vietnamese", f.Scripts);
    }

    [Theory] [InlineData("Broken-junk.ttf")] [InlineData("Broken-truncated.ttf")] [InlineData("Broken-offsets.ttf")]
    public void Damaged_files_raise_a_readable_error(string f) => Assert.True(Assert.Throws<SfntReader.BadFontException>(() => Read(f)).Message.Length > 10);

    [Fact] public void Random_damage_never_escapes_the_reader()
    {
        var good = File.ReadAllBytes(Fx.File("Odd-Variable.ttf")); var rnd = new Random(7);
        for (var i = 0; i < 1500; i++)
        {
            var bad = (byte[])good.Clone();
            for (var k = 0; k < 6; k++) bad[rnd.Next(bad.Length)] = (byte)rnd.Next(256);
            try { SfntReader.Read(bad); } catch (SfntReader.BadFontException) { }
        }
    }

    [Fact] public void Classification_carries_evidence_and_stays_modest()
    {
        FaceInfo C(string f) => Classifier.Apply(Read(f)[0]);
        Assert.Equal((Forms.Serif, "OS/2 family class and PANOSE data"), (C("Quad-Regular.ttf").Form, C("Quad-Regular.ttf").FormEvidence));
        Assert.Equal(Forms.Sans, C("Solo-Regular.ttf").Form);
        Assert.Equal(Forms.Unclassified, C("Clash-v1.ttf").Form);
        Assert.Equal(Forms.Symbols, C("Symbols.ttf").Form); Assert.NotEmpty(C("Symbols.ttf").SampleGlyphs);
        var didone = Classifier.Apply(new FaceInfo { Family = "Playfair Display", Scripts = ["Latin"] });
        Assert.Equal(Forms.Serif, didone.Form); Assert.Contains("Didone", didone.FineTags); Assert.Contains("Elegant", didone.Moods);
        Assert.Equal(Forms.Unclassified, Classifier.Apply(new FaceInfo { Family = "Foo", Scripts = ["Arabic"], Panose = [2, 11, 0, 0, 0, 0, 0, 0, 0, 0] }).Form);
        Assert.Equal(Forms.Unclassified, Classifier.Apply(new FaceInfo { Family = "Foo", Scripts = ["Latin"], FamilyClass = 0x800, Panose = [2, 3, 0, 0, 0, 0, 0, 0, 0, 0] }).Form);
    }

    [Theory] [InlineData("Cafe\u0301", true)] [InlineData("Café ₱", false)] [InlineData("نص", true)] [InlineData("\ud83d", false)]
    public void Knows_when_shaping_is_needed(string s, bool shape) => Assert.Equal(shape, new Coverage.Need(s).NeedsShaping);
}
