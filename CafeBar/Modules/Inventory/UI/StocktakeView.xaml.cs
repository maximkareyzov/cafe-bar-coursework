using System.Windows;
using System.Windows.Controls;

namespace CafeBar.Modules.Inventory.UI;

public partial class StocktakeView : UserControl
{
    public StocktakeView()
    {
        InitializeComponent();
    }

    private StocktakeViewModel ViewModel => (StocktakeViewModel)DataContext;

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        // забираем значение из ячейки, которая ещё в режиме редактирования
        Grid.CommitEdit(DataGridEditingUnit.Row, true);

        int count = ViewModel.CountedCount;
        if (count == 0)
        {
            MessageBox.Show("Введите фактический остаток хотя бы у одного ингредиента.", "Инвентаризация",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var answer = MessageBox.Show(
            $"Пересчитано позиций: {count}. Остатки будут заменены фактическими, расхождения запишутся в журнал. Продолжить?",
            "Инвентаризация", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        if (ViewModel.Apply(out string summary, out string error))
        {
            MessageBox.Show(summary, "Инвентаризация", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show(error, "Инвентаризация", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        Grid.CancelEdit(DataGridEditingUnit.Row);
        ViewModel.Reload();
    }
}