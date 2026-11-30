using System.Windows;
using System.Windows.Controls;

namespace CafeBar.Modules.TechCards.UI;

public partial class TechCardsView : UserControl
{
    public TechCardsView()
    {
        InitializeComponent();
    }

    private TechCardsViewModel ViewModel => (TechCardsViewModel)DataContext;

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedMenu != null) OpenWindow(ViewModel.SelectedMenu.MenuItemID, null);
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedMenu != null && ViewModel.SelectedLine != null)
        {
            OpenWindow(ViewModel.SelectedMenu.MenuItemID, ViewModel.SelectedLine);
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var line = ViewModel.SelectedLine;
        if (line == null) return;

        var answer = MessageBox.Show($"Убрать «{line.IngredientName}» из техкарты?", "Техкарты",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer == MessageBoxResult.Yes) ViewModel.DeleteSelectedLine();
    }

    // line == null - добавляем новый ингредиент
    private void OpenWindow(int menuItemId, Logic.RecipeLineRow? line)
    {
        var window = new RecipeLineWindow(menuItemId, line) { Owner = Window.GetWindow(this), ShowInTaskbar = false };
        if (window.ShowDialog() == true) ViewModel.Reload();
    }
}