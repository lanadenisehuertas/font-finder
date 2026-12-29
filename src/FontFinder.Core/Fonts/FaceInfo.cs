using System.Text.Json;
using System.Text.Json.Serialization;

namespace FontFinder.Core.Fonts;

public sealed record AxisInfo(string Tag, string Name, double Min, double Default, double Max, bool Hidden);
public sealed record InstanceInfo(string Name, double[] Coords);

/// <summary>What one face says about itself. Read from the file's own tables, never from its file name.</summary>
public sealed record FaceInfo
{
    public int Index { get; init; }
    public string Family { get; init; } = "";
    public string Style { get; init; } = "Regular";
    public string LegacyFamily { get; init; } = "";
    public string FullName { get; init; } = "";
    public string PostScript { get; init; } = "";
    public string Version { get; init; } = "";
    public string Foundry { get; init; } = "";
    public string[] Aliases { get; init; } = [];
    public int Weight { get; init; } = 400;
    public int WidthClass { get; init; } = 5;
    public bool Italic { get; init; }
    public bool Oblique { get; init; }
    public bool Mono { get; init; }
    public bool SymbolOnly { get; init; }
    public string[] ColorFormats { get; init; } = [];
    public AxisInfo[] Axes { get; init; } = [];
    public InstanceInfo[] Instances { get; init; } = [];
    public string[] Features { get; init; } = [];
    public string[] Scripts { get; init; } = [];
    public byte[] Panose { get; init; } = [];
    public int FamilyClass { get; init; }
    public int GlyphCount { get; init; }
    public string SampleGlyphs { get; init; } = "";
    public string Form { get; init; } = Classify.Forms.Unclassified;
    public string FormEvidence { get; init; } = "";
    public string[] FineTags { get; init; } = [];
    public string[] Moods { get; init; } = [];

    /// <summary>Covered code points as start,end pairs. Stored apart from the rest because it is large.</summary>
    [JsonIgnore] public int[] Ranges { get; init; } = [];

    [JsonIgnore] public bool IsVariable => Axes.Length > 0;
    [JsonIgnore] public bool IsUpright => !Italic && !Oblique;
}

/// <summary>What the worker reports for one file.</summary>
public sealed record FileReport
{
    public string Path { get; init; } = "";
    public string Hash { get; init; } = "";
    public string? Error { get; init; }
    public FaceInfo[] Faces { get; init; } = [];
    public int[][] Ranges { get; init; } = [];
}

[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault)]
[JsonSerializable(typeof(FileReport))]
[JsonSerializable(typeof(FaceInfo))]
[JsonSerializable(typeof(string))]
public sealed partial class FontJson : JsonSerializerContext;
