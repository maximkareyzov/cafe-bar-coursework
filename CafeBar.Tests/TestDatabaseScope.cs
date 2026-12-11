using System.IO;
using CafeBar.Data;
using Microsoft.Data.Sqlite;
using Xunit;

namespace CafeBar.Tests;

// тесты переключают AppDatabase на временную БД, поэтому запускаем их последовательно
[CollectionDefinition("Database", DisableParallelization = true)]
public class DatabaseCollection
{
}

public sealed class TestDatabaseScope : IDisposable
{
    public string TempDirectory { get; }
    public string DbPath { get; }

    public TestDatabaseScope()
    {
        TempDirectory = Path.Combine(Path.GetTempPath(), "CafeBarTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(TempDirectory);
        DbPath = Path.Combine(TempDirectory, "test_cafebar.db");

        AppDatabase.UseSqliteFile(DbPath);
        AppDatabase.Initialize();
    }

    public void Dispose()
    {
        AppDatabase.ResetOverride();
        SqliteConnection.ClearAllPools();
        try
        {
            if (Directory.Exists(TempDirectory)) Directory.Delete(TempDirectory, recursive: true);
        }
        catch
        {
            // временная папка может освобождаться с небольшой задержкой
        }
    }
}
