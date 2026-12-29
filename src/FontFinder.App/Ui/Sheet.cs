using System.Windows;
using System.Windows.Controls;
using FontFinder.App.Model;

namespace FontFinder.App.Ui;

/// <summary>One page under the sample. The list is always at the bottom of the stack.</summary>
public abstract class Sheet : ContentControl
{
    protected Sheet(AppModel model, PaletteWindow window) { (Model, Palette) = (model, window); Focusable = false; IsTabStop = false; HorizontalContentAlignment = HorizontalAlignment.Stretch; VerticalContentAlignment = VerticalAlignment.Stretch; }
    protected AppModel Model { get; }
    protected PaletteWindow Palette { get; }
    public abstract string Title { get; }
    /// <summary>Wider than the palette, such as the comparison.</summary>
    public virtual double PreferredWidth => 0;
    public virtual void Opened() { }
    public virtual void Closed() { }
    /// <summary>Returns true when Escape closed something inside the page.</summary>
    public virtual bool Escape() => false;

    protected static ScrollViewer Scroller(UIElement content) => new() { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = false };
}
