using System.Windows.Input;

namespace FontFinder.App.Shell;

/// <summary>A global key combination, stored as text such as “Ctrl+Alt+Shift+F”.</summary>
public readonly record struct Shortcut(ModifierKeys Modifiers, Key Key)
{
    public static readonly Shortcut Default = new(ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift, Key.F);
    public bool IsUsable => Key != Key.None && (Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0;
    public uint VirtualKey => (uint)KeyInterop.VirtualKeyFromKey(Key);

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        parts.Add(Key is >= Key.D0 and <= Key.D9 ? ((int)Key - (int)Key.D0).ToString() : Key.ToString());
        return string.Join('+', parts);
    }

    public static Shortcut Parse(string? text)
    {
        if (string.IsNullOrEmpty(text)) return Default;
        var m = ModifierKeys.None; var k = Key.None;
        foreach (var p in text.Split('+'))
            switch (p)
            {
                case "Win": m |= ModifierKeys.Windows; break;
                case "Ctrl": m |= ModifierKeys.Control; break;
                case "Alt": m |= ModifierKeys.Alt; break;
                case "Shift": m |= ModifierKeys.Shift; break;
                default: Enum.TryParse(p.Length == 1 && char.IsDigit(p[0]) ? "D" + p : p, out k); break;
            }
        return new Shortcut(m, k) is { IsUsable: true } s ? s : Default;
    }
}
