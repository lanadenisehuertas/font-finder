using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace FontFinder.App.Ui;

/// <summary>A virtualizing list or grid of equally tall cells. Only visible rows and a small buffer exist.</summary>
public sealed class UniformPanel : VirtualizingPanel, IScrollInfo
{
    private const int Buffer = 2;
    private double _itemHeight = 90, _minWidth; private Size _extent, _viewport; private Point _offset;

    public double ItemHeight { get => _itemHeight; set { if (_itemHeight == value) return; var top = _offset.Y / _itemHeight; _itemHeight = value; _offset.Y = top * value; InvalidateMeasure(); } }
    /// <summary>0 gives one column; otherwise as many as fit.</summary>
    public double MinItemWidth { get => _minWidth; set { if (_minWidth != value) { _minWidth = value; InvalidateMeasure(); } } }
    public int Columns { get; private set; } = 1;
    public int PerPage => Math.Max(1, (int)(_viewport.Height / _itemHeight)) * Columns;

    protected override Size MeasureOverride(Size available)
    {
        var owner = ItemsControl.GetItemsOwner(this); var count = owner?.Items.Count ?? 0;
        var width = double.IsInfinity(available.Width) ? 380 : available.Width; var height = double.IsInfinity(available.Height) ? 600 : available.Height;
        Columns = _minWidth <= 0 ? 1 : Math.Max(1, (int)(width / _minWidth));
        var rows = (count + Columns - 1) / Columns;
        var extent = new Size(width, rows * _itemHeight); var viewport = new Size(width, height);
        _offset.Y = Math.Clamp(_offset.Y, 0, Math.Max(0, extent.Height - viewport.Height));
        if (extent != _extent || viewport != _viewport) { (_extent, _viewport) = (extent, viewport); ScrollOwner?.InvalidateScrollInfo(); }

        var first = Math.Max(0, ((int)(_offset.Y / _itemHeight) - Buffer) * Columns);
        var last = Math.Min(count - 1, ((int)((_offset.Y + height) / _itemHeight) + Buffer + 1) * Columns - 1);
        var children = InternalChildren; var generator = (IRecyclingItemContainerGenerator)ItemContainerGenerator;
        if (ItemContainerGenerator is null) return viewport;

        for (var i = children.Count - 1; i >= 0; i--)
        {
            var at = new GeneratorPosition(i, 0); var index = generator.IndexFromGeneratorPosition(at);
            if (index >= first && index <= last || children[i].IsKeyboardFocusWithin && index >= 0) continue;
            generator.Recycle(at, 1); RemoveInternalChildRange(i, 1);
        }
        if (last >= first)
        {
            var start = generator.GeneratorPositionFromIndex(first); var slot = start.Offset == 0 ? start.Index : start.Index + 1;
            using (generator.StartAt(start, GeneratorDirection.Forward, true))
                for (var i = first; i <= last; i++, slot++)
                {
                    var child = (UIElement)generator.GenerateNext(out var isNew);
                    if (isNew || slot >= children.Count || !ReferenceEquals(children[slot], child))
                    {
                        if (slot >= children.Count) AddInternalChild(child); else InsertInternalChild(slot, child);
                        generator.PrepareItemContainer(child);
                    }
                }
        }
        var cell = new Size(width / Columns, _itemHeight);
        foreach (UIElement c in children) c.Measure(cell);
        return viewport;
    }

    protected override Size ArrangeOverride(Size final)
    {
        var generator = (IItemContainerGenerator)ItemContainerGenerator; var w = final.Width / Columns;
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var index = generator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
            InternalChildren[i].Arrange(new Rect(index % Columns * w, index / Columns * _itemHeight - _offset.Y, w, _itemHeight));
        }
        return final;
    }

    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
    {
        if (args.Action is System.Collections.Specialized.NotifyCollectionChangedAction.Remove or System.Collections.Specialized.NotifyCollectionChangedAction.Replace) RemoveInternalChildRange(args.Position.Index, args.ItemUICount);
        else if (args.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Move) RemoveInternalChildRange(args.OldPosition.Index, args.ItemUICount);
        InvalidateMeasure();
    }

    protected override void BringIndexIntoView(int index)
    {
        var top = index / Columns * _itemHeight;
        if (top < _offset.Y) SetVerticalOffset(top); else if (top + _itemHeight > _offset.Y + _viewport.Height) SetVerticalOffset(top + _itemHeight - _viewport.Height);
        UpdateLayout();
    }

    public bool CanVerticallyScroll { get; set; } public bool CanHorizontallyScroll { get; set; }
    public double ExtentWidth => _extent.Width; public double ExtentHeight => _extent.Height; public double ViewportWidth => _viewport.Width; public double ViewportHeight => _viewport.Height;
    public double HorizontalOffset => 0; public double VerticalOffset => _offset.Y; public ScrollViewer? ScrollOwner { get; set; }
    public void SetVerticalOffset(double y) { y = Math.Clamp(y, 0, Math.Max(0, _extent.Height - _viewport.Height)); if (y == _offset.Y) return; _offset.Y = y; ScrollOwner?.InvalidateScrollInfo(); InvalidateMeasure(); }
    public void SetHorizontalOffset(double x) { }
    public void LineUp() => SetVerticalOffset(_offset.Y - 24); public void LineDown() => SetVerticalOffset(_offset.Y + 24);
    public void PageUp() => SetVerticalOffset(_offset.Y - _viewport.Height); public void PageDown() => SetVerticalOffset(_offset.Y + _viewport.Height);
    private static double Wheel => Math.Max(1, SystemParameters.WheelScrollLines) * 28;
    public void MouseWheelUp() => SetVerticalOffset(_offset.Y - Wheel); public void MouseWheelDown() => SetVerticalOffset(_offset.Y + Wheel);
    public void LineLeft() { } public void LineRight() { } public void PageLeft() { } public void PageRight() { } public void MouseWheelLeft() { } public void MouseWheelRight() { }
    public Rect MakeVisible(Visual visual, Rect rectangle)
    {
        for (var i = 0; i < InternalChildren.Count; i++)
            if (InternalChildren[i].IsAncestorOf(visual) || ReferenceEquals(InternalChildren[i], visual)) { BringIndexIntoView(((IItemContainerGenerator)ItemContainerGenerator).IndexFromGeneratorPosition(new GeneratorPosition(i, 0))); break; }
        return rectangle;
    }
}
