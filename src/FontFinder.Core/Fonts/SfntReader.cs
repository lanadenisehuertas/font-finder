using System.Buffers.Binary;
using System.Text;

namespace FontFinder.Core.Fonts;

/// <summary>
/// Bounds-checked reader for the OpenType tables the catalog needs. All access goes through spans, so damaged
/// offsets raise an exception rather than reading outside the file.
/// </summary>
public static class SfntReader
{
    private const int MaxFaces = 256, MaxAxes = 64, MaxInstances = 1024;

    public sealed class BadFontException(string message) : Exception(message);

    public static List<FaceInfo> Read(byte[] data)
    {
        var offsets = FaceOffsets(data);
        var faces = new List<FaceInfo>(offsets.Length);
        for (var i = 0; i < offsets.Length; i++) faces.Add(ReadFace(data, offsets[i], i));
        return faces;
    }

    /// <summary>Character to glyph map for the glyph browser.</summary>
    public static SortedDictionary<int, ushort> ReadCharacters(byte[] data, int index)
    {
        var map = new SortedDictionary<int, ushort>();
        var t = Tables(data, FaceOffsets(data)[index]);
        if (t.TryGetValue("cmap", out var cmap)) WalkCmap(data.AsSpan(cmap.Offset, cmap.Length), (cp, g) => map[cp] = g, out _);
        return map;
    }

    private static int[] FaceOffsets(byte[] data)
    {
        if (data.Length < 12) throw new BadFontException("The file is too short to be a font.");
        var tag = Encoding.ASCII.GetString(data, 0, 4);
        if (tag is "wOFF" or "wOF2") throw new BadFontException("Web fonts (WOFF) are not supported. Use the TTF or OTF version.");
        if (tag == "ttcf")
        {
            var n = I32(data, 8);
            if (n is < 1 or > MaxFaces) throw new BadFontException("The collection header is damaged.");
            return Enumerable.Range(0, n).Select(i => I32(data, 12 + i * 4)).ToArray();
        }
        if (tag is "OTTO" or "true" || U32(data, 0) == 0x00010000) return [0];
        throw new BadFontException("This is not a TrueType or OpenType font.");
    }

    private readonly record struct Table(int Offset, int Length);

    private static Dictionary<string, Table> Tables(byte[] d, int at)
    {
        var n = U16(d, at + 4);
        var tables = new Dictionary<string, Table>(n);
        for (var i = 0; i < n; i++)
        {
            var e = at + 12 + i * 16;
            var (off, len) = (U32(d, e + 8), U32(d, e + 12));
            if ((long)off + len > d.Length) throw new BadFontException("A font table points outside the file. The download may be incomplete.");
            tables[Encoding.ASCII.GetString(d, e, 4)] = new Table((int)off, (int)len);
        }
        return tables;
    }

    private static FaceInfo ReadFace(byte[] d, int at, int index)
    {
        try
        {
            var t = Tables(d, at);
            foreach (var need in (string[])["head", "maxp", "cmap", "name"])
                if (!t.ContainsKey(need)) throw new BadFontException($"The required {need} table is missing.");
            ReadOnlySpan<byte> T(string tag) => t.TryGetValue(tag, out var x) ? d.AsSpan(x.Offset, x.Length) : default;

            var names = Names(T("name"));
            string N(int id) => names.TryGetValue(id, out var l) ? l[0] : "";
            var legacy = N(1);
            var family = N(16) is { Length: > 0 } tf ? tf : legacy;
            var style = N(17) is { Length: > 0 } ts ? ts : N(2);
            if (family.Length == 0) family = N(4);
            if (family.Length == 0) family = N(6);
            if (family.Length == 0) throw new BadFontException("The font has no family name.");
            if (style.Length == 0) style = "Regular";

            int weight = 400, width = 5, cls = 0, sel = 0; byte[] panose = []; var vendor = "";
            var os2 = T("OS/2");
            if (os2.Length >= 68)
            {
                weight = U16(os2, 4); width = U16(os2, 6); cls = (short)U16(os2, 30);
                panose = os2.Slice(32, 10).ToArray(); vendor = Encoding.ASCII.GetString(os2.Slice(58, 4)).Trim('\0', ' '); sel = U16(os2, 62);
                if (weight is > 0 and < 10) weight *= 100;
                if (weight is < 1 or > 1000) weight = 400;
                if (width is < 1 or > 9) width = 5;
            }
            var mac = U16(T("head"), 44);
            var post = T("post");
            var angle = post.Length >= 8 ? I32(post, 4) / 65536.0 : 0;
            var mono = post.Length >= 16 && U32(post, 12) != 0 || panose.Length == 10 && panose[0] == 2 && panose[3] == 9;
            var oblique = (sel & 0x200) != 0 || style.Contains("Oblique", StringComparison.OrdinalIgnoreCase);
            var italic = !oblique && ((sel & 1) != 0 || (mac & 2) != 0 || style.Contains("Italic", StringComparison.OrdinalIgnoreCase));

            var ranges = new List<int>();
            WalkCmap(T("cmap"), (cp, _) =>
            {
                if (ranges.Count > 0 && ranges[^1] == cp - 1) ranges[^1] = cp;
                else if (ranges.Count == 0 || cp > ranges[^1]) { ranges.Add(cp); ranges.Add(cp); }
            }, out var symbol);
            var r = ranges.ToArray();
            var latin = Coverage.Has(r, 'a') && Coverage.Has(r, 'A');
            var (axes, instances) = Variations(T("fvar"), names);
            var features = new SortedSet<string>(StringComparer.Ordinal);
            FeatureTags(T("GSUB"), features); FeatureTags(T("GPOS"), features);
            if (T("kern").Length > 0) features.Add("kern");

            return new FaceInfo
            {
                Index = index, Family = family, Style = style, LegacyFamily = legacy, FullName = N(4), PostScript = N(6),
                Version = N(5), Foundry = N(8) is { Length: > 0 } f ? f : vendor,
                Aliases = names.Where(n => n.Key is 1 or 16 or 4).SelectMany(n => n.Value).Where(n => n != family).Distinct().Take(12).ToArray(),
                Weight = weight, WidthClass = width, Italic = italic, Oblique = oblique || !italic && Math.Abs(angle) > 1, Mono = mono,
                SymbolOnly = symbol || !latin && r.Length > 0 && Coverage.Scripts(r).Length == 0,
                ColorFormats = ColorFormats(t, T("COLR")), Axes = axes, Instances = instances, Features = [.. features], Scripts = Coverage.Scripts(r),
                Panose = panose, FamilyClass = cls, GlyphCount = U16(T("maxp"), 4), SampleGlyphs = latin ? "" : Coverage.Sample(r), Ranges = r,
            };
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException or OverflowException)
        {
            throw new BadFontException("The font's tables are damaged.");
        }
    }

    private static string[] ColorFormats(Dictionary<string, Table> t, ReadOnlySpan<byte> colr)
    {
        var l = new List<string>();
        if (colr.Length > 2) l.Add(U16(colr, 0) == 0 ? "COLRv0" : "COLRv1");
        if (t.ContainsKey("SVG ")) l.Add("SVG");
        if (t.ContainsKey("CBDT")) l.Add("CBDT");
        if (t.ContainsKey("sbix")) l.Add("sbix");
        return [.. l];
    }

    /// <summary>Name id to values, English first.</summary>
    private static Dictionary<int, List<string>> Names(ReadOnlySpan<byte> s)
    {
        var found = new List<(int Id, int Rank, string Value)>();
        int count = U16(s, 2), store = U16(s, 4);
        for (var i = 0; i < count; i++)
        {
            var e = s.Slice(6 + i * 12, 12);
            int platform = U16(e, 0), encoding = U16(e, 2), lang = U16(e, 4), id = U16(e, 6), len = U16(e, 8), off = U16(e, 10);
            if (store + off + len > s.Length) continue;
            var raw = s.Slice(store + off, len);
            string value; int rank;
            if (platform == 3 && encoding is 0 or 1 or 10 || platform == 0)
            {
                value = Encoding.BigEndianUnicode.GetString(raw);
                rank = lang == 0x409 ? 0 : (lang & 0x3FF) == 9 ? 1 : platform == 0 ? 2 : 4;
            }
            else if (platform == 1 && encoding == 0) { value = Encoding.Latin1.GetString(raw); rank = lang == 0 ? 3 : 5; }
            else continue;
            value = new string(value.Where(c => !char.IsControl(c)).ToArray()).Trim();
            if (value.Length is > 0 and < 2000) found.Add((id, rank, value));
        }
        return found.OrderBy(f => f.Rank).GroupBy(f => f.Id).ToDictionary(g => g.Key, g => g.Select(x => x.Value).Distinct().ToList());
    }

    private static (AxisInfo[], InstanceInfo[]) Variations(ReadOnlySpan<byte> f, Dictionary<int, List<string>> names)
    {
        if (f.Length < 16) return ([], []);
        int off = U16(f, 4), na = U16(f, 8), sa = U16(f, 10), ni = U16(f, 12), si = U16(f, 14);
        if (na > MaxAxes || ni > MaxInstances) throw new BadFontException("The variation table is not plausible.");
        string Name(int id) => names.TryGetValue(id, out var l) ? l[0] : "";
        var axes = new AxisInfo[na];
        for (var i = 0; i < na; i++)
        {
            var a = f.Slice(off + i * sa, 20);
            var tag = Encoding.ASCII.GetString(a[..4]);
            axes[i] = new AxisInfo(tag, Name(U16(a, 18)) is { Length: > 0 } n ? n : tag, Fix(a, 4), Fix(a, 8), Fix(a, 12), (U16(a, 16) & 1) != 0);
        }
        var instances = new InstanceInfo[ni];
        for (var i = 0; i < ni; i++)
        {
            var x = f.Slice(off + na * sa + i * si, 4 + na * 4);
            var c = new double[na];
            for (var k = 0; k < na; k++) c[k] = Fix(x, 4 + k * 4);
            instances[i] = new InstanceInfo(Name(U16(x, 0)), c);
        }
        return (axes, instances.Where(i => i.Name.Length > 0).ToArray());
    }

    private static void FeatureTags(ReadOnlySpan<byte> g, SortedSet<string> into)
    {
        if (g.Length < 10) return;
        var list = U16(g, 6);
        var n = U16(g, list);
        for (var i = 0; i < n; i++) into.Add(Encoding.ASCII.GetString(g.Slice(list + 2 + i * 6, 4)));
    }

    private static void WalkCmap(ReadOnlySpan<byte> c, Action<int, ushort> hit, out bool symbol)
    {
        symbol = false;
        int best = -1, rank = 0, n = U16(c, 2);
        for (var i = 0; i < n; i++)
        {
            int p = U16(c, 4 + i * 8), e = U16(c, 6 + i * 8), off = I32(c, 8 + i * 8);
            var r = (p, e) switch { (3, 10) or (0, 4) or (0, 6) => 5, (3, 1) => 4, (0, not 5) => 3, (3, 0) => 2, (1, 0) => 1, _ => 0 };
            if (r > rank) { rank = r; best = off; }
        }
        if (best < 0) return;
        symbol = rank == 2;
        var s = c[best..];
        switch (U16(s, 0))
        {
            case 0:
                for (var i = 0; i < 256; i++) if (s[6 + i] != 0) hit(i, s[6 + i]);
                break;
            case 4:
                var segs = U16(s, 6) / 2;
                for (var i = 0; i < segs; i++)
                {
                    int end = U16(s, 14 + i * 2), start = U16(s, 16 + segs * 2 + i * 2), delta = U16(s, 16 + segs * 4 + i * 2);
                    var roAt = 16 + segs * 6 + i * 2; var ro = U16(s, roAt);
                    for (var cp = start; cp <= end && cp != 0xFFFF; cp++)
                    {
                        var g = ro == 0 ? cp + delta & 0xFFFF : roAt + ro + (cp - start) * 2 + 2 > s.Length ? 0 : U16(s, roAt + ro + (cp - start) * 2);
                        if (ro != 0 && g != 0) g = g + delta & 0xFFFF;
                        if (g != 0) hit(cp, (ushort)g);
                    }
                }
                break;
            case 6:
                int first = U16(s, 6), cnt = U16(s, 8);
                for (var i = 0; i < cnt; i++) if (U16(s, 10 + i * 2) is var g and not 0) hit(first + i, (ushort)g);
                break;
            case 12:
                var groups = I32(s, 12);
                for (var i = 0; i < groups; i++)
                {
                    int a = I32(s, 16 + i * 12), b = I32(s, 20 + i * 12), g = I32(s, 24 + i * 12);
                    if (a < 0 || b < a || b > 0x10FFFF) throw new BadFontException("The character map is damaged.");
                    for (var cp = a; cp <= b; cp++) if (g + cp - a != 0) hit(cp, (ushort)(g + cp - a));
                }
                break;
        }
    }

    private static double Fix(ReadOnlySpan<byte> s, int o) => Math.Round(I32(s, o) / 65536.0, 4);
    private static int U16(ReadOnlySpan<byte> s, int o) => BinaryPrimitives.ReadUInt16BigEndian(s.Slice(o, 2));
    private static int I32(ReadOnlySpan<byte> s, int o) => BinaryPrimitives.ReadInt32BigEndian(s.Slice(o, 4));
    private static uint U32(ReadOnlySpan<byte> s, int o) => BinaryPrimitives.ReadUInt32BigEndian(s.Slice(o, 4));
}
