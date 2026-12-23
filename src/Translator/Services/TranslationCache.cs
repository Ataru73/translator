using Microsoft.Data.Sqlite;

namespace Translator.Services;

public sealed class TranslationCache : IDisposable
{
    private readonly SqliteConnection _db;

    public TranslationCache(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        _db.Open();
        using var command = _db.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS translations(
                engine TEXT NOT NULL, source TEXT NOT NULL, target TEXT NOT NULL,
                PRIMARY KEY(engine, source)) WITHOUT ROWID
            """;
        command.ExecuteNonQuery();
    }

    public string? Get(string engine, string source)
    {
        using var command = _db.CreateCommand();
        command.CommandText = "SELECT target FROM translations WHERE engine = $e AND source = $s";
        command.Parameters.AddWithValue("$e", engine);
        command.Parameters.AddWithValue("$s", source);
        return command.ExecuteScalar() as string;
    }

    public void Put(string engine, string source, string target)
    {
        using var command = _db.CreateCommand();
        command.CommandText = "INSERT OR REPLACE INTO translations VALUES($e, $s, $t)";
        command.Parameters.AddWithValue("$e", engine);
        command.Parameters.AddWithValue("$s", source);
        command.Parameters.AddWithValue("$t", target);
        command.ExecuteNonQuery();
    }

    public void Dispose() => _db.Dispose();
}
