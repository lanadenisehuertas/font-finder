using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FontFinder.App.Model;
using FontFinder.App.Render;
using FontFinder.Core.Fonts;
using FontFinder.Core.Library;
using FontFinder.Core.Type;

namespace FontFinder.App.Ui;

public sealed record GlyphItem(ushort Glyph, int CodePoint)
{
    public string Text => CodePoint > 0 ? char.ConvertFromUtf32(CodePoint) : "";
    public string Name => CodePoint > 0 ? $"U+{CodePoint:X4} {(char.IsControl(Text, 0) ? "" : Text)}" : $"Glyph {Glyph}, no Unicode value";
    public override string ToString() => Name;
}

/// <summary>Every glyph in the face, with a large view and copy where a Unicode value exists.</summary>
public sealed class GlyphSheet : Sheet
{
    private const double Cell = 52;
    private readonly Pick _pick; private readonly CatalogFace _face; private readonly ListBox _list; private readonly SpecimenView _big; private readonly TextBlock _name = Kit.Heading(), _facts = Kit.Quiet().Wrapped(); private readonly Button _copy; private readonly TextBox _find;
    private List<GlyphItem> _all = []; private bool _unmapped; private GlyphItem? _shown;
    public override string Title => "Glyphs";

    public GlyphSheet(AppModel model, PaletteWindow window, Pick pick, CatalogFace face) : base(model, window)
    {
        (_pick, _face) = (pick, face);
        _big = new SpecimenView(model) { Width = 132, Height = 132, Source = (_, s) => _shown is { } g && Model.Ref(_pick) is { } f ? Request(f, g, 132, s) : null };
        _copy = Kit.Button("Copy character", () => { if (_shown is { CodePoint: > 0 } g) Palette.Copy(g.Text, "character"); }, "Primary", "Copy character");
        _find = new TextBox { Tag = "Character or code, such as 20B1" }.Named("Find a glyph"); _find.TextChanged += (_, _) => Find();
        var side = new StackPanel { Margin = new Thickness(12, 0, 0, 0) }; side.Children.Add(Kit.Quiet($"{face.Family.Name} {pick.Style}").Pad(0, 0, 0, 4)); side.Children.Add(_name); side.Children.Add(_facts.Pad(0, 2, 0, 8)); _copy.HorizontalAlignment = HorizontalAlignment.Left; side.Children.Add(_copy);
        var top = new DockPanel { Margin = new Thickness(Kit.Gutter, 10, Kit.Gutter, 8) }; var frame = new Border { BorderThickness = new Thickness(1), Child = _big }.Themed(Border.BorderBrushProperty, "Rule"); DockPanel.SetDock(frame, Dock.Left); top.Children.Add(frame); top.Children.Add(side);
        var tools = new DockPanel { Margin = new Thickness(Kit.Gutter, 0, Kit.Gutter, 8) }; var more = Kit.Check("Also without Unicode", false, on => { _unmapped = on; Load(); }); more.Margin = new Thickness(10, 0, 0, 0); DockPanel.SetDock(more, Dock.Right); tools.Children.Add(more); tools.Children.Add(_find);
        _list = new ListBox().Named("Glyphs"); VirtualizingPanel.SetVirtualizationMode(_list, VirtualizationMode.Recycling);
        var panel = new FrameworkElementFactory(typeof(UniformPanel)); panel.AddHandler(LoadedEvent, new RoutedEventHandler((s, _) => { var p = (UniformPanel)s; p.ItemHeight = Cell; p.MinItemWidth = Cell; })); _list.ItemsPanel = new ItemsPanelTemplate(panel);
        var cell = new FrameworkElementFactory(typeof(ContentControl)); cell.SetValue(FocusableProperty, false); cell.AddHandler(LoadedEvent, new RoutedEventHandler(Fill)); _list.ItemTemplate = new DataTemplate { VisualTree = cell };
        _list.SelectionChanged += (_, _) => { if (_list.SelectedItem is GlyphItem g) Show(g); }; _list.MouseDoubleClick += (_, _) => { if (_shown is { CodePoint: > 0 } g) Palette.Copy(g.Text, "character"); };
        _list.PreviewKeyDown += (_, e) => { var columns = (int)Math.Max(1, _list.ActualWidth / Cell); int? step = e.Key switch { Key.Left => -1, Key.Right => 1, Key.Up => -columns, Key.Down => columns, _ => null }; if (step is { } n && _list.Items.Count > 0) { Select(Math.Clamp(_list.SelectedIndex + n, 0, _list.Items.Count - 1)); e.Handled = true; } else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control && _shown is { CodePoint: > 0 } g) { Palette.Copy(g.Text, "character"); e.Handled = true; } };
        var root = new DockPanel(); foreach (UIElement e in (UIElement[])[top, tools]) { DockPanel.SetDock(e, Dock.Top); root.Children.Add(e); } root.Children.Add(_list); Content = root;
        Load();
    }

    private void Select(int i) { _list.SelectedIndex = i; _list.ScrollIntoView(_list.Items[i]); _list.UpdateLayout(); (_list.ItemContainerGenerator.ContainerFromIndex(i) as ListBoxItem)?.Focus(); }
    private static RenderRequest Request(FaceRef f, GlyphItem g, double size, double scale) => new(f, new TypeSpec { Foreground = Theme.InkArgb }) { Glyph = g.Glyph, BoxWidth = size, BoxHeight = size, Scale = scale };

    private void Fill(object sender, RoutedEventArgs e)
    {
        var c = (ContentControl)sender; if (c.Content is SpecimenView) return;
        var v = new SpecimenView(Model) { Width = Cell - 4, Height = Cell - 4 }; v.Source = (_, s) => c.DataContext is GlyphItem g && Model.Ref(_pick) is { } f ? Request(f, g, Cell - 4, s) : null;
        c.DataContextChanged += (_, _) => { v.Clear(); v.Refresh(); }; c.Content = v;
    }

    private async void Load()
    {
        var path = _face.Paths[0]; var index = _face.Id.Index; var total = _face.Info.GlyphCount; var unmapped = _unmapped;
        try
        {
            _all = await Task.Run(() =>
            {
                var map = SfntReader.ReadCharacters(File.ReadAllBytes(path), index);
                var items = map.Where(m => m.Value != 0).Select(m => new GlyphItem(m.Value, m.Key)).ToList();
                if (unmapped) { var used = items.Select(i => i.Glyph).ToHashSet(); items.AddRange(Enumerable.Range(1, Math.Max(0, Math.Min(total, 65535) - 1)).Where(g => !used.Contains((ushort)g)).Select(g => new GlyphItem((ushort)g, 0))); }
                return items;
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SfntReader.BadFontException or IndexOutOfRangeException or ArgumentException) { _facts.Text = "The glyphs of this file could not be read."; return; }
        _list.ItemsSource = _all; if (_all.Count > 0 && _shown is null) Show(_all.FirstOrDefault(g => g.CodePoint == 'A') ?? _all[0]);
    }

    private void Show(GlyphItem g)
    {
        _shown = g; _name.Text = g.CodePoint > 0 ? $"U+{g.CodePoint:X4}" : "No Unicode value"; _copy.IsEnabled = g.CodePoint > 0;
        _facts.Text = g.CodePoint > 0 ? $"{Readable(CharUnicodeInfo.GetUnicodeCategory(g.CodePoint))} · glyph {g.Glyph}{(CharUnicodeInfo.GetUnicodeCategory(g.CodePoint) == UnicodeCategory.PrivateUse ? "\nPrivate use: other fonts show something else for this character." : "")}" : $"Glyph {g.Glyph}. It appears only through an OpenType feature or a letter combination, so it cannot be copied as text.";
        _big.Refresh();
    }
    private static string Readable(UnicodeCategory c) => System.Text.RegularExpressions.Regex.Replace(c.ToString(), "(?<=[a-z])(?=[A-Z])", " ");

    private void Find()
    {
        var t = _find.Text.Trim(); if (t.Length == 0) return;
        var cp = t.EnumerateRunes().Count() == 1 ? t.EnumerateRunes().First().Value : int.TryParse(t.Replace("U+", "", StringComparison.OrdinalIgnoreCase), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var h) ? h : -1;
        var i = _all.FindIndex(g => g.CodePoint == cp); if (i >= 0) { _list.SelectedIndex = i; _list.ScrollIntoView(_list.Items[i]); } else if (cp > 0) _facts.Text = $"U+{cp:X4} is not in this font.";
    }
}
