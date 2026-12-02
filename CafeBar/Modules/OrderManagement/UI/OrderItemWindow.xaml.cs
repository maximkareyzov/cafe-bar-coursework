using System.Windows;
using CafeBar.Modules.OrderManagement.Logic;

namespace CafeBar.Modules.OrderManagement.UI;

public partial class OrderItemWindow : Window
{
    private readonly OrderService _service;
    private readonly int _orderId;

    public OrderItemWindow(OrderService service, int orderId)
    {
        InitializeComponent();
        _service = service;
        _orderId = orderId;
        MenuBox.ItemsSource = service.GetAvailableMenu();
        MenuBox.SelectedIndex = MenuBox.Items.Count > 0 ? 0 : -1;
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
        if (!_service.TryAddItem(_orderId, menu.MenuItemID, quantity, out string error))
        {
            ErrorText.Text = error;
            return;
        }
        DialogResult = true;
    }
}