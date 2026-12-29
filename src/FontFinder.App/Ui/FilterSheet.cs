using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using FontFinder.App.Model;
using FontFinder.Core.Classify;
using FontFinder.Core.Search;

namespace FontFinder.App.Ui;

/// <summary>Every filter with the number of families it would leave.</summary>
public sealed class FilterSheet : Sheet
{
    private readonly StackPanel _body = new(); private readonly Button _done; private readonly List<(Filter Filter, ToggleButton Chip)> _chips = [];
    private readonly TextBox _name; private readonly WrapPanel _saved = new(); private CancellationTokenSource _count = new();
    public override string Title => "Filters";

    public static string Label(Filter f) => f.Group switch { Group.Folder => Path.GetFileName(f.Value.TrimEnd('\\')) is { Length: > 0 } n ? n : f.Value, Group.Project => "Project: " + f.Value, _ => f.Value };

    public FilterSheet(AppModel model, PaletteWindow window) : base(model, window)
    {
        _done = Kit.Button("Show fonts", () => Palette.Back(), "Primary", "Show fonts");
        _name = Kit.Field("Name for this filter set", "", _ => { }, "Name this set");
        var foot = new DockPanel { Margin = new Thickness(Kit.Gutter, 8, Kit.Gutter, 8) }; DockPanel.SetDock(_done, Dock.Right); foot.Children.Add(_done);
        foot.Children.Add(Kit.Button("Reset", () => { Palette.List.Reset(); }, "Plain").With(b => b.HorizontalAlignment = HorizontalAlignment.Left));
        var root = new DockPanel(); DockPanel.SetDock(foot, Dock.Bottom); var line = Kit.Hairline(); DockPanel.SetDock(line, Dock.Bottom); root.Children.Add(foot); root.Children.Add(line); root.Children.Add(Scroller(_body)); Content = root;
        Build();
    }

    public override void Opened() { Model.ResultsChanged += Refresh; Model.CatalogChanged += Build; Refresh(); }
    public override void Closed() { Model.ResultsChanged -= Refresh; Model.CatalogChanged -= Build; _count.Cancel(); }

    private void Build()
    {
        _body.Children.Clear(); _chips.Clear();
        var c = Model.Catalog; var faces = c.Faces.Values;
        var tags = Model.Library.Tags().Values.SelectMany(t => t).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(t => t).ToList();
        Add("Form", true, F(Group.Form, Forms.All), "Broad shape. Some are guesses: open a font to see why, or to correct it.");
        Add("Weight", true, F(Group.Weight, FilterEngine.Weights.Select(w => w.Name)), extra: Kit.Check("Also show the nearest weight when a family has no exact one", Model.Sample.NearestWeight, on => Model.SetSample(s => s with { NearestWeight = on })));
        Add("Width and slant", true, [.. F(Group.Width, FilterEngine.Widths.Select(w => w.Name)), .. F(Group.Slant, FilterEngine.Slants)]);
        Add("Whole family", true, F(Group.FamilyWide, ["Has true italic", "Has regular and bold"]), "These check the whole family. The style in the list may be a different one.");
        Add("Use and mood", true, F(Group.Mood, FilterEngine.Moods.Concat(tags).Distinct(StringComparer.OrdinalIgnoreCase)), "Suggested for known families, plus your own tags.");
        Add("Library", true, [.. F(Group.Status, ["Installed", "Preview only", "Unavailable"]), .. F(Group.Collection, FilterEngine.Collections)]);
        var projects = Model.Library.Projects(); if (projects.Count > 0) Add("Projects", true, F(Group.Project, projects.Select(p => p.Name)));
        Add("Finer shape", false, F(Group.Detail, faces.SelectMany(f => f.Info.FineTags).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(t => t)));
        Add("Construction", false, [.. F(Group.Variable, ["Variable", "Static"]), .. F(Group.Spacing, ["Monospaced"]), .. F(Group.OpticalSize, ["Optical sizes"]), .. F(Group.Color, ["Color"])]);
        Add("OpenType features and figures", false, [.. F(Group.Feature, FilterEngine.Features.Select(f => f.Value)), .. F(Group.Numerals, FilterEngine.Numerals.Select(n => n.Value))]);
        Add("Scripts", false, F(Group.Script, faces.SelectMany(f => f.Info.Scripts).Distinct().OrderBy(s => s)), "These fonts have the main letters. Some languages need more, so check with your own text.");
        var sources = Model.Library.Sources(); if (sources.Count > 0) Add("Folder", false, F(Group.Folder, sources.Select(s => s.Path)));
        var foundries = faces.Where(f => f.Info.Foundry.Length > 0).GroupBy(f => f.Info.Foundry, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Select(f => f.Family).Distinct().Count()).Take(24).Select(g => g.Key);
        Add("Foundry", false, F(Group.Foundry, foundries), "The largest ones. Type any foundry into Find a font.");

        var save = new DockPanel { Margin = new Thickness(0, 0, 0, 6) }; var add = Kit.Button("Save", () => { if (_name.Text.Trim().Length > 0 && Model.Filters.Count > 0) { Model.Library.SaveFilter(_name.Text, string.Join('\n', Model.Filters)); _name.Text = ""; } else Model.Say(Model.Filters.Count == 0 ? "Choose at least one filter first." : "Give the set a name first."); }); add.Margin = new Thickness(6, 0, 0, 0);
        if (save.Children.Count == 0) { (_name.Parent as Panel)?.Children.Remove(_name); (_saved.Parent as Panel)?.Children.Remove(_saved); DockPanel.SetDock(add, Dock.Right); save.Children.Add(add); save.Children.Add(_name); }
        _saved.Children.Clear();
        foreach (var (name, value) in Model.Library.SavedFilters())
        {
            var pair = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 6, 6) };
            pair.Children.Add(Kit.Button(name, () => Model.SetFilters(value.Split('\n').Select(Filter.Parse).OfType<Filter>())).Named("Use saved filters " + name));
            pair.Children.Add(Kit.IconButton("M5,5 L11,11 M11,5 L5,11", "Delete saved filters " + name, () => { Model.Library.DeleteFilter(name); Model.Say($"Deleted “{name}”", "Undo", () => Model.Library.SaveFilter(name, value)); }));
            _saved.Children.Add(pair);
        }
        var box = new StackPanel { Margin = new Thickness(Kit.Gutter, 0, Kit.Gutter, 8) }; box.Children.Add(_saved); box.Children.Add(save); _body.Children.Add(new Section("Saved sets", box, true));
        Refresh();
    }

    private static List<Filter> F(Group g, IEnumerable<string> values) => [.. values.Select(v => new Filter(g, v))];

    private void Add(string title, bool open, List<Filter> filters, string? note = null, UIElement? extra = null)
    {
        if (filters.Count == 0) return;
        var box = new StackPanel { Margin = new Thickness(Kit.Gutter, 0, 10, 8) }; var wrap = new WrapPanel().Named(title);
        foreach (var f in filters)
        {
            var chip = Kit.Toggle(Label(f), Model.Filters.Contains(f), _ => Model.Toggle(f), "Filter " + f.Value); chip.Margin = new Thickness(0, 0, 6, 6); chip.ToolTip = f.Group == Group.Folder ? f.Value : null;
            _chips.Add((f, chip)); wrap.Children.Add(chip);
        }
        if (note is not null) box.Children.Add(Kit.Quiet(note).Wrapped().Pad(0, 0, 0, 6));
        box.Children.Add(wrap); if (extra is not null) box.Children.Add(extra);
        open |= filters.Any(Model.Filters.Contains);
        _body.Children.Add(new Section(title, box, _remembered.GetValueOrDefault(title, open), on => _remembered[title] = on));
    }
    private static readonly Dictionary<string, bool> _remembered = [];

    private async void Refresh()
    {
        _done.Content = $"Show {Words.Count(Model.Matches.Count, "family", "families")}";
        foreach (var (f, chip) in _chips) chip.IsChecked = Model.Filters.Contains(f);
        _count.Cancel(); var mine = _count = new CancellationTokenSource();
        try
        {
            var counts = await Model.CountAsync([.. _chips.Select(c => c.Filter)], mine.Token);
            if (mine.IsCancellationRequested) return;
            foreach (var (f, chip) in _chips)
            {
                var n = counts.GetValueOrDefault(f);
                chip.Content = $"{Label(f)}  {n:N0}"; chip.Named($"{Label(f)}, {Words.Count(n, "family", "families")}"); chip.IsEnabled = n > 0 || chip.IsChecked == true;
            }
        }
        catch (OperationCanceledException) { }
    }
}

/// <summary>Tags for one or many families at once.</summary>
public sealed class TagSheet : Sheet
{
    private readonly IReadOnlyList<Row> _rows; private readonly WrapPanel _tags = new(); private readonly TextBox _new = new TextBox { Tag = "New tag" }.Named("New tag");
    public override string Title => _rows.Count == 1 ? $"Tags for {_rows[0].Family.Name}" : $"Tags for {_rows.Count} families";

    public TagSheet(AppModel model, PaletteWindow window, IReadOnlyList<Row> rows) : base(model, window)
    {
        _rows = [.. rows.DistinctBy(r => r.Family.Name)];
        var box = new StackPanel { Margin = new Thickness(Kit.Gutter, 12, Kit.Gutter, 12) };
        var add = Kit.Button("Add tag", Add, "Primary"); var line = new DockPanel { Margin = new Thickness(0, 0, 0, 12) }; add.Margin = new Thickness(6, 0, 0, 0); DockPanel.SetDock(add, Dock.Right); line.Children.Add(add); line.Children.Add(_new);
        _new.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { Add(); e.Handled = true; } };
        box.Children.Add(line); box.Children.Add(Kit.Quiet("Pick a tag to add it to every selected family, or to take it off again. A tag stays with its font file when you move or rename the file.").Wrapped().Pad(0, 0, 0, 10)); box.Children.Add(_tags);
        Content = Scroller(box); Build();
    }

    public override void Opened() { Model.CatalogChanged += Build; _new.Focus(); }
    public override void Closed() => Model.CatalogChanged -= Build;
    private FontFinder.Core.Library.FaceId[] Faces => [.. _rows.SelectMany(r => r.Family.Faces).Select(f => f.Id)];
    private void Add() { if (_new.Text.Trim() is { Length: > 0 } t) { Model.Library.SetTag(Faces, t, true); Model.SayUndo(); _new.Text = ""; } }

    private void Build()
    {
        _tags.Children.Clear(); var all = Model.Library.Tags(); var faces = Faces;
        foreach (var t in FilterEngine.Moods.Concat(all.Values.SelectMany(x => x)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var with = faces.Count(f => all.GetValueOrDefault(f)?.Contains(t) == true);
            var chip = Kit.Toggle(with > 0 && with < faces.Length ? t + " (some)" : t, with == faces.Length, on => { Model.Library.SetTag(faces, t, on); Model.SayUndo(); }, "Tag " + t); chip.Margin = new Thickness(0, 0, 6, 6); _tags.Children.Add(chip);
        }
    }
}
