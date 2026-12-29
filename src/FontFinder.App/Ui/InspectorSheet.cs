using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using FontFinder.App.Model;
using FontFinder.App.Render;
using FontFinder.Core.Classify;
using FontFinder.Core.Fonts;
using FontFinder.Core.Library;
using FontFinder.Core.Search;
using FontFinder.Core.Type;

namespace FontFinder.App.Ui;

/// <summary>One exact style: real styles, axes, features, coverage, facts and what to do with it.</summary>
public sealed class InspectorSheet : Sheet
{
    private Pick _pick; private CatalogFace _face; private readonly Action<Pick>? _replace; private string _from;
    private readonly SpecimenView _big; private readonly TextBlock _title = Kit.Heading(), _bad = Kit.Bad().Wrapped(), _room = Kit.Quiet(), _good = Kit.Quiet().Wrapped(), _own = Kit.Quiet().Wrapped();
    private readonly StackPanel _body = new(); private readonly Button _shortlist; private readonly StackPanel _axes = new(), _features = new(); private readonly WrapPanel _styles = new();
    private readonly Dictionary<string, NumberRow> _axisRows = []; private List<(string Tag, TextBlock Note)> _featureNotes = []; private CancellationTokenSource _probe = new();
    public override string Title => _face.Family.Name;
    public Pick Current => _pick;

    public InspectorSheet(AppModel model, PaletteWindow window, Pick pick, Action<Pick>? replace = null) : base(model, window)
    {
        (_pick, _replace, _from) = (pick, replace, pick.Custom ? "" : pick.Style);
        _face = model.Catalog.Faces.TryGetValue(pick.Face, out var f) ? f : throw new InvalidOperationException("The font is not in the catalog.");
        model.Library.Tried(pick.Face);
        _big = new SpecimenView(model) { FitsHeight = true, Margin = new Thickness(Kit.Gutter, 0, 0, 0), Source = (w, s) => Specimens.ForDetail(Model, _pick, _face, w, 2600, s) };
        _big.Drawn += _ => Say();
        _shortlist = Kit.Button("", Shortlist, id: "Shortlist this style"); _shortlist.MinHeight = 32;

        var stage = new ScrollViewer { Content = _big, MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = false, Margin = new Thickness(0, 6, 0, 6) };
        var facts = new StackPanel { Margin = new Thickness(Kit.Gutter, 8, Kit.Gutter, 8) }; foreach (var t in (TextBlock[])[_title, _bad, _room, _good, _own]) { t.Margin = new Thickness(0, 0, 0, 2); facts.Children.Add(t); }
        System.Windows.Automation.AutomationProperties.SetLiveSetting(_bad, System.Windows.Automation.AutomationLiveSetting.Polite); _bad.Tagged("Problems"); _good.Tagged("Coverage"); _title.Tagged("Style");
        _title.TextTrimming = TextTrimming.None; _title.TextWrapping = TextWrapping.Wrap;
        var top = new StackPanel(); top.Children.Add(stage); top.Children.Add(Kit.Hairline()); top.Children.Add(facts);

        var copy = Kit.Button("Copy family name", () => Palette.Copy(_face.Info.Family, "family name"), "Primary", "Copy family name"); var more = Kit.IconButton(Kit.More, "More actions", More, "More actions"); more.Height = 32;
        var foot = new DockPanel { Margin = new Thickness(Kit.Gutter, 8, 8, 8) }; DockPanel.SetDock(more, Dock.Right); DockPanel.SetDock(copy, Dock.Right); _shortlist.HorizontalAlignment = HorizontalAlignment.Left; foot.Children.Add(more); foot.Children.Add(copy); foot.Children.Add(_shortlist); _more = more;
        var root = new DockPanel(); DockPanel.SetDock(foot, Dock.Bottom); var line = Kit.Hairline(); DockPanel.SetDock(line, Dock.Bottom); DockPanel.SetDock(top, Dock.Top); root.Children.Add(foot); root.Children.Add(line); root.Children.Add(top); root.Children.Add(Scroller(_body)); Content = root;
        Build();
    }
    private readonly Button _more;

    public override void Opened() { Model.SampleChanged += OnSample; Model.ShortlistChanged += Marks; Model.CatalogChanged += OnCatalog; OnSample(); }
    public override void Closed() { Model.SampleChanged -= OnSample; Model.ShortlistChanged -= Marks; Model.CatalogChanged -= OnCatalog; _probe.Cancel(); }

    private void OnSample()
    {
        var s = Model.Sample; (_big.Zoom, _big.Line, _big.Fill) = (s.Zoom, Specimens.Limit(Model, _pick), _pick.Own.Background ?? s.Background); _big.Refresh();
        if (_pick.AutoOptical && _axisRows.TryGetValue("opsz", out var o) && Model.ExactAxes(_pick, _face) is { } a) o.Set(a["opsz"], false);
        Say(); Probe();
    }

    private void OnCatalog()
    {
        // A rescan may have replaced the file. The choice stays; only what is known about it changes.
        if (Model.Catalog.Faces.TryGetValue(_pick.Face, out var f)) { var tagsOnly = f.Info == _face.Info; _face = f; if (!tagsOnly) Build(); else Details(); _big.Refresh(); Say(); }
    }

    private void Set(Pick p, bool rebuildAxes = false)
    {
        var old = _pick; _pick = p;
        if (p.Face != old.Face && Model.Catalog.Faces.TryGetValue(p.Face, out var f)) { _face = f; Model.Library.Tried(p.Face); Build(); }
        else if (rebuildAxes) foreach (var (tag, row) in _axisRows) if (Model.ExactAxes(p, _face)?.TryGetValue(tag, out var v) == true) row.Set(v, false);
        _replace?.Invoke(p); Marks(); OnSample();
    }

    private void Say()
    {
        var r = _big.Result;
        _title.Text = _pick.Custom ? $"Custom{(_from.Length > 0 ? " · from " + _from : "")}" : _pick.Style;
        _bad.Text = r is null ? "" : Specimens.Problems(Model, _pick, r); _bad.Show(_bad.Text.Length > 0);
        // Takes the place of the warning, so the sliders below stay still under the pointer when the text starts to fit.
        var spare = r is null || r.Error is not null || r.Measure.LineWidths.Count == 0 ? -1 : Specimens.Limit(Model, _pick) - r.Measure.Width;
        _room.Text = spare >= 0 ? $"Fits, {Math.Floor(spare):N0} px to spare" : ""; _room.Show(spare >= 0 && _bad.Text.Length == 0);
        if (r is not null)
        {
            var parts = new List<string>();
            var own = Model.TextFor(_face).Own;
            if (own) parts.Add("This font has no matching letters, so its own characters are shown");
            else if (Model.IsPlaceholder) parts.Add("Placeholder text");
            else if (r.Error is null && r.Measure.Missing.Count == 0 && r.Measure.Uncertain.Count == 0) parts.Add("Every character is in this font");
            if (Specimens.Facts(Model, _pick, r) is { Length: > 0 } f) parts.Add(f);
            if (r.Image is { PixelHeight: >= 4000 }) parts.Add("only the first part of the text is drawn");
            parts.Add(Words.Status(_face));
            _good.Text = string.Join(" · ", parts);
        }
        else if (_face.Status == FontStatus.Unavailable) { _bad.Text = "The file is not reachable. The saved settings are kept until it returns."; _bad.Show(true); _good.Text = string.Join("\n", _face.Paths); }
        _own.Show(_pick.Own != Overrides.None); _own.Text = "This specimen has its own settings and does not follow the shared sample.";
    }

    private void Marks()
    {
        var on = Model.Shortlist.Any(x => x.Key == _pick.Key);
        _shortlist.Content = _replace is not null ? "Done" : on ? "Remove from shortlist" : "Shortlist"; _shortlist.Named(_shortlist.Content.ToString()!);
    }
    private void Shortlist() { if (_replace is not null) Palette.Back(); else if (Model.Shortlist.Any(x => x.Key == _pick.Key)) Model.Remove(_pick); else Model.Add(_pick); }

    // Page
    private void Build()
    {
        _body.Children.Clear(); _axisRows.Clear(); _axes.Children.Clear();
        var styles = _face.Family.Faces.SelectMany(f => Pick.Styles(f).Select(p => (Face: f, Pick: p))).ToList();
        _styles.Children.Clear(); _styles.Margin = new Thickness(Kit.Gutter, 0, 10, 6);
        foreach (var (f, p) in styles) { var b = Kit.Toggle(p.Style, false, _ => { _from = p.Style; Set(p with { Own = _pick.Own, Features = Keep(f) }, true); }, "Style " + p.Style); b.Tag = p.StyleKey; b.Margin = new Thickness(0, 0, 6, 6); _styles.Children.Add(b); }
        if (_face.Info.IsVariable) { BuildAxes(); _body.Children.Add(new Section("Axes", _axes, true)); }
        _body.Children.Add(new Section(Words.Count(styles.Count, "real style", "real styles"), _styles, styles.Count <= 24 || !_face.Info.IsVariable));
        BuildFeatures(); if (_features.Children.Count > 0) _body.Children.Add(new Section("OpenType features", _features, false, on => { if (on) Probe(true); }));
        _details = new StackPanel { Margin = new Thickness(Kit.Gutter, 0, Kit.Gutter, 12) }; Details();
        _body.Children.Add(new Section("About this font", _details, false));
        Highlight(); Marks(); Say();
    }
    private StackPanel? _details;

    private Dictionary<string, int> Keep(CatalogFace f) => _pick.Features.Where(x => f.Info.Features.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value);
    private void Highlight() { foreach (ToggleButton b in _styles.Children) b.IsChecked = (string)b.Tag == _pick.StyleKey; }

    private void BuildAxes()
    {
        var info = _face.Info; var now = Model.ExactAxes(_pick, _face) ?? FilterEngine.DefaultAxes(_face)!;
        foreach (var a in info.Axes.Where(a => !a.Hidden))
        {
            // Italic is a switch in practice; everything else moves freely between the font's own limits.
            if (a.Tag == "ital" && a.Min == 0 && a.Max == 1)
            {
                var c = Kit.Check(a.Name, now["ital"] >= 0.5, on => Move("ital", on ? 1 : 0)); c.Margin = new Thickness(Kit.Gutter, 0, 0, 0); _axes.Children.Add(c); continue;
            }
            var range = a.Max - a.Min; var row = new NumberRow(a.Name, a.Min, a.Max, now[a.Tag], range <= 2 ? 0.01 : range <= 30 ? 0.1 : 1, $"{a.Tag}, from {Kit.Number(a.Min)} to {Kit.Number(a.Max)}, default {Kit.Number(a.Default)}", ends: true);
            row.Changed += v => Move(a.Tag, v); _axisRows[a.Tag] = row;
            row.ContextMenu = new ContextMenu { Items = { Kit.Item($"Reset {a.Name}", () => { row.Set(a.Default, false); Move(a.Tag, a.Default); }) } };
            _axes.Children.Add(row);
            if (a.Tag == "opsz") { var auto = Kit.Check("Match optical size to the type size", _pick.AutoOptical, on => Set(_pick with { AutoOptical = on, Axes = Model.ExactAxes(_pick, _face) }, true)); auto.Margin = new Thickness(Kit.Gutter, 0, 0, 4); _auto = auto; _axes.Children.Add(auto); }
        }
        var hidden = info.Axes.Where(a => a.Hidden).Select(a => a.Tag).ToList();
        if (hidden.Count > 0) _axes.Children.Add(Kit.Quiet($"The designer marked {string.Join(", ", hidden)} as not meant for direct use.").Wrapped().Pad(Kit.Gutter, 2, Kit.Gutter, 4));
        var resets = new WrapPanel { Margin = new Thickness(Kit.Gutter, 2, 10, 8) };
        foreach (var a in info.Axes.Where(a => !a.Hidden)) { var b = Kit.Button("Reset " + a.Name.ToLowerInvariant(), () => { if (_axisRows.TryGetValue(a.Tag, out var r)) r.Set(a.Default, false); Move(a.Tag, a.Default); }); b.Margin = new Thickness(0, 0, 6, 6); resets.Children.Add(b); }
        resets.Children.Add(Kit.Button("Reset all", () => { _from = FilterEngine.DefaultLabel(_face); Set(Pick.From(_face, FilterEngine.DefaultAxes(_face), _from, false) with { Features = _pick.Features, Own = _pick.Own }, true); Highlight(); }).Pad(0, 0, 0, 6));
        _axes.Children.Add(resets);
    }
    private CheckBox? _auto;

    private void Move(string tag, double value)
    {
        var axes = new Dictionary<string, double>(Model.ExactAxes(_pick, _face) ?? FilterEngine.DefaultAxes(_face)!) { [tag] = value };
        var auto = _pick.AutoOptical && tag != "opsz"; if (_auto is not null) _auto.IsChecked = auto;
        // Landing exactly on a named style is that style again. Optical size alone does not make a style custom while it is automatic.
        var named = Pick.Styles(_face).FirstOrDefault(p => p.Axes is not null && p.Axes.All(a => auto && a.Key == "opsz" || Math.Abs(a.Value - axes[a.Key]) < 0.005));
        Set(named is null ? _pick with { Axes = axes, Custom = true, AutoOptical = auto, Style = "Custom · " + string.Join(", ", _face.Info.Axes.Where(a => !a.Hidden && !(auto && a.Tag == "opsz") && axes[a.Tag] != a.Default).Select(a => $"{a.Tag} {Kit.Number(axes[a.Tag])}")) }
            : named with { AutoOptical = auto, Axes = auto ? named.Axes : axes, Features = _pick.Features, Own = _pick.Own });
        if (named is not null) _from = named.Style; Highlight();
    }

    // Features
    private static readonly Dictionary<string, string> FeatureNames = new()
    {
        ["kern"] = "Kerning", ["liga"] = "Standard ligatures", ["dlig"] = "Discretionary ligatures", ["hlig"] = "Historical ligatures", ["calt"] = "Contextual alternates", ["salt"] = "Stylistic alternates", ["swsh"] = "Swashes", ["cswh"] = "Contextual swashes", ["titl"] = "Titling capitals",
        ["smcp"] = "Small caps", ["c2sc"] = "Capitals to small caps", ["pcap"] = "Petite caps", ["c2pc"] = "Capitals to petite caps", ["unic"] = "Unicase", ["case"] = "Case-sensitive forms", ["cpsp"] = "Capital spacing", ["frac"] = "Fractions", ["afrc"] = "Stacked fractions", ["ordn"] = "Ordinals", ["sups"] = "Superscript", ["subs"] = "Subscript", ["sinf"] = "Scientific inferiors",
        ["onum"] = "Oldstyle figures", ["lnum"] = "Lining figures", ["tnum"] = "Tabular figures", ["pnum"] = "Proportional figures", ["zero"] = "Slashed zero", ["hist"] = "Historical forms", ["ornm"] = "Ornaments", ["nalt"] = "Alternate annotation", ["size"] = "Optical size",
    };
    private static readonly HashSet<string> OnByDefault = ["kern", "liga", "calt"];
    // Shaping features that a script needs are listed nowhere, because switching them off would break the text.
    private static bool Offered(string t) => FeatureNames.ContainsKey(t) && t != "size" || t.Length == 4 && (t.StartsWith("ss") || t.StartsWith("cv")) && char.IsDigit(t[2]) && char.IsDigit(t[3]);

    private void BuildFeatures()
    {
        _features.Children.Clear(); _featureNotes = [];
        foreach (var tag in _face.Info.Features.Where(Offered).Distinct().OrderBy(t => !OnByDefault.Contains(t)).ThenBy(t => !FeatureNames.ContainsKey(t)).ThenBy(t => t))
        {
            var normal = OnByDefault.Contains(tag); var name = FeatureNames.GetValueOrDefault(tag) ?? (tag.StartsWith("ss") ? $"Stylistic set {int.Parse(tag[2..])}" : $"Character variant {int.Parse(tag[2..])}");
            var row = new DockPanel { Margin = new Thickness(Kit.Gutter, 0, Kit.Gutter, 0) }; var note = Kit.Quiet(); note.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(note, Dock.Right); row.Children.Add(note);
            row.Children.Add(Kit.Check(name, _pick.Features.TryGetValue(tag, out var v) ? v != 0 : normal, on => { var f = new Dictionary<string, int>(_pick.Features); if (on == normal) f.Remove(tag); else f[tag] = on ? 1 : 0; Set(_pick with { Features = f }); }).Tagged("Feature " + tag).With(c => c.ToolTip = tag));
            _features.Children.Add(row); _featureNotes.Add((tag, note));
        }
    }

    /// <summary>Compares the drawing with each feature on and off, so a switch that does nothing here says so.</summary>
    private async void Probe(bool now = false)
    {
        _probe.Cancel(); if (_featureNotes.Count == 0 || !_features.IsVisible && !now || Model.Ref(_pick) is not { } font) return;
        var mine = _probe = new CancellationTokenSource(); var notes = _featureNotes; var engine = Model.Engine;
        var text = Model.TextFor(_face).Text; var spec = Model.Spec(_pick, 0xFF000000, text.Length > 300 ? text[..300] : text) with { Width = 0, SizePx = 24, Tracking = 0 };
        try
        {
            await Task.Delay(200, mine.Token);
            var same = await Task.Run(() => notes.Select(n =>
            {
                mine.Token.ThrowIfCancellationRequested();
                byte[] With(int v) => engine.Render(font, spec with { Features = new Dictionary<string, int>(spec.Features) { [n.Tag] = v } }).Bgra;
                try { return With(0).AsSpan().SequenceEqual(With(1)); } catch (Exception e) when (e is FontLoadException or SharpGen.Runtime.SharpGenException) { return false; }
            }).ToArray(), mine.Token);
            for (var i = 0; i < same.Length; i++) notes[i].Note.Text = same[i] ? "No effect on this text" : "";
        }
        catch (OperationCanceledException) { }
    }

    // Facts, corrections, tags and licence notes
    private void Details()
    {
        if (_details is null) return; _details.Children.Clear(); var i = _face.Info;
        void Line(string k, string v) { if (v.Length == 0) return; var t = Kit.Quiet().Wrapped(); t.Inlines.Add(new System.Windows.Documents.Run(k + "  ") { FontWeight = FontWeights.SemiBold }); t.Inlines.Add(v); t.Margin = new Thickness(0, 0, 0, 4); _details.Children.Add(t); }
        Line("Form", $"{_face.Form}. {(_face.FormCorrected ? "Set by you." : i.FormEvidence.Length > 0 ? "Guess: " + i.FormEvidence : "No clear evidence.")}");
        var forms = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) }.Named("Correct the form");
        foreach (var f in Forms.All) { var b = Kit.Toggle(f, _face.Form == f, _ => { Model.Library.SetForm([.. _face.Family.Faces.Select(x => x.Id)], _face.FormCorrected && _face.Form == f ? null : f); Model.SayUndo(); }, "Form " + f); b.Margin = new Thickness(0, 0, 6, 6); forms.Children.Add(b); }
        _details.Children.Add(forms);
        Line("Suggested moods", string.Join(", ", i.Moods)); Line("Your tags", _face.Tags.Count > 0 ? string.Join(", ", _face.Tags.Order()) : "None");
        _details.Children.Add(Kit.Button("Edit tags", () => Palette.Open(new TagSheet(Model, Palette, [new Row(_pick, _face, null, false)]))).With(b => b.HorizontalAlignment = HorizontalAlignment.Left).Pad(0, 0, 0, 10));
        var license = Kit.Field("License note", Model.Library.License(_face.Id.Hash) ?? "", s => Model.Library.SetLicense(_face.Id.Hash, s), "Unknown. Type a note or link"); license.Margin = new Thickness(0, 0, 0, 4); _details.Children.Add(Kit.Quiet("License note").Pad(0, 0, 0, 2)); _details.Children.Add(license);
        _details.Children.Add(Kit.Quiet("Only what you write here is shown. Font Finder never guesses usage rights.").Wrapped().Pad(0, 0, 0, 10));
        Line("Status", Words.Status(_face) + (_face.Status == FontStatus.Installed ? ". Each editor decides for itself which fonts it lists." : "."));
        Line("PostScript name", i.PostScript); Line("Version", i.Version); Line("Foundry", i.Foundry); if (i.LegacyFamily != i.Family) Line("Name in older apps", i.LegacyFamily);
        Line("Weight and width class", $"{i.Weight}, {i.WidthClass}"); Line("Glyphs", $"{i.GlyphCount:N0}"); Line("Scripts", string.Join(", ", i.Scripts)); Line("Color formats", string.Join(", ", i.ColorFormats));
        Line(_face.Paths.Length > 1 ? $"{_face.Paths.Length} identical copies" : "File", string.Join("\n", _face.Paths) + (_face.Id.Index > 0 ? $"\nFace {_face.Id.Index + 1} in the collection" : ""));
    }

    private void More()
    {
        var there = _face.Status != FontStatus.Unavailable;
        Kit.Menu(_more,
            Kit.Item("Copy specification", () => Palette.Copy(Specimens.Spec(Model, _pick, _face), "specification")),
            Kit.Item("Copy PostScript name", () => Palette.Copy(_face.Info.PostScript, "PostScript name")),
            "-", Kit.Item("Save to a project", () => Palette.Open(new SaveSheet(Model, Palette, [_pick]))),
            Kit.Item("Browse glyphs", () => Palette.Open(new GlyphSheet(Model, Palette, _pick, _face)), enabled: there),
            Kit.Item("Add a second setting to the shortlist", () => Model.Add(_pick)),
            "-", Kit.Item("Show the file", () => { if (!Shell.Native.Reveal(_face.Paths[0])) Model.Say("The file is no longer there."); }, enabled: there),
            _face.Status == FontStatus.PreviewOnly ? Kit.Item("How to install this font", Install) : null,
            _pick.Own != Overrides.None ? Kit.Item("Follow the shared sample again", () => Set(_pick with { Own = Overrides.None })) : null,
            "-", Kit.Item("Delete this font", () => Palette.Open(new DeleteSheet(Model, Palette, [_face.Family])), enabled: there));
    }

    private void Install() => Model.Say("Windows can install this font if its license allows it. Open the Windows preview and press Install there. The status here updates by itself.", "Open preview", () =>
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_face.Paths[0]) { UseShellExecute = true }); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or FileNotFoundException) { Model.Say("Windows could not open this file."); }
    });
}
