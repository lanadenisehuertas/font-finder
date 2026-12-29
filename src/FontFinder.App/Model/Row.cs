using System.ComponentModel;
using FontFinder.Core.Library;
using FontFinder.Core.Search;

namespace FontFinder.App.Model;

/// <summary>One line in the list: a family shown in its matching style, or one style under an expanded family.</summary>
public sealed class Row(Pick pick, CatalogFace face, Match? match, bool isStyle) : INotifyPropertyChanged
{
    public Pick Pick { get; } = pick;
    public CatalogFace Face { get; } = face;
    public Match? Match { get; } = match;
    public bool IsStyle { get; } = isStyle;
    public CatalogFamily Family => Face.Family;
    public string Id => IsStyle ? "s" + Pick.StyleKey : "f" + Family.Name;
    /// <summary>What a screen reader says for the row. Updated once the specimen has been checked.</summary>
    public string Spoken { get => _spoken; set { if (_spoken != value) { _spoken = value; PropertyChanged?.Invoke(this, new(nameof(Spoken))); } } }
    private string _spoken = isStyle ? pick.Style : $"{face.Family.Name}, {pick.Style}";
    public event PropertyChangedEventHandler? PropertyChanged;
    public override string ToString() => Spoken;
}

public static class Words
{
    public static string Status(FontStatus s) => s switch { FontStatus.Installed => "Installed", FontStatus.PreviewOnly => "Preview only", FontStatus.Unavailable => "Unavailable", _ => "Unknown" };
    public static string Status(CatalogFace f) => f.OtherVersionInstalled ? "Preview only, another version is installed" : Status(f.Status);
    public static string Count(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n:N0} {many}";

    /// <summary>Says which characters are missing, naming invisible or combining ones by code point.</summary>
    public static string Missing(IReadOnlyList<string> missing)
    {
        static string Name(string s) => s.EnumerateRunes().Any(r => System.Text.Rune.IsLetterOrDigit(r) || System.Text.Rune.IsPunctuation(r) || System.Text.Rune.IsSymbol(r)) ? s : string.Join(' ', s.EnumerateRunes().Select(r => $"U+{r.Value:X4}"));
        var shown = string.Join(' ', missing.Take(6).Select(Name));
        return missing.Count == 1 ? $"{shown} is missing" : missing.Count > 6 ? $"{shown} and {missing.Count - 6} more are missing" : $"{shown} are missing";
    }
}
