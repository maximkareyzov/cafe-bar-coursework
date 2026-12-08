using System.Windows;
using CafeBar.Modules.Inventory.Logic;
using CafeBar.Modules.StaffManagement.Logic;

namespace CafeBar.Modules.Inventory.UI;

public partial class WriteOffWindow : Window
{
    private readonly StockService _service;

    // пункт списка: ингредиент с текущим остатком
    private record IngredientChoice(int Id, string Display);

    public WriteOffWindow(StockService service)
    {
        InitializeComponent();
        _service = service;

        IngredientBox.ItemsSource = new IngredientService().GetRows(string.Empty, false)
            .Select(r => new IngredientChoice(r.IngredientID, $"{r.Name} (остаток {r.Stock:0.###} {r.Unit})"))
            .ToList();
        IngredientBox.SelectedIndex = IngredientBox.Items.Count > 0 ? 0 : -1;
        ReasonBox.ItemsSource = WriteOffReasons.All;
        ReasonBox.SelectedIndex = 0;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var employee = Session.Current.Employee;
        if (employee == null) return;

        if (IngredientBox.SelectedItem is not IngredientChoice ingredient)
        {
            ErrorText.Text = "Выберите ингредиент.";
            return;
        }
        if (!StockService.TryParseNumber(QuantityBox.Text, out decimal quantity))
        {
            ErrorText.Text = "Введите количество числом, например 1,5.";
            return;
        }
        if (!_service.TryWriteOff(ingredient.Id, quantity, ReasonBox.Text, employee.EmployeeID, out string error))
        {
            ErrorText.Text = error;
            return;
        }
        DialogResult = true;
    }
}