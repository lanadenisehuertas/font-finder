using System.Text.Json;
using FontFinder.Core.Fonts;
using Microsoft.Data.Sqlite;

namespace FontFinder.Core.Index;

public sealed record IndexedFile(string Path, long Size, long Stamp, string Hash, string? Error, bool Missing, long Added);
public sealed record IndexedFace(string Hash, FaceInfo Info);

/// <summary>The rebuildable part: files on disk and what their faces contain. Losing it costs a rescan, nothing else.</summary>
public sealed class IndexStore : IDisposable
{
    private const string Version = "1";
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY, value TEXT);
        CREATE TABLE IF NOT EXISTS files(path TEXT PRIMARY KEY COLLATE NOCASE, size INTEGER, stamp INTEGER, hash TEXT, error TEXT, missing INTEGER DEFAULT 0, added INTEGER);
        CREATE INDEX IF NOT EXISTS files_hash ON files(hash);
        CREATE TABLE IF NOT EXISTS faces(hash TEXT, idx INTEGER, info TEXT, ranges BLOB, PRIMARY KEY(hash, idx)) WITHOUT ROWID;
        """;
    private readonly Database _db;
    /// <summary>True when a damaged index was set aside and a new one started.</summary>
    public bool WasRebuilt { get; }

    public IndexStore(string path)
    {
        try { _db = new Database(path, Schema); }
        catch (SqliteException)
        {
            foreach (var suffix in (string[])["", "-wal", "-shm"]) File.Delete(path + suffix);
            _db = new Database(path, Schema);
            WasRebuilt = true;
        }
        if (_db.Query("SELECT value FROM meta WHERE key='version'", r => r.GetString(0)).FirstOrDefault() is var v && v != Version)
        {
            if (v is not null) _db.Run("DELETE FROM files; DELETE FROM faces;");
            _db.Run("INSERT OR REPLACE INTO meta VALUES('version',$1)", Version);
        }
    }

    public List<IndexedFile> Files() => _db.Query("SELECT path,size,stamp,hash,error,missing,added FROM files",
        r => new IndexedFile(r.GetString(0), r.GetInt64(1), r.GetInt64(2), string.Intern(r.GetString(3)), r.IsDBNull(4) ? null : r.GetString(4), r.GetInt64(5) != 0, r.GetInt64(6)));

    private volatile List<IndexedFace>? _faces;
    private int _edits;

    /// <summary>Every face. Kept in memory until the index changes, because marking a favorite should not re-read the library.</summary>
    public List<IndexedFace> Faces()
    {
        lock (_reading) return _faces ?? Read();
    }
    private readonly object _reading = new();
    private List<IndexedFace> Read()
    {
        var before = Volatile.Read(ref _edits);
        var read = ReadFaces();
        // A list read while a scan was writing is still a fair answer now, but not one to keep.
        if (before == Volatile.Read(ref _edits)) _faces = read;
        return read;
    }

    private void Forget() { Interlocked.Increment(ref _edits); _faces = null; _drawable = null; }

    private List<IndexedFace> ReadFaces()
    {
        var pool = new Dictionary<string, string>();
        string S(string s) => pool.TryGetValue(s, out var p) ? p : pool[s] = s;
        var lists = new Dictionary<string, string[]>();
        string[] L(string[] a) { if (a.Length == 0) return []; var k = string.Join('\n', a); return lists.TryGetValue(k, out var p) ? p : lists[k] = a.Select(S).ToArray(); }
        // Parsing is most of a cached start, so it is shared between a few threads. Sharing strings afterwards keeps memory low.
        // Working in batches means the raw text of ten thousand records is never in memory at once.
        var result = new List<IndexedFace>(); var batch = new List<(string Hash, byte[] Info)>(1024); var parsed = new FaceInfo[1024];
        void Parse()
        {
            Parallel.For(0, batch.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 6) }, i => parsed[i] = JsonSerializer.Deserialize(batch[i].Info, FontJson.Default.FaceInfo)!);
            for (var i = 0; i < batch.Count; i++) result.Add(Lean(batch[i].Hash, parsed[i]));
            batch.Clear();
        }
        IndexedFace Lean(string hash, FaceInfo f) => new(string.Intern(hash), f with
            {
                Family = S(f.Family ?? ""), Style = S(f.Style ?? "Regular"), LegacyFamily = S(f.LegacyFamily ?? ""), Foundry = S(f.Foundry ?? ""), Version = S(f.Version ?? ""),
                FullName = S(f.FullName ?? ""), PostScript = f.PostScript ?? "", Form = S(f.Form ?? ""), FormEvidence = S(f.FormEvidence ?? ""), SampleGlyphs = f.SampleGlyphs ?? "",
                Features = L(f.Features ?? []), Scripts = L(f.Scripts ?? []), FineTags = L(f.FineTags ?? []), Moods = L(f.Moods ?? []), Aliases = L(f.Aliases ?? []), ColorFormats = L(f.ColorFormats ?? []),
                Axes = f.Axes ?? [], Instances = f.Instances ?? [], Panose = [],
            });
        // Each batch is parsed after its query has ended, so saving a favorite never waits for the whole library to be read.
        for (var (hash, index) = ("", -1L); ;)
        {
            _db.Query("SELECT hash,idx,CAST(info AS BLOB) FROM faces WHERE (hash,idx)>($1,$2) ORDER BY hash,idx LIMIT 1024", r => { batch.Add((hash = r.GetString(0), (byte[])r[2])); index = r.GetInt64(1); return 0; }, hash, index);
            if (batch.Count == 0) return result;
            Parse();
        }
    }

    public bool HasFaces(string hash) => _db.Query("SELECT 1 FROM faces WHERE hash=$1 LIMIT 1", _ => 1, hash).Count > 0;

    public void Save(IReadOnlyList<(FileReport Report, long Size, long Stamp, long Added)> batch) => _db.Transaction(() =>
    {
        foreach (var (r, size, stamp, added) in batch)
        {
            _db.Run("INSERT INTO files VALUES($1,$2,$3,$4,$5,0,$6) ON CONFLICT(path) DO UPDATE SET size=$2,stamp=$3,hash=$4,error=$5,missing=0", r.Path, size, stamp, r.Hash, r.Error, added);
            for (var i = 0; i < r.Faces.Length; i++)
                _db.Run("INSERT OR REPLACE INTO faces VALUES($1,$2,$3,$4)", r.Hash, r.Faces[i].Index, JsonSerializer.Serialize(r.Faces[i], FontJson.Default.FaceInfo), Coverage.Pack(r.Ranges[i]));
        }
        Forget();
    });

    public void SetMissing(IEnumerable<string> paths, bool missing) => _db.Transaction(() => { foreach (var p in paths) _db.Run("UPDATE files SET missing=$2 WHERE path=$1", p, missing ? 1 : 0); });

    public void Remove(IEnumerable<string> paths) => _db.Transaction(() =>
    {
        foreach (var p in paths) _db.Run("DELETE FROM files WHERE path=$1", p);
    });

    /// <summary>Drops face data that no file and no saved reference needs any more.</summary>
    public void Prune(IReadOnlySet<string> keep) => _db.Transaction(() =>
    {
        foreach (var h in _db.Query("SELECT DISTINCT hash FROM faces WHERE hash NOT IN (SELECT hash FROM files)", r => r.GetString(0)))
            if (!keep.Contains(h)) { _db.Run("DELETE FROM faces WHERE hash=$1", h); Forget(); }
    });

    /// <summary>Faces whose character map holds everything in <paramref name="need"/>.</summary>
    private sealed record Drawable(int[] Of, (string, int)[] Faces, byte[][] Ranges);
    private volatile Drawable? _drawable;

    public HashSet<(string, int)> Covering(Coverage.Need need)
    {
        // Styles of one family mostly cover the same characters, so each distinct coverage is kept and tested once.
        if (_drawable is not { } d)
        {
            var before = Volatile.Read(ref _edits); var known = new Dictionary<string, int>(); var ranges = new List<byte[]>(); var of = new List<int>();
            var faces = _db.Query("SELECT hash,idx,ranges FROM faces", r =>
            {
                var bytes = (byte[])r[2]; var key = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(bytes));
                if (!known.TryGetValue(key, out var n)) { known[key] = n = ranges.Count; ranges.Add(bytes); }
                of.Add(n); return (string.Intern(r.GetString(0)), r.GetInt32(1));
            });
            d = new Drawable([.. of], [.. faces], [.. ranges]);
            if (before == Volatile.Read(ref _edits)) _drawable = d;
        }
        var ok = Array.ConvertAll(d.Ranges, r => need.Passes(Coverage.Unpack(r)));
        var result = new HashSet<(string, int)>();
        for (var i = 0; i < d.Faces.Length; i++) if (ok[d.Of[i]]) result.Add(d.Faces[i]);
        return result;
    }

    public void Dispose() => _db.Dispose();
}
