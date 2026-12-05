using System.Windows;
using System.Windows.Controls;
using CafeBar.Modules.OrderManagement.Logic;

namespace CafeBar.Modules.OrderManagement.UI;

public partial class OrderItemWindow : Window
{
    private readonly OrderService _service;
    private readonly int _orderId;
    private readonly OrderLineRow? _line;
    private List<int> _selectedIds = new();

    // line == null - новая позиция, иначе изменяем существующую
    public OrderItemWindow(OrderService service, int orderId, OrderLineRow? line)
    {
        InitializeComponent();
        _service = service;
        _orderId = orderId;
        _line = line;

        var menu = service.GetAvailableMenu();
        if (line != null)
        {
            // позицию меню в готовой строке менять нельзя: цена уже зафиксирована
            Title = "Изменение позиции";
            _selectedIds = service.GetSelectedModifierIds(line.OrderItemID);
            QuantityBox.Text = line.Quantity.ToString();
            if (!menu.Any(m => m.MenuItemID == line.MenuItemID))
            {
                // позицию могли скрыть из меню после добавления в заказ
                menu.Add(new OrderMenuRow { MenuItemID = line.MenuItemID, Name = line.Name, Price = line.UnitPrice });
            }
            MenuBox.IsEnabled = false;
        }

        MenuBox.ItemsSource = menu;
        MenuBox.SelectedItem = line == null
            ? menu.FirstOrDefault()
            : menu.First(m => m.MenuItemID == line.MenuItemID);
    }

    private void MenuBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MenuBox.SelectedItem is not OrderMenuRow menu) return;
        var choices = _service.GetModifiers(menu.MenuItemID, _selectedIds);
        ModifiersList.ItemsSource = choices;
        var visibility = choices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ModifiersLabel.Visibility = visibility;
        ModifiersList.Visibility = visibility;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (MenuBox.SelectedItem is not OrderMenuRow menu)
        {
            ErrorText.Text = "Выберите позицию меню.";
            return;
        }
        if (!int.TryParse(QuantityBox.Text.Trim(), out int quantity))
        {
            ErrorText.Text = "Количество должно быть целым числом.";
            return;
        }

        var modifierIds = ((IEnumerable<ModifierChoice>)ModifiersList.ItemsSource)
            .Where(m => m.IsSelected).Select(m => m.ModifierID).ToList();

        string error;
        bool ok = _line == null
            ? _service.TryAddItem(_orderId, menu.MenuItemID, quantity, modifierIds, out error)
            : _service.TryUpdateItem(_line.OrderItemID, quantity, modifierIds, out error);
        if (!ok)
        {
            ErrorText.Text = error;
            return;
        }
        DialogResult = true;
    }
}