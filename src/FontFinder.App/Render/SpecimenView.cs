using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using FontFinder.App.Model;

namespace FontFinder.App.Render;

/// <summary>Shows one specimen drawn by the type engine, with the target width marked. Asks for a new drawing only when something changed.</summary>
public sealed class SpecimenView : FrameworkElement
{
    private RenderRequest? _wanted;
    private RenderResult? _shown;
    private readonly AppModel _model;

    /// <summary>Builds the request for the width this view has.</summary>
    public Func<double, double, RenderRequest?>? Source { get; set; }
    public double Zoom { get; set; } = 1;
    /// <summary>Position of the target line in logical pixels before zoom; 0 hides it.</summary>
    public double Line { get; set; }
    public uint? Fill { get; set; }
    /// <summary>When set, the view takes the height of the drawing.</summary>
    public bool FitsHeight { get; set; }
    public event Action<RenderResult>? Drawn;
    public RenderResult? Result => _shown;

    public SpecimenView(AppModel model)
    {
        _model = model;
        ClipToBounds = true; Focusable = false; IsHitTestVisible = false; SnapsToDevicePixels = true;
        IsVisibleChanged += (_, _) => Refresh();
        SizeChanged += (_, e) => { if (e.WidthChanged || !FitsHeight) Refresh(); };
        Unloaded += (_, _) => { _model.Renderer.Cancel(this); _wanted = null; };
        Loaded += (_, _) => Refresh();
    }

    public void Clear() { _wanted = null; _shown = null; _model.Renderer.Cancel(this); InvalidateVisual(); }

    public void Refresh()
    {
        // Nothing is drawn while the palette is hidden or the view is off screen.
        if (!IsVisible || ActualWidth < 1 || Source is null) return;
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var request = Source(ActualWidth, scale);
        if (request is null) { Clear(); return; }
        if (_wanted?.Key == request.Key) { InvalidateVisual(); return; }
        _wanted = request;
        if (_model.Renderer.Request(this, request, r => { if (ReferenceEquals(_wanted, request)) Show(r); }) is { } ready) Show(ready);
    }

    private void Show(RenderResult r)
    {
        _shown = r;
        if (FitsHeight) InvalidateMeasure();
        InvalidateVisual();
        Drawn?.Invoke(r);
    }

    private double PixelScale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    protected override Size MeasureOverride(Size available)
    {
        var w = double.IsInfinity(available.Width) ? 0 : available.Width;
        return FitsHeight ? new Size(w, _shown?.Image is { } i ? i.PixelHeight / PixelScale : 40) : new Size(w, 0);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var area = new Rect(0, 0, ActualWidth, ActualHeight);
        if (Fill is { } fill) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(fill >> 24), (byte)(fill >> 16), (byte)(fill >> 8), (byte)fill)), null, area);
        if (_shown?.Image is { } image) dc.DrawImage(image, new Rect(0, 0, image.PixelWidth / PixelScale, image.PixelHeight / PixelScale));
        if (Line > 0 && Line * Zoom < ActualWidth && TryFindResource("Ink") is Brush ink)
        {
            dc.PushOpacity(0.45);
            var x = Math.Round(Line * Zoom * PixelScale) / PixelScale;
            dc.DrawRectangle(ink, null, new Rect(x, 0, 1 / PixelScale, ActualHeight));
            dc.Pop();
        }
    }

    protected override AutomationPeer? OnCreateAutomationPeer() => null;
}
