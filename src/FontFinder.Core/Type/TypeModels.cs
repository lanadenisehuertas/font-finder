namespace FontFinder.Core.Type;

/// <summary>One exact face: a file, the face index inside it and, for variable fonts, exact axis coordinates.</summary>
public sealed record FaceRef(string Path, int Index, long Stamp = 0, IReadOnlyDictionary<string, double>? Axes = null, bool InMemory = true)
{
    public string AxisKey => Axes is null || Axes.Count == 0
        ? ""
        : string.Join(",", Axes.OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => a.Key + "=" + a.Value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)));
    public string Key => $"{Path}|{Stamp}|{Index}|{AxisKey}";
}

public enum TextAlign { Left, Center, Right }
public enum TextCase { AsTyped, Upper, Lower, Title }

/// <summary>Everything that changes how a specimen looks, apart from the face.</summary>
public sealed record TypeSpec
{
    public string Text { get; init; } = "";
    /// <summary>Type size in logical pixels (1/96 inch).</summary>
    public double SizePx { get; init; } = 32;
    /// <summary>Thousandths of an em.</summary>
    public double Tracking { get; init; }
    /// <summary>Multiple of the type size; 0 uses the font's own line spacing.</summary>
    public double LineHeight { get; init; }
    public TextAlign Align { get; init; }
    public TextCase Case { get; init; }
    /// <summary>Target width in logical pixels; 0 means no wrapping.</summary>
    public double Width { get; init; }
    /// <summary>The width a single line is judged against. Kept with saved choices; it never changes shaping.</summary>
    public double Target { get; init; }
    public IReadOnlyDictionary<string, int> Features { get; init; } = new Dictionary<string, int>();
    public bool AllowFallback { get; init; }
    public uint Foreground { get; init; } = 0xFF1A1A1A;
    public uint Background { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string ShapedText => Case switch
    {
        TextCase.Upper => Text.ToUpper(System.Globalization.CultureInfo.CurrentCulture),
        TextCase.Lower => Text.ToLower(System.Globalization.CultureInfo.CurrentCulture),
        TextCase.Title => System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(Text.ToLower(System.Globalization.CultureInfo.CurrentCulture)),
        _ => Text,
    };
}

public sealed record Substitution(string Text, string Family);

/// <summary>The result of shaping a sample with one exact face.</summary>
public sealed record Measure
{
    public double Width { get; init; }
    public double Height { get; init; }
    public double Baseline { get; init; }
    public IReadOnlyList<double> LineWidths { get; init; } = [];
    public bool Overflows { get; init; }
    /// <summary>User-perceived characters that the exact face cannot draw.</summary>
    public IReadOnlyList<string> Missing { get; init; } = [];
    /// <summary>Sequences that shaped without an error but did not resolve to one form.</summary>
    public IReadOnlyList<string> Uncertain { get; init; } = [];
    public IReadOnlyList<Substitution> Substitutions { get; init; } = [];
    /// <summary>True when the text engine tried to fake a weight or slant. Never expected.</summary>
    public bool Synthesized { get; init; }
    public bool Supported => Missing.Count == 0 && Uncertain.Count == 0;
}

public sealed record Specimen(int PixelWidth, int PixelHeight, byte[] Bgra, Measure Measure);

public sealed class FontLoadException(string message, Exception? inner = null) : Exception(message, inner);
