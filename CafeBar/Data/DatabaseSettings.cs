using System.IO;
using System.Text.Json;
using Npgsql;

namespace CafeBar.Data;

public static class DatabaseProviders
{
    public const string Sqlite = "SQLite";
    public const string PostgreSql = "PostgreSQL";

    public static readonly string[] All = { Sqlite, PostgreSql };
}

// настройки подключения к базе и резервного копирования (хранятся в dbsettings.json)
public class DatabaseSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string Provider { get; set; } = DatabaseProviders.Sqlite;

    // параметры подключения к PostgreSQL для работы по локальной сети
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 5432;
    public string Database { get; set; } = "cafebar";
    public string Username { get; set; } = "postgres";
    public string Password { get; set; } = string.Empty;

    // параметры ежедневных резервных копий
    public bool AutoBackupEnabled { get; set; } = true;
    public string BackupFolder { get; set; } = string.Empty;
    public int BackupKeepDays { get; set; } = 14;
    public string PgDumpPath { get; set; } = "pg_dump";

    public string GetEffectiveBackupFolder() =>
        string.IsNullOrWhiteSpace(BackupFolder)
            ? Path.Combine(AppDatabase.DirectoryPath, "Backups")
            : BackupFolder.Trim();

    public string BuildPostgresConnectionString()
    {
        return new NpgsqlConnectionStringBuilder
        {
            Host = Host.Trim(),
            Port = Port,
            Database = Database.Trim(),
            Username = Username.Trim(),
            Password = Password,
            Timeout = 5,
            CommandTimeout = 30,
            Pooling = true,
            MaxPoolSize = 20
        }.ToString();
    }

    public bool Validate(out string error)
    {
        error = string.Empty;
        if (Provider != DatabaseProviders.Sqlite && Provider != DatabaseProviders.PostgreSql)
        {
            error = "Выберите тип базы данных (SQLite или PostgreSQL).";
            return false;
        }

        if (Provider == DatabaseProviders.PostgreSql)
        {
            if (string.IsNullOrWhiteSpace(Host)) error = "Укажите адрес сервера PostgreSQL.";
            else if (Port is < 1 or > 65535) error = "Порт должен быть от 1 до 65535.";
            else if (string.IsNullOrWhiteSpace(Database)) error = "Укажите имя базы данных.";
            else if (string.IsNullOrWhiteSpace(Username)) error = "Укажите имя пользователя PostgreSQL.";
        }

        if (error.Length == 0 && (BackupKeepDays < 1 || BackupKeepDays > 365))
        {
            error = "Срок хранения копий должен быть от 1 до 365 дней.";
        }

        return error.Length == 0;
    }

    public DatabaseSettings Clone() => new()
    {
        Provider = Provider,
        Host = Host,
        Port = Port,
        Database = Database,
        Username = Username,
        Password = Password,
        AutoBackupEnabled = AutoBackupEnabled,
        BackupFolder = BackupFolder,
        BackupKeepDays = BackupKeepDays,
        PgDumpPath = PgDumpPath
    };

    public static DatabaseSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new DatabaseSettings();
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<DatabaseSettings>(json) ?? new DatabaseSettings();
        }
        catch
        {
            return new DatabaseSettings();
        }
    }

    public void Save(string path)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }
}
