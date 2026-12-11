using System.Windows;
using System.Windows.Controls;

namespace CafeBar.Modules.Administration.UI;

public partial class DatabaseView : UserControl
{
    public DatabaseView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (DataContext is DatabaseViewModel vm && PasswordInput.Password != vm.Password)
            {
                PasswordInput.Password = vm.Password;
            }
        };
    }

    private void Password_Changed(object sender, RoutedEventArgs e)
    {
        if (DataContext is DatabaseViewModel vm)
        {
            vm.Password = PasswordInput.Password;
        }
    }

    private void Test_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not DatabaseViewModel vm) return;
        if (vm.TestConnection(out string error))
        {
            MessageBox.Show("Подключение успешно установлено.", "База данных", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show(error, "Проверка подключения", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not DatabaseViewModel vm) return;
        if (vm.SaveSettings(out string error))
        {
            MessageBox.Show(vm.StatusMessage, "Настройки базы данных", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show(error, "Настройки базы данных", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BackupNow_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not DatabaseViewModel vm) return;
        if (!vm.CreateBackupNow(out string error))
        {
            MessageBox.Show(error, "Резервная копия", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not DatabaseViewModel vm || vm.SelectedBackup == null)
        {
            MessageBox.Show("Выберите резервную копию в списке.", "Восстановление", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var confirm = MessageBox.Show(
            $"Восстановить базу из файла {vm.SelectedBackup.FileName}?\nТекущая база будет предварительно сохранена в папку копий.",
            "Восстановление базы данных",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes) return;

        if (vm.RestoreSelected(out string error))
        {
            MessageBox.Show("База данных восстановлена. Рекомендуется перезайти в приложение.", "Восстановление", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show(error, "Восстановление", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is DatabaseViewModel vm) vm.ReloadBackups();
    }
}
