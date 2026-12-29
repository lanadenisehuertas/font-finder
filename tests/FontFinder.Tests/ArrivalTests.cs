using System.IO.Compression;
using FontFinder.Core.Index;
namespace FontFinder.Tests;

public class ArrivalTests
{
    [Fact] public async Task A_font_dropped_into_a_watched_folder_shows_up_by_itself()
    {
        using var lab = new Lab("Solo-Regular.ttf"); var seen = new TaskCompletionSource<IReadOnlyList<string>>(); lab.Indexer.Arrived += n => seen.TrySetResult(n);
        await lab.Scan(); Assert.False(seen.Task.IsCompleted);
        lab.Add("Narrow-Bold.ttf");
        Assert.Equal(["FFX Narrow"], await seen.Task.WaitAsync(TimeSpan.FromSeconds(30)));
    }

    [Fact] public async Task A_font_Windows_activates_late_is_still_found()
    {
        using var lab = new Lab("Solo-Regular.ttf"); await lab.Scan(); var late = Path.Combine(lab.Root, "late"); Directory.CreateDirectory(late); var file = Path.Combine(late, "Narrow-Bold.ttf");
        // The folder is watched but is not a source, which is how the Windows font folders behave.
        lab.Library.AddSource(late, false); await lab.Scan(); lab.Library.RemoveSource(late);
        File.Copy(Fx.File("Narrow-Bold.ttf"), file); await Task.Delay(3500); Assert.DoesNotContain("FFX Narrow", lab.Now().Keys);
        lab.Installed.Add(file); for (var i = 0; i < 60 && !lab.Now().ContainsKey("FFX Narrow"); i++) await Task.Delay(250);
        Assert.Contains("FFX Narrow", lab.Now().Keys);
    }

    [Fact] public async Task A_deleted_font_leaves_the_list_by_itself()
    {
        using var lab = new Lab("Solo-Regular.ttf", "Narrow-Bold.ttf"); await lab.Scan(); Assert.Contains("FFX Narrow", lab.Now().Keys);
        File.Delete(Path.Combine(lab.Fonts, "Narrow-Bold.ttf"));
        for (var i = 0; i < 60 && lab.Now().ContainsKey("FFX Narrow"); i++) await Task.Delay(250);
        Assert.DoesNotContain("FFX Narrow", lab.Now().Keys);
    }

    [Fact] public async Task A_downloaded_archive_is_reported_and_other_downloads_are_ignored()
    {
        using var lab = new Lab("Solo-Regular.ttf"); var seen = new TaskCompletionSource<string>(); lab.Indexer.ArchiveArrived += z => seen.TrySetResult(z); await lab.Scan();
        File.WriteAllText(Path.Combine(lab.Fonts, "holiday.txt"), "x"); await Task.Delay(400); Assert.False(seen.Task.IsCompleted);
        File.WriteAllText(Path.Combine(lab.Fonts, "pack.zip.part"), "x"); File.Move(Path.Combine(lab.Fonts, "pack.zip.part"), Path.Combine(lab.Fonts, "pack.zip"));
        Assert.EndsWith("pack.zip", await seen.Task.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact] public void Extracting_keeps_fonts_and_licences_and_cannot_write_elsewhere()
    {
        using var lab = new Lab(); var zip = Path.Combine(lab.Fonts, "Pack.zip"); var font = File.ReadAllBytes(Fx.File("Solo-Regular.ttf"));
        using (var a = ZipFile.Open(zip, ZipArchiveMode.Create))
            foreach (var (name, data) in ((string, byte[])[])[("a/Solo.ttf", font), ("b/Solo.ttf", font), ("../../escape.ttf", font), ("OFL.txt", [1]), ("CON.ttf", font), ("setup.exe", [1]), ("__MACOSX/._Solo.ttf", [1])]) { using var s = a.CreateEntry(name).Open(); s.Write(data); }
        Assert.Equal(4, FontArchive.Count(zip));
        var folder = FontArchive.Extract(zip); Assert.Equal(Path.Combine(lab.Fonts, "Pack"), folder);
        Assert.Equal(["escape.ttf", "OFL.txt", "Solo (2).ttf", "Solo.ttf", "_CON.ttf"], Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(f => Path.GetFileName(f)!).Order(StringComparer.OrdinalIgnoreCase));
        Assert.False(File.Exists(Path.Combine(lab.Root, "escape.ttf"))); Assert.True(File.Exists(zip));
        Assert.Equal(folder + " (2)", FontArchive.Extract(zip));
        File.WriteAllText(zip, "not a zip"); Assert.Equal(0, FontArchive.Count(zip));
    }

    [Fact] public void A_file_Windows_would_not_keep_is_never_deleted()
    {
        using var lab = new Lab("Solo-Regular.ttf"); var mine = Path.Combine(lab.Fonts, "Solo-Regular.ttf"); var asked = Recycled.Yes;
        var work = new Thread(() => asked = RecycleBin.Move(mine, undo: false)); work.SetApartmentState(ApartmentState.STA); work.Start(); work.Join();
        Assert.Equal(Recycled.NoBin, asked); Assert.True(File.Exists(mine));
    }

    [Fact] public void Windows_fonts_and_shares_are_refused_and_a_font_in_use_stays()
    {
        using var lab = new Lab("Solo-Regular.ttf"); var mine = Path.Combine(lab.Fonts, "Solo-Regular.ttf");
        Assert.Equal(Removal.WindowsFont, FontRemover.Check(Path.Combine(FontRemover.WindowsFolder, "arial.ttf")));
        Assert.Equal(Removal.Gone, FontRemover.Check(Path.Combine(lab.Fonts, "nothing.ttf"))); Assert.Equal(Removal.Allowed, FontRemover.Check(mine));
        using (new FileStream(mine, FileMode.Open, FileAccess.Read, FileShare.Read)) { var r = FontRemover.Remove([mine, Path.Combine(FontRemover.WindowsFolder, "arial.ttf")]); Assert.Empty(r.Removed); Assert.Equal(2, r.Failed.Count); }
        Assert.True(File.Exists(mine)); Assert.True(File.Exists(Path.Combine(FontRemover.WindowsFolder, "arial.ttf")));
    }
}
