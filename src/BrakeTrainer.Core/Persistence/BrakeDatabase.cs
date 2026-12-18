using Microsoft.Data.Sqlite;

namespace BrakeTrainer.Core.Persistence;

/// <summary>
/// Banco SQLite local com modo WAL: cada gravação é confirmada na hora,
/// então um encerramento inesperado perde no máximo a tentativa em andamento.
/// </summary>
public sealed class BrakeDatabase : IDisposable
{
    private readonly SqliteConnection _connection;

    private BrakeDatabase(SqliteConnection connection, string path)
    {
        _connection = connection;
        Path = path;
    }

    public string Path { get; }

    public int SchemaVersion => Convert.ToInt32(Scalar("PRAGMA user_version;"));

    internal SqliteConnection Connection => _connection;

    public static BrakeDatabase Open(string path)
    {
        string? dir = System.IO.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
        connection.Open();

        var db = new BrakeDatabase(connection, path);
        try
        {
            db.Configure();
            db.Migrate();
            return db;
        }
        catch
        {
            // Não deixa o arquivo travado quando a abertura falha.
            db.Dispose();
            throw;
        }
    }

    private void Configure()
    {
        Execute("PRAGMA journal_mode = WAL;");
        Execute("PRAGMA synchronous = NORMAL;");
        Execute("PRAGMA foreign_keys = ON;");
    }

    /// <summary>Aplica os scripts que faltam, cada um numa transação própria.</summary>
    public void Migrate()
    {
        int current = SchemaVersion;
        for (int version = current; version < Migrations.Scripts.Length; version++)
        {
            using var tx = _connection.BeginTransaction();
            using (var cmd = _connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = Migrations.Scripts[version];
                cmd.ExecuteNonQuery();
            }

            using (var pragma = _connection.CreateCommand())
            {
                pragma.Transaction = tx;
                pragma.CommandText = $"PRAGMA user_version = {version + 1};";
                pragma.ExecuteNonQuery();
            }

            tx.Commit();
        }
    }

    internal void Execute(string sql, params (string Name, object? Value)[] parameters)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        cmd.ExecuteNonQuery();
    }

    internal object? Scalar(string sql, params (string Name, object? Value)[] parameters)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return cmd.ExecuteScalar();
    }

    public void Dispose() => _connection.Dispose();
}
