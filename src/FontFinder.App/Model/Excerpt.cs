using System.Globalization;

namespace FontFinder.App.Model;

/// <summary>A bounded part of a long sample for list rows, plus the distinct characters it leaves out so coverage is still checked.</summary>
public sealed record Excerpt(string Shown, string Rest, bool Shortened)
{
    private const int MaxCharacters = 280, MaxLines = 4;

    public static Excerpt Of(string text)
    {
        text = text.ReplaceLineEndings("\n");
        int end = 0, lines = 1;
        while (end < text.Length && end < MaxCharacters)
        {
            if (text[end] == '\n' && ++lines > MaxLines) break;
            end += StringInfo.GetNextTextElementLength(text, end);
        }
        if (end >= text.Length) return new Excerpt(text, "", false);
        var seen = new HashSet<string>(); var shown = text[..end];
        for (var i = 0; i < shown.Length;) { var n = StringInfo.GetNextTextElementLength(shown, i); seen.Add(shown.Substring(i, n)); i += n; }
        var rest = new List<string>();
        for (var i = end; i < text.Length && rest.Count < 600;)
        {
            var n = StringInfo.GetNextTextElementLength(text, i); var e = text.Substring(i, n); i += n;
            if (!string.IsNullOrWhiteSpace(e) && seen.Add(e)) rest.Add(e);
        }
        return new Excerpt(shown, string.Join(' ', rest), true);
    }
}
