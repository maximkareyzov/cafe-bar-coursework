using System.Collections.ObjectModel;
using CafeBar.Data;
using CafeBar.Modules.Administration.Logic;
using CafeBar.Modules.StaffManagement.Logic;
using CafeBar.ViewModels;

namespace CafeBar.Modules.Administration.UI;

public class DatabaseViewModel : ViewModelBase
{
    private readonly BackupService _backups = new();
    private string _provider = DatabaseProviders.Sqlite;
    private string _host = "localhost";
    private string _portText = "5432";
    private string _database = "cafebar";
    private string _username = "postgres";
    private string _password = string.Empty;
    private bool _autoBackupEnabled = true;
    private string _backupFolder = string.Empty;
    private string _keepDaysText = "14";
    private string _pgDumpPath = "pg_dump";
    private BackupFileRow? _selectedBackup;
    private string _statusMessage = string.Empty;

    public DatabaseViewModel()
    {
        LoadSettings();
        ReloadBackups();
    }

    public event Action? AuditChanged;

    public string[] Providers => DatabaseProviders.All;

    public string CurrentConnectionText => "Текущее подключение: " + AppDatabase.ConnectionSummary;

    public ObservableCollection<BackupFileRow> Backups { get; } = new();

    public string Provider
    {
        get => _provider;
        set
        {
            if (Set(ref _provider, value)) OnPropertyChanged(nameof(IsPostgreSqlSelected));
        }
    }

    public bool IsPostgreSqlSelected => Provider == DatabaseProviders.PostgreSql;

    public string Host
    {
        get => _host;
        set => Set(ref _host, value ?? string.Empty);
    }

    public string PortText
    {
        get => _portText;
        set => Set(ref _portText, value ?? string.Empty);
    }

    public string Database
    {
        get => _database;
        set => Set(ref _database, value ?? string.Empty);
    }

    public string Username
    {
        get => _username;
        set => Set(ref _username, value ?? string.Empty);
    }

    public string Password
    {
        get => _password;
        set => Set(ref _password, value ?? string.Empty);
    }

    public bool AutoBackupEnabled
    {
        get => _autoBackupEnabled;
        set => Set(ref _autoBackupEnabled, value);
    }

    public string BackupFolder
    {
        get => _backupFolder;
        set => Set(ref _backupFolder, value ?? string.Empty);
    }

    public string KeepDaysText
    {
        get => _keepDaysText;
        set => Set(ref _keepDaysText, value ?? string.Empty);
    }

    public string PgDumpPath
    {
        get => _pgDumpPath;
        set => Set(ref _pgDumpPath, value ?? string.Empty);
    }

    public BackupFileRow? SelectedBackup
    {
        get => _selectedBackup;
        set => Set(ref _selectedBackup, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => Set(ref _statusMessage, value);
    }

    private void LoadSettings()
    {
        var s = AppDatabase.Settings;
        Provider = s.Provider;
        Host = s.Host;
        PortText = s.Port.ToString();
        Database = s.Database;
        Username = s.Username;
        Password = s.Password;
        AutoBackupEnabled = s.AutoBackupEnabled;
        BackupFolder = s.GetEffectiveBackupFolder();
        KeepDaysText = s.BackupKeepDays.ToString();
        PgDumpPath = s.PgDumpPath;
    }

    public void ReloadBackups()
    {
        Backups.Clear();
        foreach (var row in _backups.GetBackups(BackupFolder)) Backups.Add(row);
    }

    private bool TryBuildSettings(out DatabaseSettings settings, out string error)
    {
        settings = new DatabaseSettings();
        if (!int.TryParse(PortText.Trim(), out int port))
        {
            error = "Порт должен быть целым числом.";
            return false;
        }
        if (!int.TryParse(KeepDaysText.Trim(), out int keepDays))
        {
            error = "Срок хранения копий должен быть целым числом.";
            return false;
        }

        settings = new DatabaseSettings
        {
            Provider = Provider,
            Host = Host.Trim(),
            Port = port,
            Database = Database.Trim(),
            Username = Username.Trim(),
            Password = Password,
            AutoBackupEnabled = AutoBackupEnabled,
            BackupFolder = BackupFolder.Trim(),
            BackupKeepDays = keepDays,
            PgDumpPath = PgDumpPath.Trim()
        };

        return settings.Validate(out error);
    }

    public bool TestConnection(out string error)
    {
        if (!TryBuildSettings(out var settings, out error)) return false;
        bool ok = AppDatabase.TestConnection(settings, out error);
        StatusMessage = ok ? "Подключение успешно проверено." : "Ошибка подключения: " + error;
        return ok;
    }

    public bool SaveSettings(out string error)
    {
        if (!TryBuildSettings(out var settings, out error)) return false;

        string prevProvider = AppDatabase.Settings.Provider;
        AppDatabase.SaveSettings(settings);
        OnPropertyChanged(nameof(CurrentConnectionText));
        ReloadBackups();

        StatusMessage = prevProvider != settings.Provider
            ? "Настройки сохранены. Для переключения базы перезапустите приложение."
            : "Настройки сохранены.";
        return true;
    }

    public bool CreateBackupNow(out string error)
    {
        int? employeeId = Session.Current.Employee?.EmployeeID;
        bool ok = _backups.TryCreateBackup(employeeId, out string path, out error, BackupFolder);
        if (ok)
        {
            ReloadBackups();
            AuditChanged?.Invoke();
            StatusMessage = "Создана резервная копия: " + System.IO.Path.GetFileName(path);
        }
        else
        {
            StatusMessage = error;
        }
        return ok;
    }

    public bool RestoreSelected(out string error)
    {
        if (SelectedBackup == null)
        {
            error = "Выберите резервную копию в таблице.";
            return false;
        }

        int? employeeId = Session.Current.Employee?.EmployeeID;
        bool ok = _backups.TryRestoreSqliteBackup(SelectedBackup.FullPath, employeeId, out error, BackupFolder);
        if (ok)
        {
            ReloadBackups();
            AuditChanged?.Invoke();
            StatusMessage = "База восстановлена из " + SelectedBackup.FileName;
        }
        else
        {
            StatusMessage = error;
        }
        return ok;
    }
}
