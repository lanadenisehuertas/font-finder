using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using FontFinder.App.Model;

namespace FontFinder.App.Ui;

/// <summary>A pixel ruler over the specimens. Its marker is the target width, set by dragging or with the arrow keys.</summary>
public sealed class Ruler : RangeBase
{
    private readonly AppModel _model; private bool _quiet = true;

    public Ruler(AppModel model)
    {
        _model = model; Height = 26 * Theme.TextScale; Focusable = true; Cursor = Cursors.SizeWE; Minimum = 20; Maximum = 4000; SmallChange = 1; LargeChange = 10;
        SetResourceReference(FocusVisualStyleProperty, "FocusInside");
        this.Named("Target width in pixels", "Drag to set the width your text must fit").Tagged("Target width");
        Update(); model.SampleChanged += Update;
    }

    private void Update() { _quiet = true; Value = _model.Sample.Width; _quiet = false; this.Show(_model.Sample.ShowWidth); InvalidateVisual(); }

    protected override void OnValueChanged(double old, double now) { InvalidateVisual(); if (!_quiet) _model.SetSample(s => s with { Width = Math.Round(now) }); }

    private void Drag(MouseEventArgs e) => Value = Math.Clamp(Math.Round((e.GetPosition(this).X - Kit.Gutter) / _model.Sample.Zoom), Minimum, Math.Min(Maximum, (ActualWidth - Kit.Gutter) / _model.Sample.Zoom));
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { CaptureMouse(); Drag(e); e.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Drag(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
    protected override void OnKeyDown(KeyEventArgs e)
    {
        var step = Keyboard.Modifiers == ModifierKeys.Shift ? 10 : 1;
        if (e.Key is Key.Left or Key.Down) Value -= step; else if (e.Key is Key.Right or Key.Up) Value += step; else return;
        e.Handled = true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        Brush quiet = (Brush)FindResource("QuietInk"), ink = (Brush)FindResource("Ink"), field = (Brush)FindResource("Field"), rule = (Brush)FindResource("Rule");
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip; var zoom = _model.Sample.Zoom; var px = 1 / dpi; double h = ActualHeight, w = ActualWidth;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        dc.DrawRectangle(rule, null, new Rect(0, 0, w, px)); dc.DrawRectangle(rule, null, new Rect(0, h - px, w, px));
        FormattedText Text(string s, Brush b) => new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Variable Text, Segoe UI"), 11 * Theme.TextScale, b, dpi);
        var step = zoom >= 3 ? 5 : zoom < 0.7 ? 20 : 10; var label = zoom < 0.7 ? 200 : 100;
        for (var v = 0; Kit.Gutter + v * zoom < w; v += step)
        {
            var x = Math.Round((Kit.Gutter + v * zoom) * dpi) / dpi; var major = v % label == 0;
            dc.DrawRectangle(quiet, null, new Rect(x, h - (major ? 9 : 5), px, major ? 9 : 5));
            if (major && v > 0) dc.DrawText(Text(v.ToString(), quiet), new Point(x + 3, 2));
        }
        var at = Kit.Gutter + Value * zoom; var beyond = at > w; var tag = Text(Kit.Number(Value) + (beyond ? " ›" : ""), field);
        var box = Math.Max(40, tag.Width + 12); var right = Math.Clamp(at, box, w);
        dc.DrawRectangle(ink, null, new Rect(right - box, 0, box, h));
        dc.DrawText(tag, new Point(right - box + (box - tag.Width) / 2, (h - tag.Height) / 2));
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new RangeBaseAutomationPeer(this);
}
