using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace FontFinder.App.Ui;

/// <summary>Colour roles from the design system, switched while running. High contrast uses the user's own system colours.</summary>
public static class Theme
{
    public static string Choice { get; private set; } = "System";
    public static bool Dark { get; private set; }
    public static uint InkArgb { get; private set; } = 0xFF161616;
    public static uint BadArgb { get; private set; } = 0xFFC4261D;
    public static uint FieldArgb { get; private set; } = 0xFFFFFFFF;
    public static double TextScale { get; private set; } = 1;

    public static void Apply(ResourceDictionary into, string choice)
    {
        Choice = choice;
        Dark = choice == "Dark" || choice == "System" && Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
        TextScale = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Accessibility", "TextScaleFactor", 100) is int t ? Math.Clamp(t / 100.0, 1, 2.25) : 1;
        void Set(string key, Color c) { var b = new SolidColorBrush(c); b.Freeze(); into[key] = b; }
        Color ink, field, bad;
        if (SystemParameters.HighContrast)
        {
            (ink, field) = (SystemColors.WindowTextColor, SystemColors.WindowColor); bad = SystemColors.HotTrackColor;
            Set("QuietInk", ink); Set("Rule", ink); Set("Edge", ink); Set("Well", field); Set("Hover", field);
            Dark = field.R + field.G + field.B < 384;
        }
        else if (Dark)
        {
            (ink, field, bad) = (Hex(0xF1F1F1), Hex(0x1B1B1B), Hex(0xFF8577));
            Set("QuietInk", Hex(0xA9A9A9)); Set("Rule", Hex(0x383838)); Set("Edge", Hex(0x4A4A4A)); Set("Well", Hex(0x2C2C2C)); Set("Hover", Hex(0x232323));
        }
        else
        {
            (ink, field, bad) = (Hex(0x161616), Hex(0xFFFFFF), Hex(0xC4261D));
            Set("QuietInk", Hex(0x5E5E5E)); Set("Rule", Hex(0xE2E2E2)); Set("Edge", Hex(0xC4C4C4)); Set("Well", Hex(0xF1F1F1)); Set("Hover", Hex(0xF8F8F8));
        }
        Set("Ink", ink); Set("Field", field); Set("BadInk", bad);
        (InkArgb, FieldArgb, BadArgb) = (Argb(ink), Argb(field), Argb(bad));
        into["Text"] = 13 * TextScale; into["Small"] = 12 * TextScale;
    }

    private static Color Hex(uint v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    public static uint Argb(Color c) => (uint)(c.A << 24 | c.R << 16 | c.G << 8 | c.B);
}
