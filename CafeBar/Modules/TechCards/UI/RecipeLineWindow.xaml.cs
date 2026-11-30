using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using CafeBar.Modules.Inventory.Logic;
using CafeBar.Modules.TechCards.Logic;

namespace CafeBar.Modules.TechCards.UI;

public partial class RecipeLineWindow : Window
{
    private readonly TechCardService _service = new();
    private readonly int _menuItemId;
    private readonly int? _lineId;

    public RecipeLineWindow(int menuItemId, RecipeLineRow? line)
    {
        InitializeComponent();
        _menuItemId = menuItemId;
        var ingredients = new IngredientService().GetRows(string.Empty, false);
        IngredientBox.ItemsSource = ingredients;

        if (line == null)
        {
            HeaderText.Text = "Новый ингредиент";
            return;
        }

        HeaderText.Text = "Состав";
        _lineId = line.RecipItemID;
        IngredientBox.SelectedItem = ingredients.FirstOrDefault(i => i.IngredientID == line.IngredientID);
        AmountBox.Text = line.Amount.ToString("0.###", CultureInfo.CurrentCulture);
    }

    // в подписи показываем единицу выбранного ингредиента
    private void IngredientBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var row = IngredientBox.SelectedItem as IngredientRow;
        AmountLabel.Text = row == null ? "Количество на порцию" : $"Количество на порцию ({row.Unit})";
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (IngredientBox.SelectedItem is not IngredientRow ingredient)
        {
            ShowError("Выберите ингредиент.");
            return;
        }

        // число принимаем и с запятой, и с точкой
        string text = AmountBox.Text.Trim().Replace(',', '.');
        if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal amount))
        {
            ShowError("Количество укажите числом, например 0,2.");
            return;
        }

        if (_service.TrySaveLine(_lineId, _menuItemId, ingredient.IngredientID, amount, out string error))
        {
            DialogResult = true;
            return;
        }

        ShowError(error);
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}