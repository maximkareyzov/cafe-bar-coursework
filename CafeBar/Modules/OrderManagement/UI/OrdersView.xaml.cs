using System.Windows;
using System.Windows.Controls;
using CafeBar.Modules.OrderManagement.Logic;

namespace CafeBar.Modules.OrderManagement.UI;

public partial class OrdersView : UserControl
{
    public OrdersView()
    {
        InitializeComponent();
    }

    private OrdersViewModel ViewModel => (OrdersViewModel)DataContext;

    private void NewOrder_Click(object sender, RoutedEventArgs e)
    {
        var window = new NewOrderWindow(ViewModel) { Owner = Window.GetWindow(this), ShowInTaskbar = false };
        window.ShowDialog();
    }

    private void AddItem_Click(object sender, RoutedEventArgs e) => OpenItemWindow(null);

    private void EditItem_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedLine != null) OpenItemWindow(ViewModel.SelectedLine);
    }

    // line == null - добавляем новую позицию
    private void OpenItemWindow(OrderLineRow? line)
    {
        if (ViewModel.SelectedOrder == null) return;
        var window = new OrderItemWindow(ViewModel.Service, ViewModel.SelectedOrder.OrderID, line)
        {
            Owner = Window.GetWindow(this),
            ShowInTaskbar = false
        };
        if (window.ShowDialog() == true) ViewModel.Reload();
    }

    private void DeleteItem_Click(object sender, RoutedEventArgs e)
    {
        var line = ViewModel.SelectedLine;
        if (line == null) return;

        var answer = MessageBox.Show($"Убрать «{line.Name}» из заказа?", "Заказы",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        if (!ViewModel.DeleteSelectedLine(out string error)) ShowError(error);
    }

    private void Discount_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedOrder == null) return;
        var window = new DiscountWindow(ViewModel.Service, ViewModel.SelectedOrder.OrderID,
            ViewModel.SelectedOrder.DiscountPercent)
        {
            Owner = Window.GetWindow(this),
            ShowInTaskbar = false
        };
        if (window.ShowDialog() == true) ViewModel.Reload();
    }

    private void Ready_Click(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.ChangeStatus(OrderStatuses.Ready, out string error)) ShowError(error);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        var order = ViewModel.SelectedOrder;
        if (order == null) return;

        var answer = MessageBox.Show($"Отменить заказ № {order.OrderID}? Это действие нельзя отменить.", "Заказы",
            MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;

        if (!ViewModel.ChangeStatus(OrderStatuses.Cancelled, out string error)) ShowError(error);
    }

    private static void ShowError(string error) =>
        MessageBox.Show(error, "Заказы", MessageBoxButton.OK, MessageBoxImage.Warning);

    private void Pay_Click(object sender, RoutedEventArgs e)
    {
        var order = ViewModel.SelectedOrder;
        if (order == null) return;

        var window = new PaymentWindow(ViewModel) { Owner = Window.GetWindow(this), ShowInTaskbar = false };
        if (window.ShowDialog() == true) ShowReceipt(order.OrderID);
    }

    private void Receipt_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedOrder != null) ShowReceipt(ViewModel.SelectedOrder.OrderID);
    }

    private void ShowReceipt(int orderId)
    {
        var window = new ReceiptWindow(ViewModel.Service.BuildReceipt(orderId))
        {
            Owner = Window.GetWindow(this),
            ShowInTaskbar = false
        };
        window.ShowDialog();
    }
}