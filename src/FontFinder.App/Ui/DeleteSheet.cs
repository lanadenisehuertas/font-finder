using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using FontFinder.App.Model;
using FontFinder.Core.Index;
using FontFinder.Core.Library;

namespace FontFinder.App.Ui;

/// <summary>Shows exactly which files would go, what else depends on them, and moves the chosen ones to the Recycle Bin.</summary>
public sealed class DeleteSheet : Sheet
{
    private const int Most = 300;
    private readonly HashSet<string> _chosen = new(StringComparer.OrdinalIgnoreCase); private readonly Button _go; private readonly TextBlock _uses = Kit.Bad().Wrapped(); private readonly CatalogFamily[] _families;
    public override string Title => "Delete fonts";

    public DeleteSheet(AppModel model, PaletteWindow window, IEnumerable<CatalogFamily> families) : base(model, window)
    {
        _families = [.. families.Distinct()]; var names = _families.Length == 1 ? _families[0].Name : Words.Count(_families.Length, "family", "families");
        var files = _families.SelectMany(f => f.Faces).Where(f => f.Status != FontStatus.Unavailable).SelectMany(f => f.Paths).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var inFile = model.Catalog.Faces.Values.SelectMany(f => f.Paths.Select(p => (Path: p, Face: f))).ToLookup(x => x.Path, x => x.Face, StringComparer.OrdinalIgnoreCase);
        var box = new StackPanel { Margin = new Thickness(Kit.Gutter, 12, Kit.Gutter, 12) };
        box.Children.Add(Kit.Heading(names).Wrapped().Pad(0, 0, 0, 4)); box.Children.Add(Kit.Quiet("Ticked files go to the Recycle Bin. You can restore them from there.").Wrapped().Pad(0, 0, 0, 10));
        var windows = 0; var stuck = 0;
        foreach (var path in files.Take(Most))
        {
            var check = FontRemover.Check(path); if (check == Removal.Gone) continue; if (check == Removal.WindowsFont) { windows++; continue; } if (check == Removal.NoRecycleBin) { stuck++; continue; }
            _chosen.Add(path); var name = FontRemover.RealName(path); var tick = Kit.Check(name, true, on => { if (on) _chosen.Add(path); else _chosen.Remove(path); Count(); }).Named("Delete " + name); tick.ToolTip = path;
            box.Children.Add(tick); var holds = inFile[path].ToList(); var others = holds.Where(f => !_families.Contains(f.Family)).Select(f => f.Family.Name).Distinct().ToList();
            box.Children.Add(Kit.Quiet($"{string.Join(", ", holds.Where(f => _families.Contains(f.Family)).Select(f => f.StyleLabel).Distinct().Take(6))}{(string.Equals(Path.GetDirectoryName(path), FontRemover.UserFolder, StringComparison.OrdinalIgnoreCase) ? " · installed for you" : " · " + Path.GetDirectoryName(path))}").Wrapped().Pad(24, 0, 0, others.Count > 0 ? 0 : 6));
            if (others.Count > 0) box.Children.Add(Kit.Bad($"This file also holds {string.Join(", ", others)}").Wrapped().Pad(24, 0, 0, 6));
        }
        if (files.Count > Most) box.Children.Add(Kit.Quiet($"Only the first {Most} of {files.Count:N0} files are listed. Delete these, then come back for the rest.").Wrapped().Pad(0, 4, 0, 6));
        if (windows > 0)
        {
            box.Children.Add(Kit.Quiet($"{Words.Count(windows, "file is", "files are")} in the Windows font folder. Windows and other apps rely on fonts there, so only Windows can remove {(windows == 1 ? "it" : "them")}.").Wrapped().Pad(0, 6, 0, 6));
            box.Children.Add(Kit.Button("Open Windows font settings", () => { try { Process.Start(new ProcessStartInfo("ms-settings:fonts") { UseShellExecute = true })?.Dispose(); } catch (System.ComponentModel.Win32Exception) { Model.Say("Windows could not open its font settings."); } }).With(b => b.HorizontalAlignment = HorizontalAlignment.Left));
        }
        if (stuck > 0) box.Children.Add(Kit.Quiet($"{Words.Count(stuck, "file is", "files are")} on a network or removable drive without a Recycle Bin. Delete {(stuck == 1 ? "it" : "them")} in Explorer if you are sure.").Wrapped().Pad(0, 6, 0, 0));
        _uses.Tagged("Used in projects"); box.Children.Add(_uses.Pad(0, 8, 0, 0));
        _go = Kit.Button("", Delete, "Primary", "Move to the Recycle Bin"); _go.HorizontalAlignment = HorizontalAlignment.Right; var foot = new DockPanel { Margin = new Thickness(Kit.Gutter, 8, Kit.Gutter, 8) };
        var cancel = Kit.Button("Cancel", () => Palette.Back()); DockPanel.SetDock(cancel, Dock.Left); foot.Children.Add(cancel); foot.Children.Add(_go);
        var root = new DockPanel(); DockPanel.SetDock(foot, Dock.Bottom); var line = Kit.Hairline(); DockPanel.SetDock(line, Dock.Bottom); root.Children.Add(foot); root.Children.Add(line); root.Children.Add(Scroller(box)); Content = root; Count();
    }

    private List<CatalogFace> Losing() => [.. Model.Catalog.Faces.Values.Where(f => f.Status != FontStatus.Unavailable && f.Paths.All(_chosen.Contains))];

    private void Count()
    {
        _go.Content = $"Move {Words.Count(_chosen.Count, "file", "files")} to the Recycle Bin"; _go.Named(_go.Content.ToString()!); _go.IsEnabled = _chosen.Count > 0;
        var lost = Losing().Select(f => f.Id).ToHashSet(); var used = Model.Library.Choices().Where(c => lost.Contains(c.Face)).Select(c => c.Project).ToHashSet();
        var projects = Model.Library.Projects().Where(p => used.Contains(p.Id)).Select(p => p.Name).ToList();
        _uses.Text = projects.Count == 0 ? "" : $"Saved in {string.Join(", ", projects)}. The saved settings stay, but the font cannot be shown until the file is back."; _uses.Show(projects.Count > 0);
    }

    private async void Delete()
    {
        _go.IsEnabled = false; string[] paths = [.. _chosen]; var lost = Losing().Select(f => f.Id).ToHashSet();
        Model.Renderer.Clear(); Model.Engine.ReleaseFonts();
        var done = await Task.Run(() => FontRemover.Remove(paths));
        var gone = done.Removed.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Model.Shortlist.Where(p => lost.Contains(p.Face) && Model.Catalog.Faces.TryGetValue(p.Face, out var f) && f.Paths.All(gone.Contains)).ToArray()) Model.Remove(p);
        Model.Indexer.Nudge(1); Palette.Home();
        if (done.Failed.Count == 0) Model.Say($"Moved {Words.Count(gone.Count, "file", "files")} to the Recycle Bin", "Open Recycle Bin", OpenBin);
        else Model.Say($"{(gone.Count > 0 ? $"Moved {gone.Count:N0}. " : "")}{Path.GetFileName(done.Failed[0].Path)}{(done.Failed.Count > 1 ? $" and {done.Failed.Count - 1:N0} more" : "")} stayed: {done.Failed[0].Reason}. Close other apps and try again.");
    }
    private static void OpenBin() { try { Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder"))?.Dispose(); } catch (System.ComponentModel.Win32Exception) { } }
}
