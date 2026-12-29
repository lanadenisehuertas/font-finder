using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using FontFinder.App.Model;
using FontFinder.App.Render;
using FontFinder.Core.Library;
using FontFinder.Core.Type;

namespace FontFinder.App.Ui;

/// <summary>Saved choices and their exact settings, turned back into something that can be shown and edited.</summary>
public static class Saved
{
    public static Choice Make(AppModel m, Pick p, long project, string name, string note, string license, bool keepText)
    {
        var face = m.Catalog.Faces[p.Face]; var spec = m.Spec(p, Theme.InkArgb);
        return new Choice
        {
            Project = project, Name = name, Face = p.Face, Family = p.Family, Style = p.Style, PostScript = face.Info.PostScript, Path = face.Paths[0], Note = note, License = license, Text = keepText && !m.IsPlaceholder ? spec.Text : null,
            Axes = m.ExactAxes(p, face)?.ToDictionary() ?? [], Spec = spec with { Foreground = p.Own.Foreground ?? m.Sample.Foreground ?? 0, Background = p.Own.Background ?? m.Sample.Background ?? 0 },
        };
    }

    public static Pick Open(Choice c) => new()
    {
        Face = c.Face, Family = c.Family, Style = c.Style, Axes = c.Axes.Count > 0 ? c.Axes : null, Custom = c.Style.StartsWith("Custom"), Features = c.Spec.Features,
        Own = new Overrides
        {
            Text = c.Text, SizePx = c.Spec.SizePx, Tracking = c.Spec.Tracking, LineHeight = c.Spec.LineHeight, Align = c.Spec.Align, Case = c.Spec.Case, Wrap = c.Spec.Width > 0, Width = c.Spec.Target > 0 ? c.Spec.Target : c.Spec.Width > 0 ? c.Spec.Width : null,
            Foreground = c.Spec.Foreground != 0 ? c.Spec.Foreground : null, Background = c.Spec.Background != 0 ? c.Spec.Background : null,
        },
    };
}

/// <summary>Saves one or more picks into a project.</summary>
public sealed class SaveSheet : Sheet
{
    private readonly List<(Pick Pick, TextBox Name, TextBox Note)> _rows = []; private long _project; private readonly TextBox _new; private readonly WrapPanel _projects = new(); private readonly CheckBox _text;
    public override string Title => "Save to a project";

    public SaveSheet(AppModel model, PaletteWindow window, IReadOnlyList<Pick> picks) : base(model, window)
    {
        var box = new StackPanel { Margin = new Thickness(Kit.Gutter, 12, Kit.Gutter, 12) };
        box.Children.Add(Kit.Heading("Project").Pad(0, 0, 0, 6)); box.Children.Add(_projects);
        _new = new TextBox { Tag = "New project or client" }.Named("New project name"); _new.TextChanged += (_, _) => { if (_new.Text.Length > 0) Choose(0); }; box.Children.Add(_new.Pad(0, 0, 0, 14));
        foreach (var p in picks)
        {
            box.Children.Add(Kit.Label(p.Title).With(t => t.FontWeight = FontWeights.SemiBold).Pad(0, 0, 0, 2));
            box.Children.Add(Kit.Quiet($"{Kit.Number(p.Own.SizePx ?? model.Sample.SizePx)} px{(model.Catalog.Faces.TryGetValue(p.Face, out var f) && model.ExactAxes(p, f) is { } a ? " · " + Pick.AxisText(a) : "")}").Wrapped().Pad(0, 0, 0, 4));
            var name = new TextBox { Tag = "What it is for, such as Headline" }.Named("Name of this choice: " + p.Title); var note = new TextBox { Tag = "Note" }.Named("Note: " + p.Title);
            box.Children.Add(name.Pad(0, 0, 0, 4)); box.Children.Add(note.Pad(0, 0, 0, 14)); _rows.Add((p, name, note));
        }
        _text = Kit.Check("Save the sample text too", false, _ => { }); _text.IsEnabled = !model.IsPlaceholder; box.Children.Add(_text);
        box.Children.Add(Kit.Quiet("Your text is never written to disk unless you tick this.").Wrapped().Pad(24, 0, 0, 0));
        var save = Kit.Button("Save", Save, "Primary", "Save choices"); var foot = new DockPanel { Margin = new Thickness(Kit.Gutter, 8, Kit.Gutter, 8) }; save.HorizontalAlignment = HorizontalAlignment.Right; foot.Children.Add(save);
        var root = new DockPanel(); DockPanel.SetDock(foot, Dock.Bottom); var line = Kit.Hairline(); DockPanel.SetDock(line, Dock.Bottom); root.Children.Add(foot); root.Children.Add(line); root.Children.Add(Scroller(box)); Content = root;
        foreach (var p in model.Library.Projects()) { var b = Kit.Toggle(p.Name, false, _ => { _new.Text = ""; Choose(p.Id); }, "Project " + p.Name); b.Tag = p.Id; b.Margin = new Thickness(0, 0, 6, 6); _projects.Children.Add(b); }
        if (long.TryParse(model.Library.Get("project"), out var last)) Choose(last);
    }

    private void Choose(long id) { _project = id; foreach (ToggleButton b in _projects.Children) b.IsChecked = (long)b.Tag == id; if (_projects.Children.Cast<ToggleButton>().All(b => b.IsChecked != true)) _project = 0; }

    private void Save()
    {
        if (_project == 0 && _new.Text.Trim().Length == 0) { Model.Say("Choose a project or type a name for a new one."); _new.Focus(); return; }
        try
        {
            if (_project == 0) _project = Model.Library.AddProject(_new.Text);
            foreach (var (p, name, note) in _rows) Model.Library.AddChoice(Saved.Make(Model, p, _project, name.Text.Trim() is { Length: > 0 } n ? n : p.Title, note.Text.Trim(), Model.Library.License(p.Face.Hash) ?? "", _text.IsChecked == true));
            Model.Library.Set("project", _project.ToString());
        }
        catch (Microsoft.Data.Sqlite.SqliteException e) { Model.Say($"Nothing was saved: {e.Message}. Check the free space on your disk, then try again."); return; }
        var project = Model.Library.Projects().First(x => x.Id == _project);
        Palette.Back(); Model.Say($"Saved to {project.Name}", "Open project", () => Palette.Open(new ProjectSheet(Model, Palette, project.Id)));
    }
}

public sealed class ProjectsSheet : Sheet
{
    private readonly StackPanel _body = new();
    public override string Title => "Projects";
    public ProjectsSheet(AppModel model, PaletteWindow window) : base(model, window) { Content = Scroller(_body); Build(); }
    public override void Opened() { Model.Library.Changed += Build; }
    public override void Closed() => Model.Library.Changed -= Build;

    private void Build()
    {
        _body.Children.Clear(); var projects = Model.Library.Projects(); var choices = Model.Library.Choices().ToLookup(c => c.Project);
        var name = new TextBox { Tag = "New project or client" }.Named("New project name"); var add = Kit.Button("Add", () => { if (name.Text.Trim().Length > 0) Palette.Open(new ProjectSheet(Model, Palette, Model.Library.AddProject(name.Text))); }); add.Margin = new Thickness(6, 0, 0, 0);
        name.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter && name.Text.Trim().Length > 0) { e.Handled = true; Palette.Open(new ProjectSheet(Model, Palette, Model.Library.AddProject(name.Text))); } };
        var row = new DockPanel { Margin = new Thickness(Kit.Gutter, 12, Kit.Gutter, 12) }; DockPanel.SetDock(add, Dock.Right); row.Children.Add(add); row.Children.Add(name); _body.Children.Add(row);
        if (projects.Count == 0) _body.Children.Add(Kit.Quiet("Projects keep the exact face, size, spacing, axes and features you chose, so you can come back to them. Save a style from its page or from a comparison.").Wrapped().Pad(Kit.Gutter, 0, Kit.Gutter, 0));
        foreach (var p in projects)
        {
            var b = Kit.Button("", () => Palette.Open(new ProjectSheet(Model, Palette, p.Id)), "Plain", "Project " + p.Name).Named($"{p.Name}, {Words.Count(choices[p.Id].Count(), "choice", "choices")}"); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(Kit.Gutter, 8, Kit.Gutter, 8);
            var d = new DockPanel(); var n = Kit.Quiet(Words.Count(choices[p.Id].Count(), "choice", "choices")); DockPanel.SetDock(n, Dock.Right); d.Children.Add(n); d.Children.Add(Kit.Heading(p.Name)); b.Content = d; _body.Children.Add(Kit.Hairline()); _body.Children.Add(b);
        }
    }
}

/// <summary>One project with its named choices, drawn with their saved settings.</summary>
public sealed class ProjectSheet : Sheet
{
    private readonly long _id; private readonly StackPanel _body = new(); private Project _project;
    public override string Title => _project.Name;
    public ProjectSheet(AppModel model, PaletteWindow window, long id) : base(model, window) { _id = id; _project = model.Library.Projects().First(p => p.Id == id); Content = Scroller(_body); Build(); }
    public override void Opened() { Model.Library.Changed += Build; Model.CatalogChanged += Build; }
    public override void Closed() { Model.Library.Changed -= Build; Model.CatalogChanged -= Build; }

    private void Build()
    {
        if (Model.Library.Projects().FirstOrDefault(p => p.Id == _id) is not { } project) return;
        _project = project; _body.Children.Clear(); var choices = Model.Library.Choices(_id);
        var head = new StackPanel { Margin = new Thickness(Kit.Gutter, 12, Kit.Gutter, 12) };
        head.Children.Add(Kit.Quiet("Project name").Pad(0, 0, 0, 2)); head.Children.Add(Kit.Field("Project name", project.Name, s => { if (s.Trim().Length > 0) Model.Library.UpdateProject(_project with { Name = s.Trim() }); }).Pad(0, 0, 0, 8));
        head.Children.Add(Kit.Quiet("Notes").Pad(0, 0, 0, 2)); var notes = Kit.Field("Project notes", project.Notes, s => Model.Library.UpdateProject(_project with { Notes = s })); notes.AcceptsReturn = true; notes.TextWrapping = TextWrapping.Wrap; notes.MaxHeight = 120; head.Children.Add(notes.Pad(0, 0, 0, 8));
        var acts = new WrapPanel(); acts.Children.Add(Kit.Button("Compare these", () => { Model.Add([.. choices.Where(c => Model.Catalog.Faces.ContainsKey(c.Face)).Select(Saved.Open)]); Palette.Open(new CompareSheet(Model, Palette)); }).With(b => b.IsEnabled = choices.Count > 0).Pad(0, 0, 6, 0));
        acts.Children.Add(Kit.Button("Delete project", () => { Model.Library.DeleteProject(_id); Palette.Back(); Model.SayUndo(); }, "Plain")); head.Children.Add(acts); _body.Children.Add(head);
        if (choices.Count == 0) _body.Children.Add(Kit.Quiet("Nothing saved here yet. Open a font and choose Save to a project.").Wrapped().Pad(Kit.Gutter, 0, Kit.Gutter, 0));
        foreach (var c in choices) Card(c);
    }

    private void Card(Choice c)
    {
        var pick = Saved.Open(c); var known = Model.Catalog.Faces.TryGetValue(c.Face, out var face); var here = known && face!.Status != FontStatus.Unavailable;
        var head = new DockPanel { Margin = new Thickness(Kit.Gutter, 8, 8, 0) }; var remove = Kit.Button("Remove", () => { Model.Library.DeleteChoice(c.Id); Model.SayUndo(); }, "Plain").Named("Remove " + c.Name); DockPanel.SetDock(remove, Dock.Right); head.Children.Add(remove);
        if (here) { var open = Kit.Button("Open", () => Palette.Open(new InspectorSheet(Model, Palette, pick)), "Plain").Named("Open " + c.Name); DockPanel.SetDock(open, Dock.Right); head.Children.Add(open); var copy = Kit.Button("Copy name", () => Palette.Copy(c.Family, "family name"), "Plain").Named("Copy family name " + c.Family); DockPanel.SetDock(copy, Dock.Right); head.Children.Add(copy); }
        head.Children.Add(Kit.Heading(c.Name).With(t => t.VerticalAlignment = VerticalAlignment.Center)); _body.Children.Add(Kit.Hairline()); _body.Children.Add(head);
        _body.Children.Add(Kit.Quiet($"{c.Family} · {c.Style}").Wrapped().Pad(Kit.Gutter, 0, Kit.Gutter, 2));
        if (here)
        {
            var bad = Kit.Bad(); bad.Margin = new Thickness(Kit.Gutter, 0, Kit.Gutter, 0); bad.Show(false);
            var view = new SpecimenView(Model) { FitsHeight = true, MaxHeight = 300, Margin = new Thickness(Kit.Gutter, 0, 0, 0), Line = c.Spec.Target, Fill = pick.Own.Background, Source = (w, s) => Specimens.ForDetail(Model, pick, face!, w, 600, s) };
            view.Drawn += r => { bad.Text = Specimens.Problems(Model, pick, r); bad.Show(bad.Text.Length > 0); }; _body.Children.Add(view); _body.Children.Add(bad);
        }
        else _body.Children.Add(Kit.Bad($"The font is not available now. Last seen at {c.Path}. The choice is kept and works again when the file returns.").Wrapped().Pad(Kit.Gutter, 4, Kit.Gutter, 4));
        var facts = new List<string> { $"{Kit.Number(c.Spec.SizePx)} px", $"tracking {Kit.Number(c.Spec.Tracking)}" }; if (c.Spec.LineHeight > 0) facts.Add($"line height {Kit.Number(c.Spec.LineHeight)}"); if (c.Axes.Count > 0) facts.Add(Pick.AxisText(c.Axes)); if (c.Spec.Features.Count > 0) facts.Add(string.Join(", ", c.Spec.Features.Select(f => $"{f.Key} {(f.Value == 0 ? "off" : "on")}"))); if (c.Text is null) facts.Add("sample text not saved");
        _body.Children.Add(Kit.Quiet(string.Join(" · ", facts)).Wrapped().Pad(Kit.Gutter, 4, Kit.Gutter, 4).Tagged("Saved settings " + c.Name));
        var note = Kit.Field("Note for " + c.Name, c.Note, s => Model.Library.UpdateChoice(c with { Note = s }), "Note"); var license = Kit.Field("License note for " + c.Name, c.License, s => Model.Library.UpdateChoice(c with { License = s }), "License: Unknown");
        _body.Children.Add(note.Pad(Kit.Gutter, 0, Kit.Gutter, 4)); _body.Children.Add(license.Pad(Kit.Gutter, 0, Kit.Gutter, 12));
    }
}
