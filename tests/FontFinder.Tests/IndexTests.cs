using FontFinder.Core.Index;
using FontFinder.Core.Library;
using FontFinder.Core.Search;
using FontFinder.Core.Type;
namespace FontFinder.Tests;

/// <summary>A throwaway library with its own copy of the fixtures.</summary>
public sealed class Lab : IDisposable
{
    public readonly string Root = Path.Combine(Path.GetTempPath(), "ff-test-" + Guid.NewGuid().ToString("N"));
    public readonly string Fonts; public IndexStore Index = null!; public LibraryStore Library = null!; public Indexer Indexer = null!;
    public static readonly string Worker = Path.Combine(AppContext.BaseDirectory, "FontFinder.Worker.exe");
    /// <summary>Stands in for the Windows font list, so a test does not read every font on the machine.</summary>
    public readonly HashSet<string> Installed = new(StringComparer.OrdinalIgnoreCase);
    public Lab(params string[] files)
    {
        Fonts = Path.Combine(Root, "fonts"); Directory.CreateDirectory(Fonts);
        foreach (var f in files) Add(f);
        Open();
        Library.AddSource(Fonts, true);
    }
    public void Add(string fixture, string? name = null) { var to = Path.Combine(Fonts, name ?? fixture); Directory.CreateDirectory(Path.GetDirectoryName(to)!); File.Copy(Fx.File(fixture), to, true); }
    public void Open() { Index = new IndexStore(Path.Combine(Root, "index.db")); Library = new LibraryStore(Path.Combine(Root, "library.db")); Indexer = new Indexer(Index, Library, Worker, () => [.. Installed]); }
    public void Close() { Indexer.Dispose(); Index.Dispose(); Library.Dispose(); }
    /// <summary>Only the fixture families, so the machine's own fonts do not affect a test.</summary>
    public async Task<Dictionary<string, CatalogFamily>> Scan() { await Indexer.ReconcileAsync(); return Now(); }
    public Catalog Catalog() => Core.Library.Catalog.Build(Index, Library, Indexer.Installed);
    public Dictionary<string, CatalogFamily> Now() => Catalog().Families.Where(f => f.Name.StartsWith("FFX")).ToDictionary(f => f.Name);
    public void Dispose() { Close(); try { Directory.Delete(Root, true); } catch (IOException) { } }
}

public class IndexTests
{
    [Fact] public async Task Groups_faces_and_reports_problems()
    {
        using var lab = new Lab("Quad-Regular.ttf", "Quad-Bold.ttf", "Quad-Italic.ttf", "Pack.ttc", "Solo-Regular.ttf", "Clash-v1.ttf", "Clash-v2.ttf", "Broken-junk.ttf", "Broken-truncated.ttf", "Legacy.pfb", "Download.zip");
        lab.Add("Solo-Regular.ttf", "sub/Solo copy.ttf");
        var f = await lab.Scan();
        Assert.Equal(["Regular", "Italic", "Bold"], f["FFX Quad"].Faces.Select(x => x.Info.Style));
        Assert.Equal(2, f["FFX Solo"].Faces.Single().Paths.Length);
        Assert.Equal(["Regular · v1.000", "Regular · v2.000"], f["FFX Clash"].Faces.Select(x => x.StyleLabel).Order());
        Assert.Equal(FontStatus.PreviewOnly, f["FFX Solo"].Status);
        Assert.Equal(2, lab.Catalog().Problems.Count(p => p.Path.StartsWith(lab.Fonts)));
        Assert.Single(lab.Indexer.LastWalk.Archives); Assert.Single(lab.Indexer.LastWalk.Unsupported);
    }

    [Fact] public void Windows_lists_its_installed_fonts()
    {
        var paths = InstalledFonts.Paths();
        Assert.Contains(paths, p => p.EndsWith("arial.ttf", StringComparison.OrdinalIgnoreCase)); Assert.All(paths.Take(50), p => Assert.True(File.Exists(p)));
    }

    [Fact] public async Task Same_name_is_not_the_same_as_installed()
    {
        using var lab = new Lab("Clash-v1.ttf", "Clash-v2.ttf", "Solo-Regular.ttf"); lab.Add("Solo-Regular.ttf", "system/solo.ttf");
        lab.Installed.Add(Path.Combine(lab.Fonts, "Clash-v1.ttf")); lab.Installed.Add(Path.Combine(lab.Fonts, "system", "solo.ttf"));
        var f = await lab.Scan();
        Assert.Equal(FontStatus.Installed, f["FFX Solo"].Faces.Single().Status); // An identical copy is the installed font.
        var other = f["FFX Clash"].Faces.Single(x => x.Info.Version.Contains("2.000")); Assert.Equal(FontStatus.PreviewOnly, other.Status); Assert.True(other.OtherVersionInstalled);
    }

    [Fact] public async Task Tags_follow_a_moved_file_and_survive_a_restart()
    {
        using var lab = new Lab("Solo-Regular.ttf");
        var id = (await lab.Scan())["FFX Solo"].Faces[0].Id;
        lab.Library.SetTag([id], "Client A", true); lab.Library.SetForm([id], "Script");
        Directory.CreateDirectory(Path.Combine(lab.Fonts, "moved")); File.Move(Path.Combine(lab.Fonts, "Solo-Regular.ttf"), Path.Combine(lab.Fonts, "moved", "renamed.ttf"));
        lab.Close(); lab.Open();
        var f = (await lab.Scan())["FFX Solo"];
        Assert.Contains("Client A", f.Tags); Assert.Equal("Script", f.Faces[0].Form); Assert.EndsWith("renamed.ttf", f.Faces[0].Paths.Single());
    }

}

public class ReplacementTests
{
    [Fact] public async Task Replaced_file_waits_for_review()
    {
        using var lab = new Lab(); lab.Add("Clash-v1.ttf", "clash.ttf");
        var old = (await lab.Scan())["FFX Clash"].Faces[0].Id; lab.Library.SetTag([old], "keep", true);
        lab.Add("Clash-v2.ttf", "clash.ttf"); File.SetLastWriteTimeUtc(Path.Combine(lab.Fonts, "clash.ttf"), DateTime.UtcNow.AddMinutes(1));
        var f = (await lab.Scan())["FFX Clash"];
        Assert.Contains(f.Faces, x => x.Status == FontStatus.Unavailable && x.Tags.Contains("keep")); Assert.Contains(f.Faces, x => x.Status == FontStatus.PreviewOnly && x.Tags.Count == 0);
        lab.Library.Resolve(Assert.Single(lab.Library.Reviews()), true);
        Assert.Contains("keep", (await lab.Scan())["FFX Clash"].Faces.Single().Tags);
    }

    [Fact] public async Task Unplugged_source_keeps_references_and_comes_back()
    {
        using var lab = new Lab("Solo-Regular.ttf", "Quad-Bold.ttf");
        var id = (await lab.Scan())["FFX Solo"].Faces[0].Id;
        var project = lab.Library.AddProject("Café"); lab.Library.AddChoice(new Choice { Project = project, Name = "Headline", Face = id, Family = "FFX Solo", Style = "Regular" });
        Directory.Move(lab.Fonts, lab.Fonts + "-away");
        var f = await lab.Scan(); Assert.Equal(FontStatus.Unavailable, f["FFX Solo"].Status); Assert.Single(lab.Library.Choices(project));
        Directory.Move(lab.Fonts + "-away", lab.Fonts);
        Assert.Equal(FontStatus.PreviewOnly, (await lab.Scan())["FFX Solo"].Status);
    }

}

public class RescanTests
{
    [Fact] public async Task Unchanged_files_are_not_read_again()
    {
        using var lab = new Lab("Solo-Regular.ttf", "Quad-Bold.ttf"); await lab.Scan();
        var read = 0; lab.Indexer.Progress += p => read = Math.Max(read, p.Total);
        await lab.Scan(); Assert.Equal(0, read);
    }

    [Fact] public async Task Overlapping_sources_and_junction_loops_are_harmless()
    {
        using var lab = new Lab("Solo-Regular.ttf"); lab.Add("Quad-Bold.ttf", "sub/Quad-Bold.ttf"); lab.Library.AddSource(Path.Combine(lab.Fonts, "sub"), true);
        var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{Path.Combine(lab.Fonts, "sub", "loop")}\" \"{lab.Fonts}\"") { CreateNoWindow = true })!; p.WaitForExit();
        var f = await lab.Scan(); Assert.Single(f["FFX Solo"].Faces[0].Paths); Assert.Single(f["FFX Quad"].Faces[0].Paths);
        Directory.Delete(Path.Combine(lab.Fonts, "sub", "loop"));
    }

}

public class IsolationTests
{
    [Fact] public async Task Worker_crash_and_hang_are_contained()
    {
        // A stand-in worker that dies or stalls on request, spoken to over the same protocol.
        const string script = "while($l=[Console]::In.ReadLine()){ if($l -match 'crash'){[Environment]::Exit(5)}; if($l -match 'hang'){Start-Sleep 60}; [Console]::Out.WriteLine('{\"Path\":'+$l+',\"Hash\":\"ok\"}') }";
        using var w = new WorkerClient("powershell.exe", TimeSpan.FromSeconds(8), "-NoProfile", "-Command", script);
        Assert.Equal("ok", (await w.ExamineAsync("a", default)).Hash);
        Assert.Contains("crashed", (await w.ExamineAsync("crash", default)).Error);
        Assert.Equal("ok", (await w.ExamineAsync("b", default)).Hash);
        Assert.Contains("longer than", (await w.ExamineAsync("hang", default)).Error);
        Assert.Equal("ok", (await w.ExamineAsync("c", default)).Hash);
    }

}

public class RecoveryTests
{
    [Fact] public async Task Corrupt_index_is_rebuilt_and_user_data_is_untouched()
    {
        using var lab = new Lab("Solo-Regular.ttf"); var id = (await lab.Scan())["FFX Solo"].Faces[0].Id; lab.Library.SetTag([id], "keep", true); lab.Close();
        File.WriteAllText(Path.Combine(lab.Root, "index.db"), "garbage garbage garbage"); foreach (var s in (string[])["-wal", "-shm"]) File.Delete(Path.Combine(lab.Root, "index.db" + s));
        lab.Open(); Assert.True(lab.Index.WasRebuilt); Assert.Contains("keep", (await lab.Scan())["FFX Solo"].Tags);
    }

    [Fact] public void Corrupt_library_is_set_aside_and_restored_from_backup()
    {
        using var lab = new Lab(); lab.Library.AddProject("Café"); lab.Close();
        var db = Path.Combine(lab.Root, "library.db"); File.Delete(db + ".backup"); lab.Open(); lab.Close(); // Opening writes a fresh backup.
        File.WriteAllText(db, "garbage garbage garbage"); lab.Open();
        Assert.NotNull(lab.Library.RecoveredFrom); Assert.True(File.Exists(lab.Library.RecoveredFrom)); Assert.Equal("Café", Assert.Single(lab.Library.Projects()).Name);
    }

    [Fact] public void Backup_round_trip_and_undo()
    {
        using var a = new Lab(); using var b = new Lab(); var id = new FaceId("AA", 0);
        a.Library.SetTag([id], "logo", true); a.Library.SetFavorite([id], true); a.Library.Undo(); Assert.False(a.Library.Marks()[id].Favorite); a.Library.SetFavorite([id], true);
        var p = a.Library.AddProject("Café");
        a.Library.AddChoice(new Choice { Project = p, Name = "Headline", Face = id, Axes = new() { ["wdth"] = 75.5 }, Spec = new TypeSpec { Text = "secret client copy", SizePx = 64 } });
        a.Library.AddChoice(new Choice { Project = p, Name = "Price", Face = id, Text = "₱250" });
        var file = Path.Combine(a.Root, "backup.json"); a.Library.Export(file); Assert.DoesNotContain("secret", File.ReadAllText(file));
        Assert.True(b.Library.Import(file) > 0); b.Library.Import(file);
        var c = b.Library.Choices(); Assert.Equal(2, c.Count); Assert.Equal(75.5, c[0].Axes["wdth"]); Assert.Equal(64, c[0].Spec.SizePx); Assert.Null(c[0].Text); Assert.Equal("₱250", c[1].Text);
        a.Library.DeleteProject(p); Assert.Empty(a.Library.Choices()); a.Library.Undo(); Assert.Equal(2, a.Library.Choices().Count);
    }
}
