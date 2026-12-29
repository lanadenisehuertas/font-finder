using System.Windows;
using System.Windows.Controls;
using FontFinder.App.Model;
using FontFinder.Core.Type;

namespace FontFinder.App.Ui;

/// <summary>Shared type settings that are not needed all the time. Folds away under the size control.</summary>
public sealed class TypePanel : StackPanel
{
    private readonly AppModel _model;
    public TypePanel(AppModel model) { _model = model; Build(); }

    private void Build()
    {
        Children.Clear(); var s = _model.Sample; void Set(Func<Sample, Sample> f) => _model.SetSample(f);
        void Row(NumberRow r, Action<double> a) { r.Changed += a; Children.Add(r); }
        Row(new NumberRow("Tracking", -100, 400, s.Tracking, 1, "Thousandths of an em"), v => Set(x => x with { Tracking = v }));
        Row(new NumberRow("Line height", 0, 3, s.LineHeight, 0.05, "Multiple of the size. 0 uses the font's own spacing"), v => Set(x => x with { LineHeight = v }));
        Row(new NumberRow("Preview zoom", 50, 400, s.Zoom * 100, 5, "Percent. Zoom enlarges the picture, not the type size"), v => Set(x => x with { Zoom = v / 100 }));
        var box = new StackPanel { Margin = new Thickness(Kit.Gutter, 4, 8, 6) }; Children.Add(box);
        box.Children.Add(Kit.Choices("Case", [("As typed", TextCase.AsTyped), ("UPPER", TextCase.Upper), ("lower", TextCase.Lower), ("Title", TextCase.Title)], s.Case, c => Set(x => x with { Case = c })));
        box.Children.Add(Kit.Choices("Alignment", [("Left", TextAlign.Left), ("Center", TextAlign.Center), ("Right", TextAlign.Right)], s.Align, a => Set(x => x with { Align = a, Wrap = a != TextAlign.Left || x.Wrap })));
        var checks = new WrapPanel(); box.Children.Add(checks);
        void Check(string t, bool on, Action<bool> a, string tip) { var c = Kit.Check(t, on, a); c.Margin = new Thickness(0, 0, 16, 0); c.ToolTip = tip; checks.Children.Add(c); }
        Check("Target width", s.ShowWidth, on => Set(x => x with { ShowWidth = on }), "Mark a width on every specimen and flag lines that do not fit");
        Check("Wrap at the width", s.Wrap, on => Set(x => x with { Wrap = on }), "Break lines at the target width");
        Check("Shrink to fit", s.Fit, on => Set(x => x with { Fit = on }), "Reduce each specimen until it fits, and say at what size it does");
        Check("Show substitutes for missing characters", s.Fallback, on => Set(x => x with { Fallback = on }), "Draw missing characters in another font and name that font. They still count as missing");
        var colors = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) }; box.Children.Add(colors);
        void Color(string t, uint? now, Func<Sample, uint?, Sample> set)
        {
            colors.Children.Add(Kit.Quiet(t).With(l => l.VerticalAlignment = VerticalAlignment.Center).Pad(0, 0, 6, 0));
            var f = Kit.Field(t + " color", now is { } c ? $"#{c & 0xFFFFFF:X6}" : "", v => { v = v.Trim().TrimStart('#'); if (v.Length == 0) Set(x => set(x, null)); else if (v.Length == 6 && uint.TryParse(v, System.Globalization.NumberStyles.HexNumber, null, out var n)) Set(x => set(x, 0xFF000000 | n)); else _model.Say("Write a color as six digits, such as 1A4D2E."); }, "Theme");
            f.Width = 84 * Theme.TextScale; f.Margin = new Thickness(0, 0, 12, 0); colors.Children.Add(f);
        }
        Color("Text", s.Foreground, (x, c) => x with { Foreground = c }); Color("Background", s.Background, (x, c) => x with { Background = c });
        colors.Children.Add(Kit.Button("Reset all", () => { Set(x => new Sample { Text = x.Text, Grid = x.Grid, Points = x.Points }); Build(); }, "Plain", "Reset type settings"));
    }
}

public static class Samples
{
    public static readonly (string Name, string Text)[] Basic =
    [
        ("Wordmark", "Halden & Rowe"), ("Headline", "Fresh bread, every morning"),
        ("Paragraph", "The window opens at seven. By then the first loaves are cooling, the kettle is on, and somebody is already waiting outside with a paper bag and exact change."),
        ("Numbers", "0123456789  $12.50  €48  £9.99  ₱250  30%"), ("Punctuation", "“Quote” ‘single’ (round) [square] — – - … ! ? & @ # * / ; :"),
    ];
    public static readonly (string Name, string Text)[] Scripts =
    [
        ("Greek", "Ο καφές είναι ζεστός"), ("Cyrillic", "Свежий хлеб каждое утро"), ("Vietnamese", "Cà phê sữa đá mỗi sáng"), ("Arabic", "قهوة طازجة كل صباح ١٢٣"), ("Hebrew", "קפה טרי בכל בוקר"), ("Devanagari", "हर सुबह ताज़ी रोटी"), ("Bengali", "প্রতিদিন সকালে তাজা রুটি"),
        ("Tamil", "தினமும் காலை புதிய ரொட்டி"), ("Thai", "กาแฟสดทุกเช้า"), ("Japanese", "毎朝、焼きたてのパン"), ("Chinese", "每天早晨的新鲜面包"), ("Korean", "매일 아침 갓 구운 빵"), ("Emoji", "👩🏽‍💻 🇵🇭 ❤️ 🥖"),
    ];
}
