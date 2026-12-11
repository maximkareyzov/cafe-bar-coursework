using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using CafeBar.Data;
using Microsoft.Data.Sqlite;

namespace CafeBar.Modules.Administration.Logic;

public class BackupFileRow
{
    public string FileName { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public string Provider { get; init; } = string.Empty;
    public string SizeText { get; init; } = string.Empty;
}

public class BackupService
{
    public List<BackupFileRow> GetBackups(string? folder = null)
    {
        string dir = string.IsNullOrWhiteSpace(folder)
            ? AppDatabase.Settings.GetEffectiveBackupFolder()
            : folder;
        if (!Directory.Exists(dir)) return new List<BackupFileRow>();

        var files = Directory.GetFiles(dir, "cafebar_*.db")
            .Concat(Directory.GetFiles(dir, "cafebar_pg_*.sql"));

        return files
            .Select(path => new FileInfo(path))
            .OrderByDescending(f => f.LastWriteTime)
            .Select(f => new BackupFileRow
            {
                FileName = f.Name,
                FullPath = f.FullName,
                CreatedAt = f.LastWriteTime,
                Provider = f.Extension.Equals(".sql", StringComparison.OrdinalIgnoreCase) ? "PostgreSQL" : "SQLite",
                SizeText = FormatSize(f.Length)
            })
            .ToList();
    }

    public bool HasBackupForDate(DateTime date, string? folder = null)
    {
        string dir = string.IsNullOrWhiteSpace(folder)
            ? AppDatabase.Settings.GetEffectiveBackupFolder()
            : folder;
        if (!Directory.Exists(dir)) return false;

        string day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string pattern = AppDatabase.IsPostgreSql
            ? $"cafebar_pg_{day}_*.sql"
            : $"cafebar_{day}_*.db";
        return Directory.GetFiles(dir, pattern).Length > 0;
    }

    // ежедневная резервная копия: создаётся один раз в сутки, если включена в настройках
    public bool RunDailyBackupIfNeeded(out string? createdFile, out string error, string? folder = null)
    {
        createdFile = null;
        error = string.Empty;

        var settings = AppDatabase.Settings;
        if (!settings.AutoBackupEnabled) return true;

        string dir = string.IsNullOrWhiteSpace(folder) ? settings.GetEffectiveBackupFolder() : folder;
        if (HasBackupForDate(DateTime.Today, dir)) return true;

        if (!TryCreateBackup(null, out string filePath, out error, dir)) return false;
        createdFile = filePath;
        return true;
    }

    public bool TryCreateBackup(int? employeeId, out string filePath, out string error, string? folder = null)
    {
        filePath = string.Empty;
        error = string.Empty;

        var settings = AppDatabase.Settings;
        string dir = string.IsNullOrWhiteSpace(folder) ? settings.GetEffectiveBackupFolder() : folder;

        try
        {
            Directory.CreateDirectory(dir);
        }
        catch (Exception ex)
        {
            error = "Не удалось создать папку для копий: " + ex.Message;
            return false;
        }

        string stamp = DateTime.Now.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture);

        if (AppDatabase.IsPostgreSql)
        {
            filePath = Path.Combine(dir, $"cafebar_pg_{stamp}.sql");
            if (!TryCreatePostgresBackup(settings, filePath, out error))
            {
                filePath = string.Empty;
                return false;
            }
        }
        else
        {
            filePath = Path.Combine(dir, $"cafebar_{stamp}.db");
            if (!TryCreateSqliteBackup(AppDatabase.FilePath, filePath, out error))
            {
                filePath = string.Empty;
                return false;
            }
        }

        CleanupOldBackups(dir, settings.BackupKeepDays);

        if (employeeId != null)
        {
            using var db = AppDatabase.CreateContext();
            AuditService.Add(db, employeeId.Value, "Резервная копия",
                $"Создана копия {Path.GetFileName(filePath)} ({(AppDatabase.IsPostgreSql ? "PostgreSQL" : "SQLite")})");
            db.SaveChanges();
        }

        return true;
    }

    // удаление старых копий сверх срока хранения (минимум одна последняя копия всегда остаётся)
    public int CleanupOldBackups(string folder, int keepDays)
    {
        if (keepDays < 1 || !Directory.Exists(folder)) return 0;

        DateTime cutoff = DateTime.Now.AddDays(-keepDays);
        var files = Directory.GetFiles(folder, "cafebar_*.db")
            .Concat(Directory.GetFiles(folder, "cafebar_pg_*.sql"))
            .Select(p => new FileInfo(p))
            .OrderByDescending(f => f.LastWriteTime)
            .ToList();

        int deleted = 0;
        for (int i = 1; i < files.Count; i++)
        {
            if (files[i].LastWriteTime < cutoff)
            {
                try
                {
                    files[i].Delete();
                    deleted++;
                }
                catch
                {
                    // файл мог быть занят другим процессом
                }
            }
        }
        return deleted;
    }

    // восстановление локальной SQLite-базы из выбранного файла копии
    public bool TryRestoreSqliteBackup(string backupPath, int? employeeId, out string error, string? folder = null)
    {
        error = string.Empty;
        if (AppDatabase.IsPostgreSql)
        {
            error = "Восстановление из интерфейса доступно только для SQLite. Для PostgreSQL используйте psql или pg_restore.";
            return false;
        }
        if (!File.Exists(backupPath))
        {
            error = "Файл резервной копии не найден.";
            return false;
        }

        string dir = string.IsNullOrWhiteSpace(folder)
            ? AppDatabase.Settings.GetEffectiveBackupFolder()
            : folder;

        try
        {
            // перед заменой сохраняем страхующую копию текущей базы
            if (File.Exists(AppDatabase.FilePath))
            {
                Directory.CreateDirectory(dir);
                string safetyPath = Path.Combine(dir,
                    $"cafebar_before_restore_{DateTime.Now:yyyy-MM-dd_HHmmss}.db");
                TryCreateSqliteBackup(AppDatabase.FilePath, safetyPath, out _);
            }

            SqliteConnection.ClearAllPools();

            string dbPath = AppDatabase.FilePath;
            string walPath = dbPath + "-wal";
            string shmPath = dbPath + "-shm";
            if (File.Exists(walPath)) File.Delete(walPath);
            if (File.Exists(shmPath)) File.Delete(shmPath);

            File.Copy(backupPath, dbPath, overwrite: true);
            AppDatabase.Initialize();

            if (employeeId != null)
            {
                using var db = AppDatabase.CreateContext();
                if (db.Employees.Any(e => e.EmployeeID == employeeId.Value))
                {
                    AuditService.Add(db, employeeId.Value, "Восстановление БД",
                        $"База восстановлена из {Path.GetFileName(backupPath)}");
                    db.SaveChanges();
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            error = "Не удалось восстановить базу: " + ex.Message;
            return false;
        }
    }

    private static bool TryCreateSqliteBackup(string sourcePath, string targetPath, out string error)
    {
        error = string.Empty;
        if (!File.Exists(sourcePath))
        {
            error = "Файл локальной базы данных не найден.";
            return false;
        }

        try
        {
            var srcCs = new SqliteConnectionStringBuilder { DataSource = sourcePath, Mode = SqliteOpenMode.ReadOnly }.ToString();
            var dstCs = new SqliteConnectionStringBuilder { DataSource = targetPath, Mode = SqliteOpenMode.ReadWriteCreate }.ToString();

            using (var source = new SqliteConnection(srcCs))
            using (var dest = new SqliteConnection(dstCs))
            {
                source.Open();
                dest.Open();
                source.BackupDatabase(dest);
            }
            SqliteConnection.ClearAllPools();
            return true;
        }
        catch (Exception ex)
        {
            error = "Ошибка резервного копирования SQLite: " + ex.Message;
            return false;
        }
    }

    private static bool TryCreatePostgresBackup(DatabaseSettings settings, string targetPath, out string error)
    {
        error = string.Empty;
        string pgDump = string.IsNullOrWhiteSpace(settings.PgDumpPath) ? "pg_dump" : settings.PgDumpPath.Trim();

        var psi = new ProcessStartInfo
        {
            FileName = pgDump,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("-h");
        psi.ArgumentList.Add(settings.Host.Trim());
        psi.ArgumentList.Add("-p");
        psi.ArgumentList.Add(settings.Port.ToString(CultureInfo.InvariantCulture));
        psi.ArgumentList.Add("-U");
        psi.ArgumentList.Add(settings.Username.Trim());
        psi.ArgumentList.Add("-d");
        psi.ArgumentList.Add(settings.Database.Trim());
        psi.ArgumentList.Add("-f");
        psi.ArgumentList.Add(targetPath);

        if (!string.IsNullOrEmpty(settings.Password))
        {
            psi.Environment["PGPASSWORD"] = settings.Password;
        }

        try
        {
            using var proc = Process.Start(psi);
            if (proc == null)
            {
                error = "Не удалось запустить pg_dump.";
                return false;
            }

            string stderr = proc.StandardError.ReadToEnd();
            if (!proc.WaitForExit(60_000))
            {
                proc.Kill(true);
                error = "Превышено время ожидания pg_dump (60 с).";
                return false;
            }

            if (proc.ExitCode != 0)
            {
                if (File.Exists(targetPath)) File.Delete(targetPath);
                error = string.IsNullOrWhiteSpace(stderr)
                    ? $"pg_dump завершился с кодом {proc.ExitCode}."
                    : stderr.Trim();
                return false;
            }
            return true;
        }
        catch (Win32Exception)
        {
            error = "Утилита pg_dump не найдена. Укажите путь к pg_dump.exe из папки PostgreSQL\\bin.";
            return false;
        }
        catch (Exception ex)
        {
            error = "Ошибка резервного копирования PostgreSQL: " + ex.Message;
            return false;
        }
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} Б";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.0} КБ";
        return $"{bytes / (1024.0 * 1024.0):0.00} МБ";
    }
}
