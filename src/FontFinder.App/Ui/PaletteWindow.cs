using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using FontFinder.App.Model;
using FontFinder.App.Shell;
using FontFinder.Core.Library;

namespace FontFinder.App.Ui;

/// <summary>The floating palette. Showing, pinning, scanning and picking rows leave the editor focused; only text fields and menus take focus.</summary>
public sealed class PaletteWindow : Window
{
    private const int HotKeyId = 1; private const double BarHeight = 36;
    private readonly AppModel _model; private readonly Stack<Sheet> _stack = new(); private readonly Grid _host = new(); private readonly StackPanel _head = new(); private readonly StackPanel _foot = new();
    private readonly TextBlock _title = Kit.Heading("Font Finder"), _notice = Kit.Label().Wrapped(), _picked = Kit.Label(), _scan = Kit.Quiet(), _hint = Kit.Quiet("Preview text"); private readonly Button _back, _noticeAct, _compare, _more; private readonly ToggleButton _pin, _collapse;
    private readonly Border _noticeBar, _bulk; private readonly TextBox _text; private readonly NumberRow _size; private readonly Button _unit; private TypePanel? _type; private readonly ToggleButton _typeToggle; private readonly Grid _strip; private readonly StackPanel _typeHost = new();
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(8) }; private Notice? _current; private string? _ownText;
    private IntPtr _hwnd; private Tray? _tray; private Placement? _place; private bool _passive, _collapsed, _quitting, _suspended; private int _expandedHeight, _normalWidth; private static uint _taskbar;
    public ListSheet List { get; }
    public Shortcut Shortcut { get; private set; }
    public string? ShortcutProblem { get; private set; }
    /// <summary>When the palette last became visible and drew, for measurements.</summary>
    public event Action? Revealed;

    public PaletteWindow(AppModel model)
    {
        _model = model; Title = "Font Finder"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.CanResize; MinWidth = 320; MinHeight = BarHeight; ShowActivated = false; UseLayoutRounding = true; SnapsToDevicePixels = true; AllowDrop = true; WindowStartupLocation = WindowStartupLocation.Manual;
        SetResourceReference(BackgroundProperty, "Field"); SetResourceReference(ForegroundProperty, "Ink"); FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = BarHeight - 6, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0, 0, 0, 1), UseAeroCaptionButtons = false, CornerRadius = default });

        // Title bar
        _back = Kit.IconButton(Kit.Back, "Back", () => Back(), "Back"); _more = Kit.IconButton(Kit.More, "Menu", Menu, "Menu");
        _pin = Kit.IconToggle(Kit.Pin, "Keep on top", Pin, "Pin"); _collapse = Kit.IconToggle(Kit.Minus, "Collapse to a strip", Collapse, "Collapse"); var hide = Kit.IconButton(Kit.Cross, "Hide", HidePalette, "Hide");
        var bar = new DockPanel { Height = BarHeight * Math.Min(1.3, Theme.TextScale), LastChildFill = true }; foreach (var b in (FrameworkElement[])[hide, _collapse, _pin, _more]) { b.Width = 32; b.Height = 28; b.Margin = new Thickness(0, 0, 2, 0); WindowChrome.SetIsHitTestVisibleInChrome(b, true); DockPanel.SetDock(b, Dock.Right); bar.Children.Add(b); }
        hide.Margin = new Thickness(0, 0, 6, 0); WindowChrome.SetIsHitTestVisibleInChrome(_back, true); _back.Margin = new Thickness(6, 0, -8, 0); DockPanel.SetDock(_back, Dock.Left); bar.Children.Add(_back); _title.VerticalAlignment = VerticalAlignment.Center; _title.Margin = new Thickness(Kit.Gutter, 0, 8, 0); bar.Children.Add(_title); AutomationProperties.SetHeadingLevel(_title, AutomationHeadingLevel.Level1);

        // Sample
        var labels = new DockPanel { Margin = new Thickness(Kit.Gutter, 2, 8, 0) }; _typeToggle = Kit.Toggle("Type settings", false, ShowType, "Type settings"); _typeToggle.SetResourceReference(StyleProperty, "Toggle"); _typeToggle.MinHeight = 24; _typeToggle.Margin = new Thickness(4, 0, 0, 0);
        Button samples = null!; samples = Kit.Button("Samples", () => SampleMenu(samples), "Plain", "Samples"); foreach (var b in (FrameworkElement[])[_typeToggle, samples]) { DockPanel.SetDock(b, Dock.Right); labels.Children.Add(b); } _hint.VerticalAlignment = VerticalAlignment.Center; labels.Children.Add(_hint);
        _text = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 76 * Theme.TextScale, MinHeight = 34, Tag = "Type or paste your line", Margin = new Thickness(Kit.Gutter - 9, 2, 8, 2), VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(6, 5, 6, 5), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, UndoLimit = 50 }.Named("Preview text").Tagged("Preview text"); _text.SetResourceReference(BackgroundProperty, "Field"); _text.FontSize = 15 * Theme.TextScale; _text.BorderBrush = Brushes.Transparent;
        SpellCheck.SetIsEnabled(_text, false); _text.TextChanged += (_, _) => { if (_text.IsKeyboardFocused) _ownText = null; var t = _text.Text; _model.SetSample(s => s with { Text = t }); };
        _size = new NumberRow("Size", 6, 200, Shown(model.Sample), 1); _size.Changed += v => _model.SetSample(s => s with { SizePx = s.Points ? v / 0.75 : v }); _size.Margin = new Thickness(Kit.Gutter, 0, 0, 0); _unit = Kit.Button(Unit, SwitchUnit, "Plain", "Unit"); _unit.Width = 34 * Theme.TextScale; UnitName(); _unit.VerticalAlignment = VerticalAlignment.Center;
        var size = new DockPanel { Margin = new Thickness(0, 0, 8, 4) }; DockPanel.SetDock(_unit, Dock.Right); size.Children.Add(_unit); size.Children.Add(_size);
        foreach (UIElement e in (UIElement[])[labels, _text, size, _typeHost, new Ruler(model)]) _head.Children.Add(e);

        // Notices, bulk actions and the shortlist strip
        _noticeAct = Kit.Button("", () => { var run = _current?.Run; Dismiss(); run?.Invoke(); }, "Plain", "Notice action"); var close = Kit.IconButton("M5,5 L11,11 M11,5 L5,11", "Dismiss", Dismiss); var note = new DockPanel { Margin = new Thickness(Kit.Gutter, 6, 6, 6) }; foreach (var b in (FrameworkElement[])[close, _noticeAct]) { DockPanel.SetDock(b, Dock.Right); b.VerticalAlignment = VerticalAlignment.Center; note.Children.Add(b); } _notice.VerticalAlignment = VerticalAlignment.Center; note.Children.Add(_notice); AutomationProperties.SetLiveSetting(_notice, AutomationLiveSetting.Polite); _notice.Tagged("Notice");
        _noticeBar = new Border { Child = note, BorderThickness = new Thickness(0, 1, 0, 0), Visibility = Visibility.Collapsed }.Themed(Border.BackgroundProperty, "Well").Themed(Border.BorderBrushProperty, "Rule"); _noticeTimer.Tick += (_, _) => Dismiss();
        _bulk = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Visibility = Visibility.Collapsed }.Themed(Border.BorderBrushProperty, "Rule");
        _compare = Kit.Button("", () => Open(new CompareSheet(model, this)), "Primary", "Compare"); _strip = new Grid { Margin = new Thickness(Kit.Gutter, 8, 8, 8), MinHeight = 32 }; _strip.ColumnDefinitions.Add(new ColumnDefinition()); _strip.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); _picked.VerticalAlignment = VerticalAlignment.Center; _picked.Tagged("Shortlist count"); AutomationProperties.SetLiveSetting(_picked, AutomationLiveSetting.Polite); _strip.Children.Add(_picked); _strip.Children.Add(_compare.At(1));
        _scan.Margin = new Thickness(Kit.Gutter, 6, 8, 0); _scan.Show(false);
        foreach (UIElement e in (UIElement[])[_noticeBar, _bulk, Kit.Hairline(), _scan, _strip]) _foot.Children.Add(e);

        var root = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); DockPanel.SetDock(_head, Dock.Top); DockPanel.SetDock(_foot, Dock.Bottom); root.Children.Add(bar); root.Children.Add(_head); root.Children.Add(_foot); root.Children.Add(_host);
        Content = new Border { Child = root, BorderThickness = new Thickness(1) }.Themed(Border.BorderBrushProperty, "Edge");
        List = new ListSheet(model, this); _stack.Push(List); _host.Children.Add(List); List.SelectionChanged += Bulk;

        model.ShortlistChanged += Strip; model.Noticed += Say; model.ProgressChanged += Progress; model.SampleChanged += SampleState; Strip(); Bar(); SampleState();
        Shortcut = Shortcut.Parse(model.Library.Get("shortcut")); PreviewKeyDown += Keys; Drop += OnDropped; DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; };
        PreviewGotKeyboardFocus += (_, e) => { if (_passive && !IsActive) e.Handled = true; }; Activated += (_, _) => _passive = false;
        DpiChanged += (_, _) => _model.NotifyLook(); IsVisibleChanged += (_, _) => _model.SetVisible(IsVisible);
    }

    // Pages
    private Sheet Front => _stack.Peek();
    public void Open(Sheet s)
    {
        if (_collapsed) Collapse(false);
        Front.Visibility = Visibility.Collapsed; if (_stack.Count > 6) { var keep = _stack.Reverse().Take(5).ToArray(); foreach (var x in _stack.Except(keep)) { x.Closed(); _host.Children.Remove(x); } _stack.Clear(); foreach (var x in keep) _stack.Push(x); }
        _stack.Push(s); _host.Children.Add(s); s.Opened(); Resize(s); Bar(); if (IsActive) Dispatcher.BeginInvoke(DispatcherPriority.Input, () => { if (ReferenceEquals(Front, s) && !s.IsKeyboardFocusWithin) s.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); });
    }
    public void Home() { while (Front != List && Back()) { } }
    public bool Back()
    {
        if (_stack.Count < 2) return false;
        var s = _stack.Pop(); s.Closed(); _host.Children.Remove(s); Front.Visibility = Visibility.Visible; Resize(Front); Bar(); if (IsActive && Front == List) List.FocusList(); return true;
    }
    private void Resize(Sheet s)
    {
        if (_place is null || !Native.GetWindowRect(_hwnd, out var r)) return; var want = (int)(s.PreferredWidth * VisualTreeHelper.GetDpi(this).DpiScaleX);
        if (want > 0 && r.Width < want) { _normalWidth = r.Width; _place.Resize(want, r.Height); } else if (want == 0 && _normalWidth > 0 && !_stack.Any(x => x.PreferredWidth > 0)) { _place.Resize(_normalWidth, r.Height); _normalWidth = 0; }
    }
    private void Bar() { _title.Text = Front.Title; _back.Show(_stack.Count > 1); }

    // Sample
    private double Shown(Sample s) => Math.Round(s.Points ? s.SizePx * 0.75 : s.SizePx, 2);
    private string Unit => _model.Sample.Points ? "pt" : "px";
    private void UnitName() => _unit.Named($"Unit: {(_model.Sample.Points ? "points" : "pixels")}. Switch", "Switch between pixels and points");
    private void SwitchUnit() { _model.SetSample(s => s with { Points = !s.Points }); _unit.Content = Unit; UnitName(); _size.Set(Shown(_model.Sample), false); }
    private void ShowType(bool on) { _typeToggle.IsChecked = on; _typeHost.Children.Clear(); _type = on ? new TypePanel(_model) : null; if (_type is not null) _typeHost.Children.Add(new ScrollViewer { Content = _type, MaxHeight = Math.Max(140, ActualHeight * 0.45), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, CanContentScroll = false }); }
    private void SampleState() { _hint.Text = _model.IsPlaceholder ? "Preview text · showing a placeholder" : _ownText is not null ? "Preview text · sample" : "Preview text"; if (!_size.IsKeyboardFocusWithin && Math.Abs(_size.Value - Shown(_model.Sample)) > 0.01) _size.Set(Shown(_model.Sample), false); }
    public void SetText(string text) => _text.Text = text;
    private void SampleMenu(Button over)
    {
        void Use(string t) { _ownText ??= _text.Text; _text.Text = t; SampleState(); }
        Activate(); var items = new List<object?>(); if (_ownText is { Length: > 0 } mine) { items.Add(Kit.Item("Back to your text", () => { _ownText = null; _text.Text = mine; SampleState(); })); items.Add("-"); }
        items.AddRange(Samples.Basic.Select(s => Kit.Item(s.Name, () => Use(s.Text)))); items.Add("-"); items.AddRange(Samples.Scripts.Select(s => Kit.Item(s.Name, () => Use(s.Text)))); Kit.Menu(over, [.. items]);
    }

    private void Menu()
    {
        Activate();
        Kit.Menu(_more, Kit.Item("Projects", () => Open(new ProjectsSheet(_model, this))), Kit.Item("Fonts and folders", () => Open(new FontsSheet(_model, this))), Kit.Item("Settings", () => Open(new SettingsSheet(_model, this))), "-",
            _model.Library.UndoLabel is { } u ? Kit.Item("Undo: " + u, () => _model.Library.Undo(), keys: "Ctrl+Z") : null, Kit.Item("Check for font changes", () => _ = _model.Indexer.ReconcileAsync()), "-", Kit.Item("Hide", HidePalette, keys: ShortcutProblem is null ? Shortcut.ToString() : ""), Kit.Item("Quit Font Finder", Quit));
    }

    // Footer
    private void Strip() { var n = _model.Shortlist.Count; _picked.Text = n == 0 ? "Shortlist is empty" : $"{n} shortlisted"; _compare.Show(n > 0); _compare.Content = n == 1 ? "View" : $"Compare {Math.Min(4, n)}"; if (_collapsed) _title.Text = n > 0 ? $"Font Finder · {n} shortlisted" : "Font Finder"; }
    private void Progress() { var p = _model.Progress; _scan.Show(p.Running && p.Total > 0); _scan.Text = _model.Indexer.Paused ? $"Paused at {p.Done:N0} of {p.Total:N0} fonts" : $"Reading fonts: {p.Done:N0} of {p.Total:N0}"; }
    private void Bulk()
    {
        var rows = List.Selected; _bulk.Show(rows.Count > 1); if (rows.Count < 2) return; var p = new WrapPanel { Margin = new Thickness(Kit.Gutter, 6, 8, 6) }; p.Children.Add(Kit.Label($"{rows.Count} selected").With(t => t.VerticalAlignment = VerticalAlignment.Center).Pad(0, 0, 10, 0));
        void Act(string t, Action a) => p.Children.Add(Kit.Button(t, a).Pad(0, 0, 6, 0)); FaceId[] faces = [.. rows.SelectMany(r => r.Family.Faces).Select(f => f.Id).Distinct()];
        Act("Tag", () => Open(new TagSheet(_model, this, rows))); Act("Favorite", () => { _model.Library.SetFavorite(faces, true); _model.SayUndo(); }); Act("Shortlist", () => _model.Add([.. rows.Select(r => r.Pick)])); Act("Delete", () => Open(new DeleteSheet(_model, this, rows.Select(r => r.Family)))); _bulk.Child = p;
    }
    private void Say(Notice n) { _current = n; _notice.Text = n.Text; _noticeAct.Content = n.Action; _noticeAct.Show(n.Action is not null); _noticeBar.Show(true); (UIElementAutomationPeerOf(_notice))?.RaiseAutomationEvent(System.Windows.Automation.Peers.AutomationEvents.LiveRegionChanged); _noticeTimer.Stop(); _noticeTimer.Interval = TimeSpan.FromSeconds(n.Action is null ? 5 : 12); _noticeTimer.Start(); }
    private static System.Windows.Automation.Peers.AutomationPeer? UIElementAutomationPeerOf(UIElement e) => System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(e) ?? System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(e);
    private void Dismiss() { _noticeTimer.Stop(); _current = null; _noticeBar.Show(false); }

    /// <summary>Copies only when asked. Another program may hold the clipboard for a moment, so it is tried a few times.</summary>
    public async void Copy(string text, string what)
    {
        for (var i = 0; i < 6; i++) { try { Clipboard.SetDataObject(text, true); _model.Say($"Copied the {what}: {(text.Contains('\n') ? text.Split('\n')[0].Trim() : text)}"); return; } catch (COMException) { await Task.Delay(60); } }
        _model.Say("Another program is using the clipboard. Try again.");
    }

    // Keys. None of these are single letters, so they cannot fire while typing.
    private void Keys(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.ImeProcessed) return;
        if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
        {
            if (Front.Escape()) { } else if (_stack.Count > 1) Back(); else if (_type is not null) ShowType(false); else if (List.Selected.Count > 1) List.List.UnselectAll(); else HidePalette();
            e.Handled = true; return;
        }
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        switch (e.Key)
        {
            case Key.F: while (Back()) { } List.FocusFind(); break;
            case Key.E: _text.Focus(); _text.SelectAll(); break;
            case Key.D1: if (_model.Shortlist.Count > 0) Open(new CompareSheet(_model, this)); break;
            case Key.Z when Keyboard.FocusedElement is not TextBoxBase: if (_model.Library.UndoLabel is { } u) { _model.Library.Undo(); _model.Say("Undone: " + u); } break;
            case Key.OemComma: Open(new SettingsSheet(_model, this)); break;
            case Key.Q: Quit(); break;
            default: return;
        }
        e.Handled = true;
    }
    private void OnDropped(object sender, DragEventArgs e) { if (e.Data.GetData(DataFormats.FileDrop) is string[] paths) _model.AddSources(paths); }

    // Window
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e); _hwnd = new WindowInteropHelper(this).Handle; HwndSource.FromHwnd(_hwnd)!.AddHook(Hook); _taskbar = Native.RegisterWindowMessage("TaskbarCreated"); Native.DwmSetWindowAttribute(_hwnd, 33, 2, 4); Dark();
        _place = new Placement(_model.Library, _hwnd); _place.Restore(); _tray = new Tray(_hwnd); _tray.Add(); Topmost = _model.Library.Get("pin") != "0"; _pin.IsChecked = Topmost; Register();
        SystemParameters.StaticPropertyChanged += (_, a) => { if (a.PropertyName == nameof(SystemParameters.HighContrast)) Dispatcher.BeginInvoke(ApplyTheme); };
    }
    private void Dark() => Native.DwmSetWindowAttribute(_hwnd, 20, Theme.Dark ? 1 : 0, 4);
    public void ApplyTheme() { Theme.Apply(Application.Current.Resources, _model.Library.Get("theme") ?? "System"); Dark(); _model.NotifyLook(); }
    private void Pin(bool on) { Topmost = on; _model.Library.Set("pin", on ? "1" : "0"); _pin.Named(on ? "Stop keeping on top" : "Keep on top", on ? "On top of other windows" : "Keep on top"); }

    private void Collapse(bool on)
    {
        if (_collapsed == on || !Native.GetWindowRect(_hwnd, out var r)) return; _collapse.IsChecked = on; _collapsed = on;
        foreach (UIElement x in (UIElement[])[_head, _foot, _host]) x.Show(!on); _collapse.Named(on ? "Expand" : "Collapse to a strip", on ? "Expand" : "Collapse to a strip");
        if (on) { _expandedHeight = r.Height; Native.SetWindowPos(_hwnd, 0, r.Left, r.Top, r.Width, (int)((BarHeight * Math.Min(1.3, Theme.TextScale) + 2) * VisualTreeHelper.GetDpi(this).DpiScaleY), Native.SWP_NOZORDER | Native.SWP_NOACTIVATE); Strip(); } else { _place!.Resize(r.Width, _expandedHeight); Bar(); }
    }

    /// <summary>Shows the palette over the editor without taking its focus.</summary>
    public void Peek()
    {
        if (IsVisible) return; ShowActivated = false; Show(); _place?.Rescue(); if (Topmost) Native.SetWindowPos(_hwnd, Native.Topmost, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); else Native.SetWindowPos(_hwnd, 0, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => Revealed?.Invoke());
    }
    public void Bring() { Peek(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); Native.SetForegroundWindow(_hwnd); _text.Focus(); }
    public void HidePalette()
    {
        SavePlace(); Hide(); _model.Engine.ReleaseFonts();
        if (ShortcutProblem is not null && _model.Library.Get("trayhint") != "1") _model.Library.Set("trayhint", "1");
    }
    private void SavePlace() { if (IsVisible) _place?.Save(_collapsed ? _expandedHeight : null, _normalWidth > 0 ? _normalWidth : null); }
    public void Quit() { _quitting = true; SavePlace(); Close(); }
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e) { if (!_quitting) { e.Cancel = true; HidePalette(); } base.OnClosing(e); }
    protected override void OnClosed(EventArgs e) { Native.UnregisterHotKey(_hwnd, HotKeyId); _tray?.Dispose(); base.OnClosed(e); Application.Current.Shutdown(); }

    // Shortcut
    private void Register()
    {
        Native.UnregisterHotKey(_hwnd, HotKeyId); if (_suspended) return; const uint noRepeat = 0x4000;
        ShortcutProblem = Native.RegisterHotKey(_hwnd, HotKeyId, (uint)Shortcut.Modifiers | noRepeat, Shortcut.VirtualKey) ? null : $"{Shortcut} is already used by Windows or another program. Choose different keys. Until then, use the icon near the clock.";
        if (ShortcutProblem is { } p) _model.Say(p, "Choose keys", () => Open(new SettingsSheet(_model, this)));
    }
    public void SetShortcut(Shortcut s) { Shortcut = s; _model.Library.Set("shortcut", s.ToString()); var held = _suspended; _suspended = false; Register(); _suspended = held; if (held) Native.UnregisterHotKey(_hwnd, HotKeyId); }
    public void SuspendShortcut(bool on) { _suspended = on; if (on) Native.UnregisterHotKey(_hwnd, HotKeyId); else Register(); }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        switch (msg)
        {
            case Native.WM_HOTKEY when w == HotKeyId: if (IsVisible) HidePalette(); else if (_model.Library.Get("focus") == "1") Bring(); else Peek(); handled = true; break;
            case Tray.Message when (l & 0xFFFF) == 0x202: if (IsVisible) HidePalette(); else Bring(); handled = true; break;
            case Tray.Message when (l & 0xFFFF) == 0x205: TrayMenu(); handled = true; break;
            case Native.WM_MOUSEACTIVATE when !IsActive && !WantsFocus(): _passive = true; handled = true; return Native.MA_NOACTIVATE;
            case Native.WM_DISPLAYCHANGE: Dispatcher.BeginInvoke(DispatcherPriority.Background, () => _place?.Rescue()); break;
            case Native.WM_EXITSIZEMOVE: SavePlace(); break;
            case Native.WM_FONTCHANGE: _model.Indexer.Nudge(); break;
            case Native.WM_POWERBROADCAST when w == 0x12 || w == 7: _model.Indexer.Nudge(4000); break;
            case Native.WM_DEVICECHANGE: _model.Indexer.Nudge(3000); break;
            case Native.WM_SETTINGCHANGE when Theme.Choice == "System" && Marshal.PtrToStringUni(l) == "ImmersiveColorSet": Dispatcher.BeginInvoke(ApplyTheme); break;
            case var m when m == _taskbar && _taskbar != 0: _tray?.Add(); break;
        }
        return 0;
    }

    /// <summary>Only a text field under the pointer takes focus from the editor.</summary>
    private bool WantsFocus()
    {
        if (!Native.GetCursorPos(out var p)) return true; var at = PointFromScreen(new Point(p.X, p.Y));
        for (var o = InputHitTest(at) as DependencyObject; o is not null; o = o is Visual ? VisualTreeHelper.GetParent(o) : null) if (o is TextBoxBase) return true;
        return false;
    }

    private void TrayMenu()
    {
        Native.SetForegroundWindow(_hwnd); var m = new ContextMenu { Placement = PlacementMode.MousePoint }; m.Items.Add(Kit.Item(IsVisible ? "Hide" : "Show", () => { if (IsVisible) HidePalette(); else Bring(); })); m.Items.Add(Kit.Item("Keep on top", () => { _pin.IsChecked = !Topmost; Pin(!Topmost); }, Topmost)); m.Items.Add(new Separator()); m.Items.Add(Kit.Item("Quit Font Finder", Quit)); m.IsOpen = true;
    }
}
