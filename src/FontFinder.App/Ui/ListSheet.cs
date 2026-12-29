using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using FontFinder.App.Model;
using FontFinder.Core.Library;
using FontFinder.Core.Search;

namespace FontFinder.App.Ui;

/// <summary>Find, filter chips and the specimens themselves.</summary>
public sealed class ListSheet : Sheet
{
    private readonly TextBox _find; private readonly TextBlock _count = Kit.Quiet(); private readonly WrapPanel _chips = new() { Margin = new Thickness(Kit.Gutter, 6, 10, 6) };
    private readonly ToggleButton _grid; private readonly StackPanel _empty = new() { Margin = new Thickness(Kit.Gutter, 20, Kit.Gutter, 0) };
    private readonly HashSet<string> _open = new(StringComparer.OrdinalIgnoreCase);
    private UniformPanel? _panel; private List<Row> _rows = []; private string _shape = "";
    public ListBox List { get; }
    public override string Title => "Font Finder";
    public event Action? SelectionChanged;
    public IReadOnlyList<Row> Selected => [.. List.SelectedItems.Cast<Row>()];

    public ListSheet(AppModel model, PaletteWindow window) : base(model, window)
    {
        var find = new DockPanel { Margin = new Thickness(Kit.Gutter, 8, 8, 0) };
        _find = new TextBox { Tag = "Find a font" }.Named("Find a font by name, foundry, file or tag").Tagged("Find a font");
        _find.TextChanged += (_, _) => Model.SetSearch(_find.Text);
        _find.PreviewKeyDown += (_, e) => { if (e.Key == Key.Down) { FocusList(); e.Handled = true; } else if (e.Key == Key.Enter && Suggested() is { } f) { _find.Text = ""; Model.Toggle(f); e.Handled = true; } };
        _grid = Kit.IconToggle(Kit.GridBoxes, "Show as a grid", on => Model.SetSample(s => s with { Grid = on }), "Grid"); _grid.IsChecked = model.Sample.Grid; _grid.Margin = new Thickness(6, 0, 0, 0);
        _count.VerticalAlignment = VerticalAlignment.Center; _count.Margin = new Thickness(10, 0, 0, 0); _count.Tagged("Count"); AutomationProperties.SetLiveSetting(_count, AutomationLiveSetting.Polite);
        DockPanel.SetDock(_grid, Dock.Right); DockPanel.SetDock(_count, Dock.Right); find.Children.Add(_grid); find.Children.Add(_count); find.Children.Add(_find);

        List = new ListBox { SelectionMode = SelectionMode.Extended }.Named("Fonts").Tagged("Fonts");
        VirtualizingPanel.SetVirtualizationMode(List, VirtualizationMode.Recycling);
        List.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(UniformPanel)));
        var cell = new FrameworkElementFactory(typeof(ContentControl)); cell.SetValue(FocusableProperty, false); cell.AddHandler(LoadedEvent, new RoutedEventHandler(FillCell));
        List.ItemTemplate = new DataTemplate { VisualTree = cell };
        List.ItemContainerStyle = new Style(typeof(ListBoxItem), (Style)Application.Current.FindResource(typeof(ListBoxItem))) { Setters = { new Setter(AutomationProperties.NameProperty, new System.Windows.Data.Binding("Spoken")) } };
        List.SelectionChanged += (_, _) => SelectionChanged?.Invoke();
        List.PreviewKeyDown += OnListKey;
        List.PreviewMouseLeftButtonUp += OnListClick;
        List.PreviewMouseRightButtonDown += (_, e) => e.Handled = true; List.PreviewMouseRightButtonUp += OnListMenu;

        var root = new DockPanel(); DockPanel.SetDock(find, Dock.Top); DockPanel.SetDock(_chips, Dock.Top); var line = Kit.Hairline(); DockPanel.SetDock(line, Dock.Top);
        root.Children.Add(find); root.Children.Add(_chips); root.Children.Add(line);
        var body = new Grid(); body.Children.Add(List); body.Children.Add(_empty); root.Children.Add(body); Content = root;
        model.ResultsChanged += Update; model.SampleChanged += Layout;
        model.ProgressChanged += () => { if (_rows.Count == 0) Update(); };
        Loaded += (_, _) => Layout();
        SizeChanged += (_, _) => Layout();
    }

    private void FillCell(object sender, RoutedEventArgs e) { var c = (ContentControl)sender; if (c.Content is RowView) return; var row = new RowView(Model, this); row.SetBinding(DataContextProperty, new System.Windows.Data.Binding("DataContext") { Source = c }); c.HorizontalContentAlignment = HorizontalAlignment.Stretch; c.VerticalContentAlignment = VerticalAlignment.Stretch; c.Content = row; }

    public void FocusFind() { _find.Focus(); _find.SelectAll(); }
    public void FocusList()
    {
        if (_rows.Count == 0) return;
        var i = Math.Max(0, List.SelectedIndex); List.SelectedIndex = i; List.ScrollIntoView(List.Items[i]); List.UpdateLayout();
        (List.ItemContainerGenerator.ContainerFromIndex(i) as ListBoxItem)?.Focus();
    }

    // Rows
    public bool IsExpanded(CatalogFamily f) => _open.Contains(f.Name);
    public void Expand(CatalogFamily f, bool? on = null) { var now = on ?? !IsExpanded(f); if (now ? _open.Add(f.Name) : _open.Remove(f.Name)) Update(); }

    private void Update()
    {
        var rows = new List<Row>(Model.Matches.Count);
        foreach (var m in Model.Matches)
        {
            rows.Add(new Row(Pick.From(m), m.Face, m, false));
            if (_open.Contains(m.Family.Name)) foreach (var f in m.Family.Faces) foreach (var p in Pick.Styles(f)) rows.Add(new Row(p, f, null, true));
        }
        var shape = string.Join('\n', rows.Select(r => $"{r.Id}|{r.Pick.StyleKey}|{r.Pick.Style}|{r.Family.StyleCount}|{r.Family.Favorite}|{r.Face.Status}|{r.Face.Stamp}|{r.Match?.Nearest}|{IsExpanded(r.Family)}"));
        // An unchanged list keeps its rows, so background work never makes the specimens blink.
        if (shape != _shape || _rows.Count != rows.Count)
        {
            var offset = _panel?.VerticalOffset ?? 0; var selected = Selected.Select(r => r.Id).ToHashSet(); var focus = List.IsKeyboardFocusWithin;
            var same = _rows.Count > 0 && rows.Count > 0 && _rows.Take(3).Select(r => r.Id).SequenceEqual(rows.Take(3).Select(r => r.Id));
            _shape = shape; _rows = rows; List.ItemsSource = rows;
            foreach (var r in rows) if (selected.Contains(r.Id)) List.SelectedItems.Add(r);
            _panel?.SetVerticalOffset(same || selected.Count > 0 ? offset : 0);
            if (focus) FocusList();
        }
        var families = Model.Matches.Count;
        _count.Text = !Model.Loaded ? "" : Words.Count(families, "family", "families");
        Chips(); Empty();
    }

    private void Chips()
    {
        _chips.Children.Clear();
        void Add(FrameworkElement e) { e.Margin = new Thickness(0, 0, 6, 4); _chips.Children.Add(e); }
        if (Suggested() is { } s) Add(Kit.Button($"Add filter: {s.Value}", () => { _find.Text = ""; Model.Toggle(s); }, id: "Suggested filter"));
        foreach (var f in Model.Filters)
        {
            var b = Kit.Button("", () => Model.Toggle(f), "Primary", "Remove " + f.Value).Named($"Remove filter {FilterSheet.Label(f)}", "Remove this filter"); b.MinHeight = 28; b.Padding = new Thickness(10, 0, 6, 0);
            var p = new StackPanel { Orientation = Orientation.Horizontal }; p.Children.Add(new TextBlock { Text = FilterSheet.Label(f), VerticalAlignment = VerticalAlignment.Center }); var x = Kit.Icon("M5,5 L11,11 M11,5 L5,11", b); x.Margin = new Thickness(2, 0, 0, 0); p.Children.Add(x);
            b.Content = p; b.FontSize = 12 * Theme.TextScale; Add(b);
        }
        if (!Model.Filters.Contains(AppModel.SupportsText) && !Model.IsPlaceholder)
            Add(Kit.Button($"Supports my text{(Model.SupportCount is { } n ? $"  {n:N0}" : "")}{(Model.CheckingSupport ? " or fewer" : "")}", () => Model.Toggle(AppModel.SupportsText), id: "Supports my text"));
        Add(Kit.Button("Filters", () => Palette.Open(new FilterSheet(Model, Palette)), id: "Filters"));
        if (Model.Filters.Count > 0 || Model.Search.Length > 0) Add(Kit.Button("Reset", Reset, "Plain", "Reset filters"));
    }

    public void Reset() { _find.Text = ""; Model.ResetFilters(); }
    private Filter? Suggested() => _find.Text.Trim() is { Length: > 2 } w && FilterEngine.FromWord(w, Model.Catalog) is { } f && !Model.Filters.Contains(f) ? f : null;

    private void Empty()
    {
        _empty.Children.Clear(); _empty.Show(_rows.Count == 0);
        if (_rows.Count > 0 || !Model.Loaded) return;
        if (Model.Catalog.Families.Length == 0)
        {
            _empty.Children.Add(Kit.Heading(Model.Progress.Running ? "Reading your fonts" : "No fonts yet"));
            _empty.Children.Add(Kit.Quiet(Model.Progress.Running ? "Font Finder is reading the fonts on this PC. They appear here as it goes. The files are not changed." : "Font Finder shows fonts that are already on this PC. Drop a font file or folder here, or add one from the menu.").Wrapped().Pad(0, 4, 0, 0));
            return;
        }
        var reasons = FilterEngine.Explain(Model.Catalog, Model.Search, Model.Filters, Model.Context);
        _empty.Children.Add(Kit.Heading("No font matches all of these filters"));
        _empty.Children.Add(Kit.Quiet(Model.Filters.Count > 1 ? "All style filters must match the same style. A family with a Bold and an Italic but no Bold Italic is left out." : Model.Search.Length > 0 ? $"Nothing is called “{Model.Search}”, and no tag, foundry or file name contains it." : "").Wrapped().Pad(0, 4, 0, 12));
        foreach (var (f, gains) in reasons.Take(5)) _empty.Children.Add(Kit.Button($"Remove {FilterSheet.Label(f)}: {Words.Count(gains, "family", "families")}", () => Model.Toggle(f)).With(b => b.HorizontalAlignment = HorizontalAlignment.Left).Pad(0, 0, 0, 6));
        if (Model.Search.Length > 0) _empty.Children.Add(Kit.Button("Clear the search", () => _find.Text = "").With(b => b.HorizontalAlignment = HorizontalAlignment.Left).Pad(0, 0, 0, 6));
        if (reasons.Count == 0 && Model.Filters.Count > 0) _empty.Children.Add(Kit.Button("Reset all filters", Reset).With(b => b.HorizontalAlignment = HorizontalAlignment.Left));
    }

    // Every row is equally tall: that keeps scrolling exact with thousands of fonts.
    private void Layout()
    {
        _panel ??= Find(List); if (_panel is null) return;
        var s = Model.Sample; var e = Model.ListExcerpt; _grid.IsChecked = s.Grid;
        var spacing = s.LineHeight > 0 ? s.LineHeight : 1.35; var lines = e.Shown.Count(c => c == '\n') + 1;
        if (s.Wrap && s.Width > 0) lines = Math.Clamp((int)Math.Ceiling(e.Shown.Length * s.SizePx * 0.5 / s.Width), lines, 4);
        var specimen = (s.SizePx * (0.12 + spacing * Math.Min(lines, 4)) + 4) * s.Zoom;
        _panel.MinItemWidth = s.Grid ? 170 * Theme.TextScale : 0;
        _panel.ItemHeight = Math.Round(RowView.TopHeight + RowView.FootHeight + Math.Clamp(specimen, 24, 900) + 1);
    }

    private static UniformPanel? Find(DependencyObject o)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); if (c is UniformPanel p) return p; if (Find(c) is { } f) return f; }
        return null;
    }

    // Single keys work only while a row has focus, never while typing.
    private void OnListKey(object sender, KeyEventArgs e)
    {
        if (_panel is null || _rows.Count == 0 || e.OriginalSource is not ListBoxItem) return;
        var i = Math.Max(0, List.SelectedIndex); var row = _rows[Math.Min(i, _rows.Count - 1)]; var plain = Keyboard.Modifiers == ModifierKeys.None;
        int? to = e.Key switch { Key.Down => i + _panel.Columns, Key.Up => i - _panel.Columns, Key.PageDown => i + _panel.PerPage, Key.PageUp => i - _panel.PerPage, Key.Home => 0, Key.End => _rows.Count - 1, Key.Right when _panel.Columns > 1 => i + 1, Key.Left when _panel.Columns > 1 => i - 1, _ => null };
        if (to is { } t && (plain || Keyboard.Modifiers == ModifierKeys.Shift))
        {
            var keep = Keyboard.Modifiers == ModifierKeys.Shift ? Selected : [];
            t = Math.Clamp(t, 0, _rows.Count - 1); List.SelectedIndex = t; foreach (var k in keep) if (!List.SelectedItems.Contains(k)) List.SelectedItems.Add(k);
            _panel.SetVerticalOffset(ScrollFor(t)); List.UpdateLayout(); (List.ItemContainerGenerator.ContainerFromIndex(t) as ListBoxItem)?.Focus();
        }
        else if (plain && e.Key == Key.Enter) Palette.Open(new InspectorSheet(Model, Palette, row.Pick));
        else if (plain && e.Key == Key.Space) Model.ToggleShortlist(row.Pick);
        else if (plain && e.Key == Key.Delete) Palette.Open(new DeleteSheet(Model, Palette, (Selected.Count > 0 ? Selected : [row]).Select(r => r.Family)));
        else if (plain && e.Key == Key.F) Model.Library.SetFavorite([.. row.Family.Faces.Select(f => f.Id)], !row.Family.Favorite);
        else if (plain && e.Key == Key.Right && !row.IsStyle) Expand(row.Family, true);
        else if (plain && e.Key == Key.Left) Expand(row.Family, false);
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.C) Palette.Copy(row.Family.Name, "family name");
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.T && Selected.Count > 0) Palette.Open(new TagSheet(Model, Palette, Selected));
        else return;
        e.Handled = true;
    }

    private double ScrollFor(int i) { var top = i / _panel!.Columns * _panel.ItemHeight; return top < _panel.VerticalOffset ? top : top + _panel.ItemHeight > _panel.VerticalOffset + _panel.ViewportHeight ? top + _panel.ItemHeight - _panel.ViewportHeight : _panel.VerticalOffset; }

    private void OnListMenu(object sender, MouseButtonEventArgs e)
    {
        for (var o = e.OriginalSource as DependencyObject; o is not null and not ListBox; o = o is Visual ? VisualTreeHelper.GetParent(o) : null)
        {
            if (o is not ListBoxItem { DataContext: Row row } item) continue;
            var rows = Selected.Contains(row) ? Selected : [row]; Palette.Activate(); e.Handled = true;
            Kit.Menu(item, Kit.Item("Open", () => Palette.Open(new InspectorSheet(Model, Palette, row.Pick))), Kit.Item("Copy family name", () => Palette.Copy(row.Face.Info.Family, "family name")), Kit.Item("Show the file", () => { if (!Shell.Native.Reveal(row.Face.Paths[0])) Model.Say("The file is no longer there."); }, enabled: row.Face.Status != FontStatus.Unavailable),
                "-", Kit.Item(rows.Count > 1 ? $"Delete {rows.Count} families" : "Delete this font", () => Palette.Open(new DeleteSheet(Model, Palette, rows.Select(r => r.Family)))));
            return;
        }
    }

    private void OnListClick(object sender, MouseButtonEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        for (var o = e.OriginalSource as DependencyObject; o is not null and not ListBox; o = o is Visual ? VisualTreeHelper.GetParent(o) : null)
        {
            if (o is ButtonBase or ScrollBar) return;
            if (o is ListBoxItem { DataContext: Row row }) { Palette.Open(new InspectorSheet(Model, Palette, row.Pick)); return; }
        }
    }
}
