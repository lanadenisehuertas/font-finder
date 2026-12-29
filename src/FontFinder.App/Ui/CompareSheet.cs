using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using FontFinder.App.Model;
using FontFinder.App.Render;
using FontFinder.Core.Library;

namespace FontFinder.App.Ui;

/// <summary>Two to four shortlisted specimens: stacked, swapped in one place, or as headline and body.</summary>
public sealed class CompareSheet : Sheet
{
    private readonly List<string> _chosen; private readonly WrapPanel _bar = new() { Margin = new Thickness(Kit.Gutter, 10, 10, 4) }; private readonly StackPanel _body = new(); private readonly DockPanel _tools = new() { Margin = new Thickness(Kit.Gutter, 0, 10, 6) };
    private string _mode = "Stacked"; private int _shown; private string _headline = "", _bodyText = ""; private readonly List<Action> _refresh = [];
    public override string Title => "Compare";
    public override double PreferredWidth => 880;

    public CompareSheet(AppModel model, PaletteWindow window) : base(model, window)
    {
        _chosen = [.. model.Shortlist.Take(4).Select(p => p.Key)];
        var root = new DockPanel(); foreach (UIElement e in (UIElement[])[_bar, _tools]) { DockPanel.SetDock(e, Dock.Top); root.Children.Add(e); }
        root.Children.Add(Scroller(_body)); Content = root; Focusable = true; FocusVisualStyle = null;
        // Digits swap specimens, but only while no text field has focus.
        PreviewKeyDown += (_, e) => { if (_mode == "Same place" && Keyboard.Modifiers == ModifierKeys.None && Keyboard.FocusedElement is not TextBoxBase && e.Key is >= Key.D1 and <= Key.D4 && e.Key - Key.D1 is var i && i < Picks.Count) { _shown = i; Build(); e.Handled = true; } };
        Build();
    }

    public override void Opened() { Model.ShortlistChanged += Build; Model.SampleChanged += Refresh; Model.CatalogChanged += Build; }
    public override void Closed() { Model.ShortlistChanged -= Build; Model.SampleChanged -= Refresh; Model.CatalogChanged -= Build; }
    private List<Pick> Picks => [.. Model.Shortlist.Where(p => _chosen.Contains(p.Key)).Take(4)];
    private void Refresh() { foreach (var r in _refresh) r(); }

    private void Build()
    {
        _bar.Children.Clear(); _tools.Children.Clear(); _body.Children.Clear(); _refresh.Clear();
        if (Model.Shortlist.Count == 0) { _body.Children.Add(Kit.Quiet("The shortlist is empty. Press + on a font to add it.").Pad(Kit.Gutter, 12, Kit.Gutter, 0)); return; }
        foreach (var p in Model.Shortlist.ToArray())
        {
            var b = Kit.Toggle(p.Title, _chosen.Contains(p.Key), on => { if (!on) _chosen.Remove(p.Key); else if (Picks.Count >= 4) Model.Say("Four at most. Turn one off first."); else _chosen.Add(p.Key); Build(); }, "Compare " + p.Title); b.Margin = new Thickness(0, 0, 6, 6); b.MaxWidth = 280; _bar.Children.Add(b);
        }
        var clear = Kit.Button("Clear shortlist", Model.ClearShortlist, "Plain"); clear.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(clear, Dock.Right); _tools.Children.Add(clear);
        var save = Kit.Button("Save to a project", () => Palette.Open(new SaveSheet(Model, Palette, Picks)), id: "Save to a project"); save.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(save, Dock.Right); if (Picks.Count > 0) _tools.Children.Add(save);
        _tools.Children.Add(Kit.Choices("Layout", [("Stacked", "Stacked"), ("Same place", "Same place"), ("Headline and body", "Pair")], _mode, m => { _mode = m; Build(); }));
        var picks = Picks; _shown = Math.Clamp(_shown, 0, Math.Max(0, picks.Count - 1));
        if (picks.Count == 0) { _body.Children.Add(Kit.Quiet("Choose the specimens to compare above.").Pad(Kit.Gutter, 12, 0, 0)); return; }
        if (_mode == "Pair") Pair(picks);
        else if (_mode == "Same place")
        {
            var letters = new WrapPanel { Margin = new Thickness(Kit.Gutter, 6, 10, 0) };
            for (var i = 0; i < picks.Count; i++) { var k = i; var b = Kit.Toggle($"{(char)('A' + i)}  {picks[i].Title}", i == _shown, _ => { _shown = k; Build(); }, "Show " + (char)('A' + i)); b.Margin = new Thickness(0, 0, 6, 6); b.ToolTip = $"Key {i + 1}"; letters.Children.Add(b); }
            _body.Children.Add(letters); Card(picks[_shown], false);
        }
        else foreach (var p in picks) Card(p, true);
        Refresh();
    }

    private void Card(Pick p, bool named)
    {
        if (!Model.Catalog.Faces.TryGetValue(p.Face, out var face)) { _body.Children.Add(Kit.Bad($"{p.Title} is no longer in the library.").Pad(Kit.Gutter, 8, 0, 8)); return; }
        var card = new StackPanel(); card.Children.Add(Kit.Hairline());
        var head = new DockPanel { Margin = new Thickness(Kit.Gutter, 6, 8, 0) };
        void Act(string text, Action a, string name) { var b = Kit.Button(text, a, "Plain").Named(name); DockPanel.SetDock(b, Dock.Right); head.Children.Add(b); }
        Act("Remove", () => Model.Remove(p), "Remove " + p.Title);
        Act("Copy name", () => Palette.Copy(p.Family, "family name"), "Copy family name " + p.Family);
        Act("Adjust", () => Palette.Open(new InspectorSheet(Model, Palette, p, now => { var i = _chosen.IndexOf(p.Key); Model.Replace(p, now); if (i >= 0) _chosen[i] = now.Key; p = now; })), "Adjust " + p.Title);
        var name = Kit.Label(p.Family); name.FontWeight = FontWeights.SemiBold; name.VerticalAlignment = VerticalAlignment.Center; var style = Kit.Quiet(p.Style); style.Margin = new Thickness(8, 0, 0, 0); style.VerticalAlignment = VerticalAlignment.Center;
        var names = new StackPanel { Orientation = Orientation.Horizontal }; names.Children.Add(name); names.Children.Add(style); head.Children.Add(names); if (named) card.Children.Add(head); else { names.Visibility = Visibility.Hidden; card.Children.Add(head); }

        var bad = Kit.Bad(); var facts = Kit.Quiet();
        var view = new SpecimenView(Model) { FitsHeight = true, Margin = new Thickness(Kit.Gutter, 2, 0, 0), MaxHeight = 700, Source = (w, s) => Specimens.ForDetail(Model, p, face, w, 1400, s) };
        view.Drawn += r => { bad.Text = Specimens.Problems(Model, p, r); bad.Show(bad.Text.Length > 0); facts.Text = Specimens.Facts(Model, p, r); };
        _refresh.Add(() => { (view.Zoom, view.Line, view.Fill) = (Model.Sample.Zoom, Specimens.Limit(Model, p), p.Own.Background ?? Model.Sample.Background); view.Refresh(); });
        card.Children.Add(view);
        var foot = new DockPanel { Margin = new Thickness(Kit.Gutter, 2, 8, 8) }; bad.Margin = new Thickness(0, 0, 8, 0);
        var own = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(own, Dock.Right);
        TextBox Box(string label, double value, double low, double high, Func<Overrides, double, Overrides> set)
        {
            own.Children.Add(Kit.Quiet(label).With(t => t.VerticalAlignment = VerticalAlignment.Center).Pad(10, 0, 4, 0));
            var b = Kit.Field($"{label} for {p.Title}", Kit.Number(value), s => { if (Kit.TryNumber(s, out var v)) Change(p, p with { Own = set(p.Own, Math.Clamp(v, low, high)) }); else Build(); }); b.Width = 54 * Theme.TextScale; b.TextAlignment = TextAlignment.Right; own.Children.Add(b); return b;
        }
        Box("Size px", p.Own.SizePx ?? Model.Sample.SizePx, 4, 600, (o, v) => o with { SizePx = v }); Box("Tracking", p.Own.Tracking ?? Model.Sample.Tracking, -200, 1000, (o, v) => o with { Tracking = v }); Box("Width", p.Own.Width ?? Model.Sample.Width, 20, 4000, (o, v) => o with { Width = v });
        if (p.Own != Overrides.None) own.Children.Add(Kit.Button("Follow sample", () => Change(p, p with { Own = Overrides.None }), "Plain"));
        foreach (var t in (TextBlock[])[bad, facts]) t.VerticalAlignment = VerticalAlignment.Center;
        foot.Children.Add(own); foot.Children.Add(bad); foot.Children.Add(facts); card.Children.Add(foot); _body.Children.Add(card);
    }

    private void Change(Pick old, Pick now) { var i = _chosen.IndexOf(old.Key); if (i >= 0) _chosen[i] = now.Key; Model.Replace(old, now); }

    private void Pair(List<Pick> picks)
    {
        var top = picks[0]; var under = picks.Count > 1 ? picks[1] : picks[0];
        var pickers = new StackPanel { Margin = new Thickness(Kit.Gutter, 4, 10, 4) }; _body.Children.Add(pickers);
        var tool = new DockPanel { Margin = new Thickness(0, 0, 0, 4) }; pickers.Children.Add(tool);
        tool.Children.Add(Kit.Button("Swap headline and body", () => { if (picks.Count > 1) { var a = Model.Shortlist.FindIndex(x => x.Key == top.Key); var b = Model.Shortlist.FindIndex(x => x.Key == under.Key); (Model.Shortlist[a], Model.Shortlist[b]) = (Model.Shortlist[b], Model.Shortlist[a]); Build(); } }).With(b => { b.HorizontalAlignment = HorizontalAlignment.Left; b.IsEnabled = picks.Count > 1; }));
        void Half(Pick p, string role, double size, Func<string> text, Action<string> set, string hint)
        {
            if (!Model.Catalog.Faces.TryGetValue(p.Face, out var face)) return;
            var own = p with { Own = p.Own with { SizePx = p.Own.SizePx ?? size, Wrap = role == "Body", LineHeight = role == "Body" ? p.Own.LineHeight ?? 1.45 : p.Own.LineHeight } };
            var label = Kit.Quiet($"{role}: {p.Title}"); label.Margin = new Thickness(Kit.Gutter, 8, 0, 2);
            var bad = Kit.Bad(); bad.Margin = new Thickness(Kit.Gutter, 0, 0, 0); bad.Show(false);
            var view = new SpecimenView(Model) { FitsHeight = true, Margin = new Thickness(Kit.Gutter, 0, 0, 0) };
            view.Source = (w, s) => Specimens.ForDetail(Model, own, face, w, 1400, s, text() is { Length: > 0 } t ? t : hint) is { } r ? r with { Limit = role == "Body" ? 0 : r.Limit, Spec = r.Spec with { Width = role == "Body" ? Math.Max(120, Model.Sample.Width) : r.Spec.Width } } : null;
            view.Drawn += r => { bad.Text = Specimens.Problems(Model, own, r); bad.Show(bad.Text.Length > 0); };
            _refresh.Add(() => { (view.Zoom, view.Line, view.Fill) = (Model.Sample.Zoom, Model.Sample.ShowWidth ? Model.Sample.Width : 0, Model.Sample.Background); view.Refresh(); });
            var box = new TextBox { Text = text(), Tag = "Text for the " + role.ToLowerInvariant(), AcceptsReturn = role == "Body", TextWrapping = TextWrapping.Wrap, MaxHeight = 90, Margin = new Thickness(Kit.Gutter, 2, Kit.Gutter, 2) }.Named($"{role} text"); box.TextChanged += (_, _) => { set(box.Text); view.Refresh(); };
            _body.Children.Add(Kit.Hairline()); _body.Children.Add(label); _body.Children.Add(box); _body.Children.Add(view); _body.Children.Add(bad);
        }
        Half(top, "Headline", Math.Max(32, Model.Sample.SizePx), () => _headline.Length > 0 ? _headline : Model.IsPlaceholder ? "" : Model.Sample.Text, t => _headline = t, "Morning coffee, all day");
        Half(under, "Body", 16, () => _bodyText, t => _bodyText = t, "Slow-brewed coffee, warm bread and a table by the window. The kitchen opens at seven and closes when the last pan is clean.");
    }
}
