using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Microsoft.Win32;

namespace CafeBar.Modules.Analytics.UI;

public partial class ReportsView : UserControl
{
    public ReportsView()
    {
        InitializeComponent();
    }

    private ReportsViewModel ViewModel => (ReportsViewModel)DataContext;

    private void Generate_Click(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.Generate(out string error)) ShowError(error);
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "CSV (*.csv)|*.csv",
            FileName = ViewModel.SuggestedFileName,
            DefaultExt = ".csv"
        };
        if (dialog.ShowDialog() != true) return;

        if (ViewModel.Export(dialog.FileName, out string error))
        {
            MessageBox.Show("Отчёт сохранён.", "Отчёты", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            ShowError(error);
        }
    }

    // деньги показываем с двумя знаками, количества и остатки - без лишних нулей
    private void Grid_AutoGeneratingColumn(object sender, DataGridAutoGeneratingColumnEventArgs e)
    {
        if (e.PropertyType != typeof(decimal)) return;
        if (e.Column is not DataGridTextColumn column || column.Binding is not Binding binding) return;

        string name = e.PropertyName;
        bool isQuantity = name.StartsWith("Кол") || name.StartsWith("Остаток") || name.StartsWith("Минимум");
        binding.StringFormat = isQuantity ? "0.###" : "0.00";
    }

    private static void ShowError(string error) =>
        MessageBox.Show(error, "Отчёты", MessageBoxButton.OK, MessageBoxImage.Warning);
}