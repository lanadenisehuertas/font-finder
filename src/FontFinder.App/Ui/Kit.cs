using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace FontFinder.App.Ui;

/// <summary>Small builders for the few controls the palette uses, so every page draws them the same way.</summary>
public static class Kit
{
    public const double Gutter = 16;

    public static T With<T>(this T e, Action<T> set) { set(e); return e; }
    public static T Named<T>(this T e, string name, string? tip = null) where T : FrameworkElement { AutomationProperties.SetName(e, name); if (tip is not null) e.ToolTip = tip; return e; }
    public static T Tagged<T>(this T e, string id) where T : DependencyObject { AutomationProperties.SetAutomationId(e, id); return e; }
    public static T At<T>(this T e, int column, int row = 0) where T : UIElement { Grid.SetColumn(e, column); Grid.SetRow(e, row); return e; }
    public static T Pad<T>(this T e, double l, double t, double r, double b) where T : FrameworkElement { e.Margin = new Thickness(l, t, r, b); return e; }
    public static void Show(this UIElement e, bool on) => e.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    public static T Themed<T>(this T e, DependencyProperty p, string key) where T : FrameworkElement { e.SetResourceReference(p, key); return e; }

    private static TextBlock Block(string style, string text) => new TextBlock { Text = text }.Themed(FrameworkElement.StyleProperty, style);
    public static TextBlock Label(string text = "") => Block("Label", text);
    public static TextBlock Quiet(string text = "") => Block("Quiet", text);
    public static TextBlock Bad(string text = "") => Block("Bad", text);
    public static TextBlock Heading(string text = "") => Block("Heading", text).With(t => AutomationProperties.SetHeadingLevel(t, AutomationHeadingLevel.Level2));
    public static TextBlock Wrapped(this TextBlock t) { t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.None; return t; }
    public static Rectangle Hairline() => new Rectangle { Height = 1, SnapsToDevicePixels = true }.Themed(Shape.FillProperty, "Rule");

    public static Button Button(string text, Action click, string? style = null, string? id = null)
    {
        var b = new Button { Content = text };
        if (style is not null) b.SetResourceReference(FrameworkElement.StyleProperty, style);
        b.Click += (_, _) => click();
        if (id is not null) b.Tagged(id);
        return b;
    }
    public static ToggleButton Toggle(string text, bool on, Action<bool> changed, string? id = null)
    {
        var b = new Switch { Content = text, IsChecked = on }.Themed(FrameworkElement.StyleProperty, "Toggle");
        b.Toggled += () => changed(b.IsChecked == true);
        if (id is not null) b.Tagged(id);
        return b;
    }
    public static CheckBox Check(string text, bool on, Action<bool> changed) { var c = new Tick { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = on }.Named(text); c.SetResourceReference(FrameworkElement.StyleProperty, typeof(CheckBox)); c.Toggled += () => changed(c.IsChecked == true); return c; }

    /// <summary>A row of alternatives where exactly one is on.</summary>
    public static WrapPanel Choices<T>(string name, IEnumerable<(string Text, T Value)> options, T current, Action<T> pick) where T : notnull
    {
        var p = new WrapPanel().Named(name); var all = new List<ToggleButton>();
        foreach (var (text, value) in options)
        {
            ToggleButton b = null!;
            b = Toggle(text, Equals(value, current), _ => { foreach (var x in all) x.IsChecked = ReferenceEquals(x, b); pick(value); }).Named($"{name}: {text}");
            b.Margin = new Thickness(0, 0, 4, 4); all.Add(b); p.Children.Add(b);
        }
        return p;
    }

    // Icons share one 16-unit grid and one stroke.
    public const string Pin = "M6,2 H10 L9.4,6.5 L12,9 H4 L6.6,6.5 Z M8,9 V14", Minus = "M3,8 H13", Cross = "M4,4 L12,12 M12,4 L4,12", Back = "M9.5,3.5 L5,8 L9.500,12.500", More = "M3,5 H13 M3,8 H13 M3,11 H13",
        Star = "M8,2.500 L9.7,6 L13.5,6.500 L10.700,9.100 L11.400,12.900 L8,11.100 L4.600,12.900 L5.300,9.100 L2.500,6.500 L6.300,6 Z", Plus = "M8,3 V13 M3,8 H13", Tick = "M3,8.500 L6.300,11.800 L13,5", Down = "M4,6 L8,10 L12,6", Up = "M4,10 L8,6 L12,10",
        ListLines = "M3,4 H13 M3,8 H13 M3,12 H13", GridBoxes = "M3,3 H7 V7 H3 Z M9,3 H13 V7 H9 Z M3,9 H7 V13 H3 Z M9,9 H13 V13 H9 Z", Search = "M7,3 A4,4 0 1 1 6.990,3 Z M10,10 L13.5,13.5", Undo = "M6,3.500 L3,6.500 L6,9.500 M3,6.500 H10 A3,3 0 0 1 10,12.500 H7";

    public static Path Icon(string data, FrameworkElement host)
    {
        var p = new Path { Data = Geometry.Parse(data), Width = 16, Height = 16, StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        p.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = host });
        return p;
    }
    public static Button IconButton(string icon, string name, Action click, string? id = null) { var b = Button("", click, "Icon", id).Named(name, name); b.Content = Icon(icon, b); return b; }
    public static ToggleButton IconToggle(string icon, string name, Action<bool> changed, string? id = null) { var b = Toggle("", false, changed, id).Named(name, name); b.SetResourceReference(FrameworkElement.StyleProperty, "IconToggle"); b.Content = Icon(icon, b); return b; }
    public static void SetIcon(ContentControl b, string icon) { if (b.Content is Path p) p.Data = Geometry.Parse(icon); }

    public static void Menu(FrameworkElement over, params object?[] items)
    {
        var m = new ContextMenu { PlacementTarget = over, Placement = PlacementMode.Bottom };
        foreach (var i in items) if (i is not null) m.Items.Add(i is string ? new Separator() : i);
        m.IsOpen = true;
    }
    public static MenuItem Item(string text, Action click, bool ticked = false, string? keys = null, bool enabled = true) { var i = new MenuItem { Header = text.Replace("_", "__"), IsChecked = ticked, InputGestureText = keys ?? "", IsEnabled = enabled }; i.Click += (_, _) => click(); return i; }

    /// <summary>A text field that reports its value on Enter or when focus leaves, never on each key.</summary>
    public static TextBox Field(string name, string value, Action<string> commit, string? hint = null, string? id = null)
    {
        var t = new TextBox { Text = value, Tag = hint }.Named(name).Tagged(id ?? name);
        var last = value;
        void Commit() { if (t.Text != last) { last = t.Text; commit(t.Text); } }
        t.LostKeyboardFocus += (_, _) => Commit();
        t.KeyDown += (_, e) => { if (e.Key == Key.Enter && !t.AcceptsReturn) { Commit(); t.SelectAll(); e.Handled = true; } };
        return t;
    }

    public static bool TryNumber(string s, out double v) => double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && double.IsFinite(v);
    public static string Number(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>A toggle that reports every user change. Screen readers toggle without a click, so Click alone would miss them.</summary>
public sealed class Switch : ToggleButton { public event Action? Toggled; protected override void OnToggle() { base.OnToggle(); Toggled?.Invoke(); } }
public sealed class Tick : CheckBox { public event Action? Toggled; protected override void OnToggle() { base.OnToggle(); Toggled?.Invoke(); } }

/// <summary>A slider tied to an exact numeric field. Dragging, typing and arrow keys all lead to the same value.</summary>
public sealed class NumberRow : Grid
{
    private readonly Slider _slider; private readonly TextBox _box; private bool _quiet;
    private readonly double _min, _max;
    public event Action<double>? Changed;

    public NumberRow(string name, double min, double max, double value, double step, string? unit = null, bool ends = false, bool snap = false)
    {
        (_min, _max) = (min, max);
        foreach (var w in (GridLength[])[new(78 * Math.Min(1.4, Theme.TextScale)), ends ? new(34) : new(0), new(1, GridUnitType.Star), ends ? new(38) : new(0), new(62 * Math.Min(1.4, Theme.TextScale))]) ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        MinHeight = 34; Margin = new Thickness(Kit.Gutter, 0, Kit.Gutter, 0);
        Children.Add(Kit.Quiet(name).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.ToolTip = name; }));
        if (ends)
        {
            Children.Add(Kit.Quiet(Kit.Number(min)).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.TextAlignment = TextAlignment.Right; }).Pad(0, 0, 6, 0).At(1));
            Children.Add(Kit.Quiet(Kit.Number(max)).With(t => t.VerticalAlignment = VerticalAlignment.Center).Pad(6, 0, 0, 0).At(3));
        }
        _slider = new Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step * 10, Value = value, IsSnapToTickEnabled = snap, TickFrequency = step, Margin = new Thickness(0, 0, ends ? 0 : 8, 0) }.Named(name).Tagged(name + " slider").At(2);
        _box = Kit.Field(name + " value", Text(value), s => { if (Kit.TryNumber(s.TrimEnd('p', 'x', 't', '%', ' '), out var v)) Set(Math.Clamp(v, _min, _max), true); else Set(Value, false); }).At(4);
        _box.TextAlignment = TextAlignment.Right; _box.VerticalAlignment = VerticalAlignment.Center;
        if (unit is not null) _box.ToolTip = unit;
        _slider.ValueChanged += (_, e) => { if (_quiet) return; Value = Math.Round(e.NewValue / step) * step is var v && snap ? v : Math.Round(e.NewValue, 2); _box.Text = Text(Value); Changed?.Invoke(Value); };
        // The box steps with the arrow keys too.
        _box.PreviewKeyDown += (_, e) => { if (e.Key is Key.Up or Key.Down) { Set(Math.Clamp(Value + (e.Key == Key.Up ? step : -step) * (Keyboard.Modifiers == ModifierKeys.Shift ? 10 : 1), _min, _max), true); e.Handled = true; } };
        Children.Add(_slider); Children.Add(_box); Value = value;
    }

    public double Value { get; private set; }
    private static string Text(double v) => Kit.Number(v);
    public void Set(double v, bool tell) { Value = v; _quiet = true; _slider.Value = v; _quiet = false; _box.Text = Text(v); if (tell) Changed?.Invoke(v); }
}

/// <summary>A titled block that folds away.</summary>
public sealed class Section : StackPanel
{
    private readonly UIElement _body; private readonly ToggleButton _head; private readonly Path _arrow;
    public Section(string title, UIElement body, bool open, Action<bool>? remember = null)
    {
        _body = body;
        _head = new Switch { IsChecked = open, HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent }.Themed(StyleProperty, "Base").Named(title);
        _head.Height = double.NaN; _head.MinHeight = 34; _head.Padding = new Thickness(Kit.Gutter, 0, 12, 0);
        var row = new DockPanel(); _arrow = Kit.Icon(Kit.Down, _head); DockPanel.SetDock(_arrow, Dock.Right);
        row.Children.Add(_arrow); row.Children.Add(Kit.Heading(title)); _head.Content = row;
        ((Switch)_head).Toggled += () => { Apply(); remember?.Invoke(_head.IsChecked == true); };
        Children.Add(Kit.Hairline()); Children.Add(_head); Children.Add(body); Apply();
    }
    private void Apply() { var on = _head.IsChecked == true; _body.Show(on); _arrow.Data = Geometry.Parse(on ? Kit.Up : Kit.Down); AutomationProperties.SetHelpText(_head, on ? "Expanded" : "Collapsed"); }
}
