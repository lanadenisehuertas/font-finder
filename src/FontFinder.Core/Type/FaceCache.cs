using System.Runtime.InteropServices;
using SharpGen.Runtime;
using Vortice.DirectWrite;

namespace FontFinder.Core.Type;

/// <summary>
/// Loads exact faces into private one-face collections. Files from the user's folders are copied into memory,
/// so the app never holds a lock on them. Both caches are bounded and only drop entries nobody is using.
/// </summary>
internal sealed class FaceCache : IDisposable
{
    private const int MaxFaces = 96;
    private const long MaxBytes = 40L << 20;
    private const long LargestInMemoryFile = 64L << 20;

    internal readonly IDWriteFactory6 Factory;
    private readonly IDWriteInMemoryFontFileLoader _loader;
    private readonly object _gate = new();
    private readonly Dictionary<string, FileEntry> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Face> _faces = new(StringComparer.OrdinalIgnoreCase);
    private long _clock;

    public FaceCache()
    {
        Factory = DWrite.DWriteCreateFactory<IDWriteFactory6>(FactoryType.Isolated);
        _loader = Factory.CreateInMemoryFontFileLoader();
        Factory.RegisterFontFileLoader(_loader);
    }

    private sealed class FileEntry { public required IDWriteFontFile File; public long Bytes; public int Users; }

    internal sealed class Face : IDisposable
    {
        internal required FaceCache Owner; internal required string FileKey; internal long Used; internal int Leases;
        public required IDWriteFontCollection1 Collection; public required IDWriteFontFace5 FontFace;
        public required string Family; public FontWeight Weight; public FontStyle Style; public FontStretch Stretch;
        public FontAxisValue[] Axes = [];
        public void Dispose() { lock (Owner._gate) Leases--; }
    }

    public Face Acquire(FaceRef r)
    {
        lock (_gate)
        {
            if (!_faces.TryGetValue(r.Key, out var face))
            {
                face = Load(r);
                _faces[r.Key] = face;
            }
            face.Leases++;
            face.Used = ++_clock;
            Trim(MaxFaces, MaxBytes);
            return face;
        }
    }

    private Face Load(FaceRef r)
    {
        var fileKey = r.Path + "|" + r.Stamp;
        try
        {
            if (!_files.TryGetValue(fileKey, out var file))
                _files[fileKey] = file = OpenFile(r);
            var axes = (r.Axes ?? new Dictionary<string, double>()).Select(a => new FontAxisValue { AxisTag = (FontAxisTag)Tag(a.Key), Value = (float)a.Value }).ToArray();
            using IDWriteFontFaceReference reference = axes.Length > 0
                ? Factory.CreateFontFaceReference(file.File, (uint)r.Index, FontSimulations.None, axes, (uint)axes.Length)
                : Factory.CreateFontFaceReference(file.File, (uint)r.Index, FontSimulations.None);
            // Building a font set from a damaged file can bring the process down, so ask for the face first.
            file.File.Analyze(out var supported, out _, out _, out var faces);
            if (!supported || r.Index >= faces) throw new FontLoadException($"{System.IO.Path.GetFileName(r.Path)} is not a supported font file.");
            using (reference.CreateFontFace()) { }
            using var builder = Factory.CreateFontSetBuilder();
            builder.AddFontFaceReference(reference);
            using var set = builder.CreateFontSet();
            var collection = Factory.CreateFontCollectionFromFontSet(set, FontFamilyModel.Typographic);
            using var family = collection.GetFontFamily(0);
            using var font = family.GetFont(0);
            using var names = family.FamilyNames;
            using var raw = font.CreateFontFace();
            file.Users++;
            return new Face
            {
                Owner = this, FileKey = fileKey, Collection = collection, FontFace = raw.QueryInterface<IDWriteFontFace5>(),
                Family = names.GetString(0), Weight = font.Weight, Style = font.Style, Stretch = font.Stretch, Axes = axes,
            };
        }
        catch (Exception e) when (e is SharpGenException or IOException or UnauthorizedAccessException or COMException or ArgumentException)
        {
            throw new FontLoadException($"Could not load {System.IO.Path.GetFileName(r.Path)}: {e.Message}", e);
        }
    }

    private FileEntry OpenFile(FaceRef r)
    {
        var length = new FileInfo(r.Path).Length;
        if (!r.InMemory || length > LargestInMemoryFile)
            return new FileEntry { File = Factory.CreateFontFileReference(r.Path, null) };
        byte[] data;
        using (var s = new FileStream(r.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1))
        {
            data = GC.AllocateUninitializedArray<byte>((int)s.Length);
            s.ReadExactly(data);
        }
        var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        try { return new FileEntry { File = _loader.CreateInMemoryFontFileReference(Factory, pin.AddrOfPinnedObject(), (uint)data.Length, null!), Bytes = data.Length }; }
        finally { pin.Free(); }
    }

    /// <summary>Drops everything not in use, for example when the palette hides or a source is removed.</summary>
    public void Clear() { lock (_gate) Trim(0, 0); }

    private void Trim(int maxFaces, long maxBytes)
    {
        while (_faces.Count > maxFaces || _files.Values.Sum(f => f.Bytes) > maxBytes)
        {
            var oldest = _faces.Where(f => f.Value.Leases == 0).OrderBy(f => f.Value.Used).FirstOrDefault();
            if (oldest.Key is null) break;
            _faces.Remove(oldest.Key);
            oldest.Value.FontFace.Dispose();
            oldest.Value.Collection.Dispose();
            if (_files.TryGetValue(oldest.Value.FileKey, out var file) && --file.Users == 0)
            {
                _files.Remove(oldest.Value.FileKey);
                file.File.Dispose();
            }
        }
        foreach (var orphan in _files.Where(f => f.Value.Users == 0).ToList()) { _files.Remove(orphan.Key); orphan.Value.File.Dispose(); }
    }

    internal static int Tag(string t) => t[0] | t[1] << 8 | t[2] << 16 | t[3] << 24;

    public void Dispose()
    {
        Clear();
        Factory.UnregisterFontFileLoader(_loader);
        _loader.Dispose();
        Factory.Dispose();
    }
}
