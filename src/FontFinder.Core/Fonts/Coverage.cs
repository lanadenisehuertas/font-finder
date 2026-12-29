using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace FontFinder.Core.Fonts;

/// <summary>Questions about the code points a face maps. A quick first pass; shaping has the final word.</summary>
public static class Coverage
{
    // Core letters that must all be present before a script is listed. This is glyph presence, not language support.
    private static readonly (string Name, string Core)[] Known =
    [
        ("Latin", "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz"),
        ("Vietnamese", "ăâđêôơưạảấầẩẫậắằẳẵặẹẻẽếềểễệỉịọỏốồổỗộớờởỡợụủứừửữựỳỵỷỹ"),
        ("Greek", "ΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩαβγδεζηθικλμνξοπρστυφχψω"),
        ("Cyrillic", "АБВГДЕЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдежзийклмнопрстуфхцчшщъыьэюя"),
        ("Hebrew", "אבגדהוזחטיכלמנסעפצקרשת"),
        ("Arabic", "ابتثجحخدذرزسشصضطظعغفقكلمنهوي"),
        ("Devanagari", "अआइईउऊएऐओऔकखगघचछजझटठडढणतथदधनपफबभमयरलवशषसह"),
        ("Bengali", "অআইঈউঊএঐওঔকখগঘচছজঝটঠডঢণতথদধনপফবভমযরলশষসহ"),
        ("Tamil", "அஆஇஈஉஊஎஏஐஒஓகஙசஞடணதநபமயரலவழளறன"),
        ("Thai", "กขคฆงจฉชซฌญฎฏฐฑฒณดตถทธนบปผฝพฟภมยรลวศษสหฬอฮ"),
        ("Japanese kana", "あいうえおかきくけこさしすせそアイウエオカキクケコサシスセソ"),
        ("Han", "一二三人大小中国山水火木金土日月年東京"),
        ("Hangul", "가나다라마바사아자차카타파하한글"),
        ("Emoji", "😀😂❤👍🔥🎉"),
        ("Baybayin", "ᜀᜁᜂᜃᜄᜅᜆᜇᜈᜉᜊᜋᜌᜎᜏᜐᜑ"),
    ];

    public static bool Has(ReadOnlySpan<int> ranges, int cp)
    {
        int lo = 0, hi = ranges.Length / 2 - 1;
        while (lo <= hi)
        {
            var mid = lo + hi >> 1;
            if (cp < ranges[mid * 2]) hi = mid - 1; else if (cp > ranges[mid * 2 + 1]) lo = mid + 1; else return true;
        }
        return false;
    }

    public static string[] Scripts(int[] ranges) => Known.Where(k => k.Core.EnumerateRunes().All(r => Has(ranges, r.Value))).Select(k => k.Name).ToArray();

    /// <summary>A few real characters for fonts without Latin letters, so an icon font never shows an empty row.</summary>
    public static string Sample(int[] ranges)
    {
        var s = new StringBuilder();
        for (var i = 0; i < ranges.Length && s.Length < 16; i += 2)
            for (var cp = ranges[i]; cp <= ranges[i + 1] && s.Length < 16; cp++)
                if (cp is > 0x20 and not (>= 0x7F and <= 0xA0) && !(cp is >= 0xD800 and < 0xE000) && Rune.IsValid(cp)
                    && Rune.GetUnicodeCategory(new Rune(cp)) is not (UnicodeCategory.Format or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpaceSeparator or UnicodeCategory.Control))
                    s.Append(char.ConvertFromUtf32(cp));
        return s.ToString();
    }

    /// <summary>The distinct code points of a sample that need a glyph.</summary>
    public sealed class Need
    {
        private readonly int[] _typed, _composed;
        /// <summary>True when a character map alone cannot settle the question and the text must be shaped.</summary>
        public bool NeedsShaping { get; }
        public Need(string typed)
        {
            // Rebuilding from runes replaces lone surrogates, which Normalize would reject.
            var text = string.Concat(typed.EnumerateRunes());
            _typed = Points(text);
            _composed = text.IsNormalized(NormalizationForm.FormC) ? _typed : Points(text.Normalize(NormalizationForm.FormC));
            NeedsShaping = text.EnumerateRunes().Any(r => r.Value is >= 0x300 and < 0x370 or >= 0x590 and < 0x1100 or >= 0x1700 and < 0x1E00 or 0x200C or 0x200D or >= 0xFE00 and <= 0xFE0F or >= 0x1F1E6 and <= 0x1F1FF or >= 0x1F3FB and <= 0x1F3FF);
        }
        public bool IsEmpty => _typed.Length == 0;
        public bool Passes(ReadOnlySpan<int> ranges) => All(_typed, ranges) || !ReferenceEquals(_typed, _composed) && All(_composed, ranges);
        private static bool All(int[] need, ReadOnlySpan<int> ranges) { foreach (var cp in need) if (!Has(ranges, cp)) return false; return true; }
        private static int[] Points(string s) => s.EnumerateRunes().Where(r => Rune.GetUnicodeCategory(r) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.SpaceSeparator or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) && r.Value is not (>= 0xFE00 and <= 0xFE0F)).Select(r => r.Value).Distinct().ToArray();
    }

    public static byte[] Pack(int[] ranges) => MemoryMarshal.AsBytes(ranges.AsSpan()).ToArray();
    public static ReadOnlySpan<int> Unpack(ReadOnlySpan<byte> blob) => MemoryMarshal.Cast<byte, int>(blob);
}
