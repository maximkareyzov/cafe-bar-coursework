using System.IO;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CafeBar.Data;

/// <summary>Расположение базы данных, настройки подключения и создание контекста.</summary>
public static class AppDatabase
{
    private static DatabaseSettings? _settings;
    private static string? _sqliteOverridePath;

    static AppDatabase()
    {
        // чтобы Npgsql принимал DateTime.Now без ошибки из-за DateTimeKind.Local
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
    }

    // DoNotVerify: без этой опции GetFolderPath возвращает пустую строку, если каталога нет,
    // и база молча создалась бы в текущем рабочем каталоге.
    public static string DirectoryPath { get; } = Path.Combine(
        Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify),
        "CafeBar");

    public static string FilePath => _sqliteOverridePath ?? Path.Combine(DirectoryPath, "cafebar.db");

    public static string SettingsPath { get; } = Path.Combine(DirectoryPath, "dbsettings.json");

    public static DatabaseSettings Settings => _settings ??= DatabaseSettings.Load(SettingsPath);

    public static bool IsPostgreSql =>
        _sqliteOverridePath == null && Settings.Provider == DatabaseProviders.PostgreSql;

    public static string ConnectionSummary => IsPostgreSql
        ? $"PostgreSQL ({Settings.Host}:{Settings.Port}/{Settings.Database})"
        : $"SQLite ({FilePath})";

    public static void ReloadSettings()
    {
        _settings = DatabaseSettings.Load(SettingsPath);
    }

    public static void SaveSettings(DatabaseSettings settings)
    {
        settings.Save(SettingsPath);
        _settings = settings.Clone();
    }

    // переключение на отдельный файл SQLite (используется в автотестах)
    public static void UseSqliteFile(string filePath)
    {
        _sqliteOverridePath = filePath;
    }

    public static void ResetOverride()
    {
        _sqliteOverridePath = null;
        ReloadSettings();
    }

    public static DbContextOptions<CafeBarDbContext> BuildOptions(DatabaseSettings settings, string? sqlitePath = null)
    {
        var builder = new DbContextOptionsBuilder<CafeBarDbContext>();

        if (sqlitePath == null && settings.Provider == DatabaseProviders.PostgreSql)
        {
            builder.UseNpgsql(settings.BuildPostgresConnectionString());
        }
        else
        {
            string path = sqlitePath ?? Path.Combine(DirectoryPath, "cafebar.db");
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            var connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = path,
                ForeignKeys = true,
                DefaultTimeout = 10
            }.ToString();

            builder.UseSqlite(connectionString);
        }

        return builder.Options;
    }

    public static CafeBarDbContext CreateContext()
    {
        var options = BuildOptions(Settings, _sqliteOverridePath);
        return new CafeBarDbContext(options);
    }

    /// <summary>Создаёт базу при первом запуске и применяет миграции (для SQLite) или схему (для PostgreSQL).</summary>
    public static void Initialize()
    {
        using var context = CreateContext();
        if (context.Database.IsNpgsql())
        {
            context.Database.EnsureCreated();
        }
        else
        {
            context.Database.Migrate();
            // режим WAL и таймаут ожидания снижают вероятность блокировки при параллельных запросах
            context.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;");
        }
    }

    public static bool TestConnection(DatabaseSettings settings, out string error)
    {
        if (!settings.Validate(out error)) return false;

        try
        {
            if (settings.Provider == DatabaseProviders.PostgreSql)
            {
                using var conn = new NpgsqlConnection(settings.BuildPostgresConnectionString());
                conn.Open();
            }
            else
            {
                Directory.CreateDirectory(DirectoryPath);
                var cs = new SqliteConnectionStringBuilder
                {
                    DataSource = FilePath,
                    ForeignKeys = true
                }.ToString();
                using var conn = new SqliteConnection(cs);
                conn.Open();
            }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    // повтор при временной блокировке базы (SQLITE_BUSY / SQLITE_LOCKED или конфликт сериализации PostgreSQL)
    public static T RunWithRetry<T>(Func<T> action, int maxAttempts = 8)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return action();
            }
            catch (SqliteException ex) when ((ex.SqliteErrorCode == 5 || ex.SqliteErrorCode == 6) && attempt < maxAttempts)
            {
                Thread.Sleep(40 * attempt);
            }
            catch (DbUpdateException ex) when (ex.InnerException is SqliteException se
                && (se.SqliteErrorCode == 5 || se.SqliteErrorCode == 6) && attempt < maxAttempts)
            {
                Thread.Sleep(40 * attempt);
            }
            catch (PostgresException ex) when (ex.SqlState == "40001" && attempt < maxAttempts)
            {
                Thread.Sleep(40 * attempt);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException pe
                && pe.SqlState == "40001" && attempt < maxAttempts)
            {
                Thread.Sleep(40 * attempt);
            }
        }
    }
}
