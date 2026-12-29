using Microsoft.Data.Sqlite;

namespace FontFinder.Core.Index;

/// <summary>A small wrapper around one SQLite file. Calls are serialized; writes are journaled.</summary>
public sealed class Database : IDisposable
{
    private readonly SqliteConnection _c;
    private readonly object _gate = new();
    public string Path { get; }

    public Database(string path, string schema)
    {
        Path = path;
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        _c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        try
        {
            _c.Open();
            Run("PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA cache_size=-2000; PRAGMA foreign_keys=ON;");
            if (Query("PRAGMA quick_check(1)", r => r.GetString(0)).FirstOrDefault() != "ok") throw new SqliteException("The database is damaged.", 11);
            Run(schema);
        }
        catch { _c.Dispose(); throw; }
    }

    public int Run(string sql, params object?[] args) { lock (_gate) { using var c = Command(sql, args); return c.ExecuteNonQuery(); } }

    public List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params object?[] args)
    {
        lock (_gate)
        {
            using var c = Command(sql, args); using var r = c.ExecuteReader();
            var l = new List<T>();
            while (r.Read()) l.Add(map(r));
            return l;
        }
    }

    public void Transaction(Action work)
    {
        lock (_gate)
        {
            if (_tx is not null) { work(); return; }
            using var tx = _tx = _c.BeginTransaction();
            try { work(); tx.Commit(); } finally { _tx = null; }
        }
    }
    private SqliteTransaction? _tx;

    private SqliteCommand Command(string sql, object?[] args)
    {
        var c = _c.CreateCommand();
        c.CommandText = sql; c.Transaction = _tx;
        for (var i = 0; i < args.Length; i++) c.Parameters.AddWithValue("$" + (i + 1), args[i] ?? DBNull.Value);
        return c;
    }

    public void Dispose() { lock (_gate) _c.Dispose(); }
}
