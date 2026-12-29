using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FontFinder.App.Model;
using FontFinder.App.Shell;
using FontFinder.Core.Library;
using Microsoft.Win32;

namespace FontFinder.App.Ui;

/// <summary>Where fonts come from, how reading is going, and anything that needs attention.</summary>
public sealed class FontsSheet : Sheet
{
    private readonly StackPanel _body = new() { Margin = new Thickness(0, 0, 0, 16) }; private readonly TextBlock _progress = Kit.Quiet(); private readonly StackPanel _scan = new() { Margin = new Thickness(Kit.Gutter, 12, Kit.Gutter, 8) };
    public override string Title => "Fonts and folders";
    public FontsSheet(AppModel model, PaletteWindow window) : base(model, window) { Content = Scroller(_body); Build(); }
    public override void Opened() { Model.CatalogChanged += Build; Model.ProgressChanged += Scan; }
    public override void Closed() { Model.CatalogChanged -= Build; Model.ProgressChanged -= Scan; }

    private void Scan()
    {
        var p = Model.Progress; _scan.Children.Clear(); var faces = Model.Catalog.Faces.Values;
        _progress.Text = p.Running ? p.Total > 0 ? $"{(Model.Indexer.Paused ? "Paused" : p.Stage)}: {p.Done:N0} of {p.Total:N0}" : p.Stage : $"{Words.Count(Model.Catalog.Families.Length, "family", "families")}, {Words.Count(faces.Count, "style", "styles")}. {Words.Count(faces.Count(f => f.Status == FontStatus.Installed), "style is", "styles are")} installed in Windows.";
        _scan.Children.Add(_progress.Wrapped().Pad(0, 0, 0, 6)); var acts = new WrapPanel(); _scan.Children.Add(acts);
        void Act(string t, Action a) { var b = Kit.Button(t, a); b.Margin = new Thickness(0, 0, 6, 6); acts.Children.Add(b); }
        if (p.Running) { Act(Model.Indexer.Paused ? "Continue" : "Pause", () => { Model.Indexer.Paused = !Model.Indexer.Paused; Scan(); }); Act("Stop", () => { Model.Indexer.Cancel(); Model.Say("Stopped. You can use the fonts read so far."); }); }
        else Act("Check for changes", () => _ = Model.Indexer.ReconcileAsync());
    }

    private void Build()
    {
        (_progress.Parent as Panel)?.Children.Remove(_progress); _body.Children.Clear(); _body.Children.Add(_scan); Scan();
        var sources = new StackPanel { Margin = new Thickness(Kit.Gutter, 0, 8, 8) };
        sources.Children.Add(Kit.Quiet("Font Finder shows the fonts that are on this PC. Fonts installed in Windows are always listed, and you can add folders. Files stay where they are and nothing is uploaded.").Wrapped().Pad(0, 0, 8, 8));
        var walk = Model.Indexer.LastWalk;
        foreach (var s in Model.Library.Sources())
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) }; var remove = Kit.Button("Remove", () => { Model.Library.RemoveSource(s.Path); _ = Model.Indexer.ReconcileAsync(); Model.Say("Removed from the list. The files were not touched.", "Undo", () => Model.AddSources([s.Path])); Build(); }, "Plain").Named("Remove " + s.Path); DockPanel.SetDock(remove, Dock.Right); row.Children.Add(remove);
            var text = new StackPanel(); text.Children.Add(Kit.Label(s.Path).With(t => t.ToolTip = s.Path)); if (walk.Offline.Contains(s.Path)) text.Children.Add(Kit.Bad("Cannot be reached now. Its fonts come back when the drive is connected."));
            if (Directory.Exists(s.Path)) text.Children.Add(Kit.Check("Include subfolders", s.Recursive, on => { Model.Library.AddSource(s.Path, on); _ = Model.Indexer.ReconcileAsync(); }));
            row.Children.Add(text); sources.Children.Add(row);
        }
        var add = new WrapPanel(); add.Children.Add(Kit.Button("Add folder", () => { var d = new OpenFolderDialog { Title = "Add a folder of fonts", Multiselect = true }; if (d.ShowDialog(Palette) == true) Model.AddSources(d.FolderNames); }, "Primary").Pad(0, 0, 6, 0)); var files = Kit.Button("Add files", () => { var d = new OpenFileDialog { Title = "Add font files", Multiselect = true, Filter = "Fonts|*.ttf;*.otf;*.ttc;*.otc|All files|*.*" }; if (d.ShowDialog(Palette) == true) Model.AddSources(d.FileNames); }); files.MinHeight = 32; add.Children.Add(files); sources.Children.Add(add);
        _body.Children.Add(new Section("Folders and files", sources, true));

        var reviews = Model.Library.Reviews();
        if (reviews.Count > 0)
        {
            var box = new StackPanel { Margin = new Thickness(Kit.Gutter, 0, Kit.Gutter, 8) };
            foreach (var r in reviews)
            {
                box.Children.Add(Kit.Label(r.Family)); box.Children.Add(Kit.Quiet($"{r.Path}\nThis file was replaced by a different version. Do your tags, favorites and saved choices belong to the new one?").Wrapped().Pad(0, 2, 0, 6));
                var acts = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) }; acts.Children.Add(Kit.Button("Move them to the new version", () => Model.Library.Resolve(r, true)).Pad(0, 0, 6, 6)); acts.Children.Add(Kit.Button("Keep them with the old one", () => Model.Library.Resolve(r, false))); box.Children.Add(acts);
            }
            _body.Children.Add(new Section($"Replaced files ({reviews.Count})", box, true));
        }
        Paths("Archives", walk.Archives, "Extract these first. Font Finder does not open archives by itself.", "Show");
        Problems();
        Paths("Unsupported formats", walk.Unsupported, "Windows can no longer draw these older or web formats, or they are not font files it accepts.", "Show");
        Paths("Online-only files", walk.OnlineOnly, "Skipped, so nothing is downloaded. Make them available offline to include them.", "Show");
        Paths("Folders that could not be read", walk.Unreadable, "Windows did not allow access.", null);
    }

    private void Problems()
    {
        var problems = Model.Catalog.Problems; if (problems.Count == 0) return;
        var box = new StackPanel { Margin = new Thickness(Kit.Gutter, 0, 8, 8) }; box.Children.Add(Kit.Button("Try these again", () => _ = Model.Indexer.ReconcileAsync(true)).With(b => b.HorizontalAlignment = HorizontalAlignment.Left).Pad(0, 0, 0, 8));
        foreach (var (path, error) in problems.Take(100)) { box.Children.Add(Kit.Label(Path.GetFileName(path)).With(t => t.ToolTip = path)); box.Children.Add(Kit.Quiet(error).Wrapped().Pad(0, 0, 0, 6)); }
        _body.Children.Add(new Section($"Files that could not be used ({problems.Count})", box, false));
    }

    private void Paths(string title, List<string> paths, string note, string? action)
    {
        if (paths.Count == 0) return;
        var box = new StackPanel { Margin = new Thickness(Kit.Gutter, 0, 8, 8) }; box.Children.Add(Kit.Quiet(note).Wrapped().Pad(0, 0, 8, 6));
        foreach (var p in paths.Take(100)) { var row = new DockPanel(); if (action is not null) { var b = Kit.Button(action, () => Native.Reveal(p), "Plain").Named($"{action} {Path.GetFileName(p)}"); DockPanel.SetDock(b, Dock.Right); row.Children.Add(b); } row.Children.Add(Kit.Label(Path.GetFileName(p)).With(t => { t.ToolTip = p; t.VerticalAlignment = VerticalAlignment.Center; })); box.Children.Add(row); }
        if (paths.Count > 100) box.Children.Add(Kit.Quiet($"and {paths.Count - 100:N0} more"));
        _body.Children.Add(new Section($"{title} ({paths.Count:N0})", box, title == "Archives"));
    }
}

public sealed class SettingsSheet : Sheet
{
    private readonly StackPanel _body = new() { Margin = new Thickness(Kit.Gutter, 12, Kit.Gutter, 16) };
    public override string Title => "Settings";
    public SettingsSheet(AppModel model, PaletteWindow window) : base(model, window) { Content = Scroller(_body); Build(); }

    private void Build()
    {
        _body.Children.Clear();
        void Head(string t) => _body.Children.Add(Kit.Heading(t).Pad(0, _body.Children.Count == 0 ? 0 : 16, 0, 6));
        Head("Appearance"); _body.Children.Add(Kit.Choices("Theme", [("Match Windows", "System"), ("Light", "Light"), ("Dark", "Dark")], Theme.Choice, t => { Model.Library.Set("theme", t); Palette.ApplyTheme(); }));

        Head("Shortcut to show and hide"); var problem = Kit.Bad(Palette.ShortcutProblem ?? "").Wrapped(); problem.Tagged("Shortcut problem"); problem.Show(Palette.ShortcutProblem is not null);
        var box = new TextBox { Text = Palette.Shortcut.ToString(), IsReadOnly = true, IsReadOnlyCaretVisible = false }.Named("Shortcut. Press the new keys here").Tagged("Shortcut");
        box.GotKeyboardFocus += (_, _) => { Palette.SuspendShortcut(true); box.Text = "Press the new keys"; }; box.LostKeyboardFocus += (_, _) => { Palette.SuspendShortcut(false); box.Text = Palette.Shortcut.ToString(); Report(); };
        box.PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key; if (key is Key.Tab && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift || key == Key.Escape) return;
            e.Handled = true; if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            var s = new Shortcut(Keyboard.Modifiers | (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin) ? ModifierKeys.Windows : 0), key);
            if (!s.IsUsable) { problem.Text = "Use Ctrl, Alt or Win together with another key."; problem.Show(true); return; }
            Palette.SetShortcut(s); box.Text = Palette.Shortcut.ToString(); Report(); 
        };
        void Report() { problem.Text = Palette.ShortcutProblem ?? ""; problem.Show(Palette.ShortcutProblem is not null); }
        _body.Children.Add(box); _body.Children.Add(problem.Pad(0, 4, 0, 0));
        _body.Children.Add(Kit.Quiet("The window opens without taking the cursor out of your design app. Click the text field when you want to type.").Wrapped().Pad(0, 4, 0, 4));
        _body.Children.Add(Kit.Check("Put the cursor in the text field when the shortcut shows the window", Model.Library.Get("focus") == "1", on => Model.Library.Set("focus", on ? "1" : "0")));

        Head("Backup"); _body.Children.Add(Kit.Quiet("Saves folders, tags, favorites, corrections, projects, filter sets and license notes. Font files are never included.").Wrapped().Pad(0, 0, 0, 6));
        var row = new WrapPanel(); row.Children.Add(Kit.Button("Save a backup", Export).Pad(0, 0, 6, 0)); row.Children.Add(Kit.Button("Restore a backup", Import)); _body.Children.Add(row);

        Head("Font Finder"); _body.Children.Add(Kit.Quiet($"Version {typeof(SettingsSheet).Assembly.GetName().Version?.ToString(3)}. It uses only the fonts on this PC, works offline and has no account.\nData folder: {Model.Folder}").Wrapped().Pad(0, 0, 0, 6));
        var last = new WrapPanel(); last.Children.Add(Kit.Button("Open data folder", () => Native.Reveal(Path.Combine(Model.Folder, "library.db"))).Pad(0, 0, 6, 0)); last.Children.Add(Kit.Button("Quit Font Finder", Palette.Quit)); _body.Children.Add(last);
    }

    private void Export()
    {
        var d = new SaveFileDialog { Title = "Save a backup", FileName = $"Font Finder backup {DateTime.Now:yyyy-MM-dd}.json", Filter = "Font Finder backup|*.json" }; if (d.ShowDialog(Palette) != true) return;
        try { Model.Library.Export(d.FileName); Model.Say("Backup saved", "Show", () => Native.Reveal(d.FileName)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Model.Say("The backup was not saved: " + e.Message); }
    }

    private void Import()
    {
        var d = new OpenFileDialog { Title = "Restore a backup", Filter = "Font Finder backup|*.json" }; if (d.ShowDialog(Palette) != true) return;
        try { var n = Model.Library.Import(d.FileName); Model.Say(n == 0 ? "Everything in this backup is already here." : $"Restored {Words.Count(n, "entry", "entries")}. Nothing you had was replaced."); _ = Model.Indexer.ReconcileAsync(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or InvalidCastException or KeyNotFoundException or InvalidOperationException or FormatException) { Model.Say("This backup could not be read. Your library is unchanged."); }
    }
}
