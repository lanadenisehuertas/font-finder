using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using FontFinder.App.Model;
using FontFinder.App.Render;

namespace FontFinder.App.Ui;

/// <summary>One family or style: name on top, the real sample in the middle, findings below. Buttons keep their place whatever the findings say.</summary>
public sealed class RowView : Grid
{
    public static double TopHeight => 28 * Theme.TextScale;
    public static double FootHeight => 22 * Theme.TextScale;

    private readonly AppModel _model; private readonly ListSheet _list;
    private readonly TextBlock _name = Kit.Label(), _style = Kit.Quiet(), _bad = Kit.Bad(), _facts = Kit.Quiet();
    private readonly ToggleButton _star, _plus; private readonly Button _styles; private readonly SpecimenView _specimen;
    private Row? _row;

    public RowView(AppModel model, ListSheet list)
    {
        (_model, _list) = (model, list); Background = System.Windows.Media.Brushes.Transparent; Cursor = Cursors.Hand;
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(TopHeight) }); RowDefinitions.Add(new RowDefinition()); RowDefinitions.Add(new RowDefinition { Height = new GridLength(FootHeight) });
        _name.FontWeight = FontWeights.SemiBold;
        _star = Kit.IconToggle(Kit.Star, "Favorite", on => { if (_row is { } r) { _model.Library.SetFavorite([.. r.Family.Faces.Select(f => f.Id)], on); } });
        _plus = Kit.IconToggle(Kit.Plus, "Shortlist", _ => { if (_row is { } r) _model.ToggleShortlist(r.Pick); });
        _styles = Kit.Button("", () => { if (_row is { } r) _list.Expand(r.Family); }, "Plain"); _styles.MinHeight = 18; _styles.Padding = new Thickness(4, 0, 4, 0); _styles.Margin = new Thickness(-4, 0, 4, 0);
        var top = new DockPanel { Margin = new Thickness(Kit.Gutter, 2, 8, 0) };
        DockPanel.SetDock(_plus, Dock.Right); DockPanel.SetDock(_star, Dock.Right); _star.Margin = new Thickness(4, 0, 2, 0);
        top.Children.Add(_plus); top.Children.Add(_star);
        var names = new Grid { VerticalAlignment = VerticalAlignment.Center }; names.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); names.ColumnDefinitions.Add(new ColumnDefinition());
        _style.Margin = new Thickness(8, 1, 0, 0); names.Children.Add(_name); names.Children.Add(_style.At(1)); top.Children.Add(names);
        names.SizeChanged += (_, _) => _name.MaxWidth = Math.Max(40, names.ActualWidth * 0.72);
        _specimen = new SpecimenView(model) { Margin = new Thickness(Kit.Gutter, 0, 0, 0), Source = Request };
        _specimen.Drawn += Report;
        var foot = new DockPanel { Margin = new Thickness(Kit.Gutter, 0, 8, 2) }; _bad.Margin = new Thickness(0, 0, 8, 0);
        foot.Children.Add(_bad); foot.Children.Add(_styles); foot.Children.Add(_facts);
        foreach (var t in (TextBlock[])[_bad, _facts]) t.VerticalAlignment = VerticalAlignment.Center;
        Children.Add(top); Children.Add(_specimen.At(0, 1)); Children.Add(foot.At(0, 2));
        DataContextChanged += (_, e) => Bind(e.NewValue as Row);
        Loaded += (_, _) => { _model.SampleChanged += OnSample; _model.ShortlistChanged += Marks; Update(); };
        Unloaded += (_, _) => { _model.SampleChanged -= OnSample; _model.ShortlistChanged -= Marks; };
    }

    private void Bind(Row? row)
    {
        _row = row; _specimen.Clear(); _bad.Text = ""; _facts.Text = "";
        if (row is null) return;
        _name.Text = row.IsStyle ? row.Pick.Style : row.Family.Name;
        _name.FontWeight = row.IsStyle ? FontWeights.Normal : FontWeights.SemiBold;
        _style.Text = row.IsStyle ? "" : row.Match?.Nearest == true ? "nearest: " + row.Pick.Style : row.Pick.Style;
        ToolTip = null; _name.ToolTip = row.Pick.Title;
        _star.Visibility = row.IsStyle ? Visibility.Hidden : Visibility.Visible; _star.IsChecked = row.Family.Favorite;
        _star.Named((row.Family.Favorite ? "Remove from favorites: " : "Add to favorites: ") + row.Family.Name);
        _styles.Show(!row.IsStyle && row.Family.StyleCount > 1);
        _styles.Content = Words.Count(row.Family.StyleCount, "style", "styles"); _styles.Named((_list.IsExpanded(row.Family) ? "Hide styles of " : "Show styles of ") + row.Family.Name);
        Marks(); Update();
    }

    private void OnSample() => Update();
    private void Update()
    {
        if (_row is not { } row) return;
        var s = _model.Sample;
        (_specimen.Zoom, _specimen.Line, _specimen.Fill) = (s.Zoom, s.ShowWidth ? s.Width : 0, s.Background);
        _specimen.Refresh(); Facts(_specimen.Result);
    }

    private void Marks()
    {
        if (_row is not { } row) return;
        var on = _model.IsShortlisted(row.Pick); _plus.IsChecked = on; Kit.SetIcon(_plus, on ? Kit.Tick : Kit.Plus);
        _plus.Named((on ? "Remove from shortlist: " : "Add to shortlist: ") + row.Pick.Title, on ? "Remove from shortlist" : "Add to shortlist");
    }

    private RenderRequest? Request(double w, double scale) => _row is { } r ? Specimens.ForRow(_model, r.Pick, r.Face, w, _specimen.ActualHeight, scale) : null;
    private void Report(RenderResult r) => Facts(r);

    private void Facts(RenderResult? r)
    {
        if (_row is not { } row) return;
        var parts = new List<string>();
        if (!row.IsStyle && row.Family.StyleCount <= 1) parts.Add("1 style");
        parts.Add(Words.Status(row.Face));
        var bad = "";
        if (r is not null)
        {
            bad = Specimens.Problems(_model, row.Pick, r);
            if (_model.TextFor(row.Face).Own) parts.Add("own characters shown");
            else if (_model.ListExcerpt.Shortened) parts.Add("start of your text");
            if (Specimens.Facts(_model, row.Pick, r) is { Length: > 0 } f) parts.Add(f);
        }
        else if (row.Face.Status == Core.Library.FontStatus.Unavailable) bad = "The file is not reachable";
        _bad.Text = bad; _bad.Show(bad.Length > 0); _bad.ToolTip = bad; _facts.Text = string.Join(" · ", parts); _facts.ToolTip = _facts.Text;
        row.Spoken = string.Join(", ", new[] { row.IsStyle ? "" : row.Family.Name, row.Pick.Style, bad, _facts.Text, _model.IsShortlisted(row.Pick) ? "shortlisted" : "" }.Where(s => s.Length > 0));
    }
}
