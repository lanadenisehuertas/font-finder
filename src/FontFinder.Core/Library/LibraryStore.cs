using System.Text.Json;
using FontFinder.Core.Index;
using FontFinder.Core.Type;
using Microsoft.Data.Sqlite;

namespace FontFinder.Core.Library;

public readonly record struct FaceId(string Hash, int Index);
public sealed record Source(string Path, bool Recursive);
public sealed record Project(long Id, string Name, string Notes);
public sealed record Mark(bool Favorite, string? Form);
public sealed record Review(long Id, string OldHash, string NewHash, string Path, string Family);

/// <summary>A saved decision: exact face, exact settings, and only the text the user chose to keep.</summary>
public sealed record Choice
{
    public long Id { get; init; }
    public long Project { get; init; }
    public string Name { get; init; } = "";
    public FaceId Face { get; init; }
    public string Family { get; init; } = "";
    public string Style { get; init; } = "";
    public string PostScript { get; init; } = "";
    public string Path { get; init; } = "";
    public Dictionary<string, double> Axes { get; init; } = [];
    public TypeSpec Spec { get; init; } = new();
    public string? Text { get; init; }
    public string Note { get; init; } = "";
    public string License { get; init; } = "";
}

/// <summary>The user's own work: sources, tags, corrections, projects and settings. Never rebuilt, always backed up.</summary>
public sealed class LibraryStore : IDisposable
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS sources(path TEXT PRIMARY KEY COLLATE NOCASE, recursive INTEGER);
        CREATE TABLE IF NOT EXISTS marks(hash TEXT, idx INTEGER, favorite INTEGER DEFAULT 0, form TEXT, PRIMARY KEY(hash,idx)) WITHOUT ROWID;
        CREATE TABLE IF NOT EXISTS tags(hash TEXT, idx INTEGER, tag TEXT COLLATE NOCASE, PRIMARY KEY(hash,idx,tag)) WITHOUT ROWID;
        CREATE TABLE IF NOT EXISTS tried(hash TEXT, idx INTEGER, at INTEGER, PRIMARY KEY(hash,idx)) WITHOUT ROWID;
        CREATE TABLE IF NOT EXISTS projects(id INTEGER PRIMARY KEY, name TEXT, notes TEXT DEFAULT '');
        CREATE TABLE IF NOT EXISTS choices(id INTEGER PRIMARY KEY, project INTEGER REFERENCES projects(id) ON DELETE CASCADE, name TEXT, hash TEXT, idx INTEGER,
            family TEXT, style TEXT, postscript TEXT, path TEXT, axes TEXT, spec TEXT, text TEXT, note TEXT, license TEXT);
        CREATE TABLE IF NOT EXISTS filters(name TEXT PRIMARY KEY COLLATE NOCASE, value TEXT);
        CREATE TABLE IF NOT EXISTS licenses(hash TEXT PRIMARY KEY, note TEXT);
        CREATE TABLE IF NOT EXISTS settings(key TEXT PRIMARY KEY, value TEXT);
        CREATE TABLE IF NOT EXISTS reviews(id INTEGER PRIMARY KEY, old TEXT, new TEXT, path TEXT, family TEXT);
        """;
    private static readonly string[] BackupTables = ["sources", "marks", "tags", "projects", "choices", "filters", "licenses"];
    private readonly Database _db;
    private readonly Stack<(string Label, Action Undo)> _undo = new();
    /// <summary>Set when a damaged library was moved aside. Holds the path of the damaged copy.</summary>
    public string? RecoveredFrom { get; }
    public event Action? Changed;

    public LibraryStore(string path)
    {
        var backup = path + ".backup";
        try { _db = new Database(path, Schema); }
        catch (SqliteException)
        {
            RecoveredFrom = path + ".damaged-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            File.Move(path, RecoveredFrom);
            foreach (var s in (string[])["-wal", "-shm"]) if (File.Exists(path + s)) File.Move(path + s, RecoveredFrom + s);
            if (File.Exists(backup)) File.Copy(backup, path);
            try { _db = new Database(path, Schema); }
            catch (SqliteException) { File.Delete(path); _db = new Database(path, Schema); }
        }
        try
        {
            if (!File.Exists(backup) || File.GetLastWriteTimeUtc(backup) < DateTime.UtcNow.AddHours(-20))
            {
                File.Delete(backup + ".new");
                _db.Run("VACUUM INTO $1", backup + ".new");
                File.Move(backup + ".new", backup, true);
            }
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException) { }
    }

    // Sources
    public List<Source> Sources() => _db.Query("SELECT path,recursive FROM sources ORDER BY path", r => new Source(r.GetString(0), r.GetInt32(1) != 0));
    public void AddSource(string path, bool recursive) => _db.Run("INSERT OR REPLACE INTO sources VALUES($1,$2)", path, recursive ? 1 : 0);
    public void RemoveSource(string path) => _db.Run("DELETE FROM sources WHERE path=$1", path);

    // Settings. Sample text is never written here.
    public string? Get(string key) => _db.Query("SELECT value FROM settings WHERE key=$1", r => r.GetString(0), key).FirstOrDefault();
    public void Set(string key, string value) => _db.Run("INSERT OR REPLACE INTO settings VALUES($1,$2)", key, value);

    // Marks and tags
    public Dictionary<FaceId, Mark> Marks() => _db.Query("SELECT hash,idx,favorite,form FROM marks", r => (Id(r), new Mark(r.GetInt32(2) != 0, r.IsDBNull(3) ? null : r.GetString(3)))).ToDictionary(x => x.Item1, x => x.Item2);
    public Dictionary<FaceId, HashSet<string>> Tags() => _db.Query("SELECT hash,idx,tag FROM tags", r => (Id(r), Tag: r.GetString(2))).GroupBy(x => x.Item1).ToDictionary(g => g.Key, g => g.Select(x => x.Tag).ToHashSet(StringComparer.OrdinalIgnoreCase));
    private static FaceId Id(SqliteDataReader r) => new(string.Intern(r.GetString(0)), r.GetInt32(1));

    public void SetFavorite(IReadOnlyCollection<FaceId> faces, bool on) => EditMarks(on ? "Added to favorites" : "Removed from favorites", faces, m => m with { Favorite = on });
    public void SetForm(IReadOnlyCollection<FaceId> faces, string? form) => EditMarks(form is null ? "Correction removed" : $"Marked as {form}", faces, m => m with { Form = form });

    private void EditMarks(string label, IReadOnlyCollection<FaceId> faces, Func<Mark, Mark> edit)
    {
        var all = Marks();
        var before = faces.ToDictionary(f => f, f => all.GetValueOrDefault(f) ?? new Mark(false, null));
        void Write(IEnumerable<KeyValuePair<FaceId, Mark>> rows) => _db.Transaction(() => { foreach (var (f, m) in rows) _db.Run("INSERT OR REPLACE INTO marks VALUES($1,$2,$3,$4)", f.Hash, f.Index, m.Favorite ? 1 : 0, m.Form); });
        Write(before.Select(b => KeyValuePair.Create(b.Key, edit(b.Value))));
        Push(label, () => Write(before));
    }

    public void SetTag(IReadOnlyCollection<FaceId> faces, string tag, bool on)
    {
        tag = tag.Trim();
        if (tag.Length == 0) return;
        var all = Tags();
        var touched = faces.Where(f => (all.GetValueOrDefault(f)?.Contains(tag) ?? false) != on).ToList();
        void Write(bool add) => _db.Transaction(() =>
        {
            foreach (var f in touched)
                if (add) _db.Run("INSERT OR IGNORE INTO tags VALUES($1,$2,$3)", f.Hash, f.Index, tag); else _db.Run("DELETE FROM tags WHERE hash=$1 AND idx=$2 AND tag=$3", f.Hash, f.Index, tag);
        });
        Write(on);
        Push(on ? $"Tagged “{tag}”" : $"Removed tag “{tag}”", () => Write(!on));
    }

    // Undo
    public string? UndoLabel => _undo.TryPeek(out var u) ? u.Label : null;
    public void Undo() { if (_undo.TryPop(out var u)) { u.Undo(); Changed?.Invoke(); } }
    private void Push(string label, Action undo) { _undo.Push((label, undo)); Changed?.Invoke(); }

    // Recently tried
    public void Tried(FaceId f) => _db.Run("INSERT OR REPLACE INTO tried VALUES($1,$2,$3)", f.Hash, f.Index, DateTime.UtcNow.Ticks);
    public HashSet<FaceId> RecentlyTried(int limit = 100) => _db.Query("SELECT hash,idx FROM tried ORDER BY at DESC LIMIT $1", Id, limit).ToHashSet();

    // Projects
    public List<Project> Projects() => _db.Query("SELECT id,name,notes FROM projects ORDER BY name COLLATE NOCASE", r => new Project(r.GetInt64(0), r.GetString(1), r.GetString(2)));
    public long AddProject(string name) { var id = _db.Query("INSERT INTO projects(name) VALUES($1) RETURNING id", r => r.GetInt64(0), name.Trim())[0]; Changed?.Invoke(); return id; }
    public void UpdateProject(Project p) { _db.Run("UPDATE projects SET name=$2,notes=$3 WHERE id=$1", p.Id, p.Name, p.Notes); Changed?.Invoke(); }

    public void DeleteProject(long id)
    {
        var project = Projects().First(p => p.Id == id); var choices = Choices(id);
        _db.Run("DELETE FROM projects WHERE id=$1", id);
        Push($"Deleted project “{project.Name}”", () => _db.Transaction(() => { _db.Run("INSERT INTO projects VALUES($1,$2,$3)", project.Id, project.Name, project.Notes); foreach (var c in choices) Insert(c); }));
    }

    public List<Choice> Choices(long? project = null) => _db.Query("SELECT id,project,name,hash,idx,family,style,postscript,path,axes,spec,text,note,license FROM choices WHERE $1 IS NULL OR project=$1 ORDER BY id", r => new Choice
    {
        Id = r.GetInt64(0), Project = r.GetInt64(1), Name = r.GetString(2), Face = new FaceId(string.Intern(r.GetString(3)), r.GetInt32(4)), Family = r.GetString(5), Style = r.GetString(6), PostScript = r.GetString(7), Path = r.GetString(8),
        Axes = JsonSerializer.Deserialize<Dictionary<string, double>>(r.GetString(9))!, Spec = JsonSerializer.Deserialize<TypeSpec>(r.GetString(10))!, Text = r.IsDBNull(11) ? null : r.GetString(11), Note = r.GetString(12), License = r.GetString(13),
    }, project);

    /// <summary>Saves a decision. The sample is stored only when <see cref="Choice.Text"/> is set.</summary>
    public long AddChoice(Choice c) { var id = Insert(c with { Id = 0 }); Changed?.Invoke(); return id; }

    private long Insert(Choice c) => _db.Query("INSERT INTO choices VALUES($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14) RETURNING id", r => r.GetInt64(0),
        c.Id == 0 ? null : c.Id, c.Project, c.Name, c.Face.Hash, c.Face.Index, c.Family, c.Style, c.PostScript, c.Path, JsonSerializer.Serialize(c.Axes), JsonSerializer.Serialize(c.Spec with { Text = "" }), c.Text, c.Note, c.License)[0];

    public void UpdateChoice(Choice c) { _db.Run("UPDATE choices SET name=$2,note=$3,license=$4 WHERE id=$1", c.Id, c.Name, c.Note, c.License); Changed?.Invoke(); }
    public void DeleteChoice(long id) { var c = Choices().First(x => x.Id == id); _db.Run("DELETE FROM choices WHERE id=$1", id); Push($"Removed “{c.Name}”", () => Insert(c)); }

    // Licence notes are the user's words. Nothing is inferred from the font.
    public string? License(string hash) => _db.Query("SELECT note FROM licenses WHERE hash=$1", r => r.GetString(0), hash).FirstOrDefault();
    public void SetLicense(string hash, string note) { if (note.Trim().Length == 0) _db.Run("DELETE FROM licenses WHERE hash=$1", hash); else _db.Run("INSERT OR REPLACE INTO licenses VALUES($1,$2)", hash, note.Trim()); }

    // Saved filters
    public List<(string Name, string Value)> SavedFilters() => _db.Query("SELECT name,value FROM filters ORDER BY name", r => (r.GetString(0), r.GetString(1)));
    public void SaveFilter(string name, string value) { _db.Run("INSERT OR REPLACE INTO filters VALUES($1,$2)", name.Trim(), value); Changed?.Invoke(); }
    public void DeleteFilter(string name) { _db.Run("DELETE FROM filters WHERE name=$1", name); Changed?.Invoke(); }

    /// <summary>File contents that carry user data, so their catalog entries must survive when the files go away.</summary>
    public HashSet<string> ReferencedHashes() => _db.Query("SELECT hash FROM marks WHERE favorite=1 OR form IS NOT NULL UNION SELECT hash FROM tags UNION SELECT hash FROM choices UNION SELECT hash FROM licenses", r => r.GetString(0)).ToHashSet();

    // A file was replaced by a different build under the same path. The user decides whether their data carries over.
    public List<Review> Reviews() => _db.Query("SELECT id,old,new,path,family FROM reviews", r => new Review(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4)));
    public void AddReview(string oldHash, string newHash, string path, string family) { if (Reviews().All(r => r.OldHash != oldHash || r.NewHash != newHash)) { _db.Run("INSERT INTO reviews(old,new,path,family) VALUES($1,$2,$3,$4)", oldHash, newHash, path, family); Changed?.Invoke(); } }
    public void Resolve(Review r, bool carryOver)
    {
        _db.Transaction(() =>
        {
            if (carryOver)
            {
                _db.Run("INSERT OR IGNORE INTO tags SELECT $2,idx,tag FROM tags WHERE hash=$1", r.OldHash, r.NewHash);
                _db.Run("INSERT OR IGNORE INTO marks SELECT $2,idx,favorite,form FROM marks WHERE hash=$1", r.OldHash, r.NewHash);
                _db.Run("INSERT OR IGNORE INTO licenses SELECT $2,note FROM licenses WHERE hash=$1", r.OldHash, r.NewHash);
                _db.Run("UPDATE choices SET hash=$2 WHERE hash=$1", r.OldHash, r.NewHash);
                _db.Run("DELETE FROM tags WHERE hash=$1", r.OldHash); _db.Run("DELETE FROM marks WHERE hash=$1", r.OldHash); _db.Run("DELETE FROM licenses WHERE hash=$1", r.OldHash);
            }
            _db.Run("DELETE FROM reviews WHERE id=$1", r.Id);
        });
        Changed?.Invoke();
    }

    // Backup
    public void Export(string file)
    {
        var data = BackupTables.ToDictionary(t => t, t => _db.Query($"SELECT * FROM {t}", r => Enumerable.Range(0, r.FieldCount).ToDictionary(r.GetName, i => r.IsDBNull(i) ? null : r.GetValue(i))));
        var temp = file + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(new { app = "Font Finder", version = 1, data }, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, file, true);
    }

    /// <summary>Merges a backup into the current library. Existing entries stay as they are.</summary>
    public int Import(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        if (!doc.RootElement.TryGetProperty("app", out var app) || app.GetString() != "Font Finder" || !doc.RootElement.TryGetProperty("data", out var data)) throw new InvalidDataException("This is not a Font Finder backup.");
        var added = 0;
        _db.Transaction(() =>
        {
            var projects = new Dictionary<long, long>();
            var known = Projects();
            var existing = Choices();
            foreach (var table in BackupTables)
            {
                if (!data.TryGetProperty(table, out var rows)) continue;
                var allowed = _db.Query($"PRAGMA table_info({table})", r => r.GetString(1));
                foreach (var row in rows.EnumerateArray())
                {
                    var v = row.EnumerateObject().Where(p => allowed.Contains(p.Name)).ToDictionary(p => p.Name, p => p.Value.ValueKind switch { JsonValueKind.Number => (object?)p.Value.GetInt64(), JsonValueKind.Null => null, _ => p.Value.GetString() });
                    if (table == "projects")
                    {
                        var old = (long)v["id"]!; var match = known.FirstOrDefault(p => p.Name == (string?)v["name"]);
                        if (match is not null) { projects[old] = match.Id; continue; }
                        projects[old] = _db.Query("INSERT INTO projects(name,notes) VALUES($1,$2) RETURNING id", r => r.GetInt64(0), v["name"], v["notes"])[0]; added++; continue;
                    }
                    if (table == "choices")
                    {
                        if (!projects.TryGetValue((long)v["project"]!, out var p)) continue;
                        v["project"] = p; v.Remove("id");
                        if (existing.Any(c => c.Project == p && c.Name == (string?)v["name"] && c.Face.Hash == (string?)v["hash"] && JsonSerializer.Serialize(c.Axes) == (string?)v["axes"])) continue;
                    }
                    added += _db.Run($"INSERT OR IGNORE INTO {table}({string.Join(',', v.Keys)}) VALUES({string.Join(',', v.Keys.Select((_, i) => "$" + (i + 1)))})", [.. v.Values]);
                }
            }
        });
        _undo.Clear();
        Changed?.Invoke();
        return added;
    }

    public void Dispose() => _db.Dispose();
}
