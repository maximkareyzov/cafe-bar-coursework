using System.Windows;
using System.Windows.Controls;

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

    private void AddItem_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedOrder == null) return;
        var window = new OrderItemWindow(ViewModel.Service, ViewModel.SelectedOrder.OrderID)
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

        if (!ViewModel.DeleteSelectedLine(out string error))
        {
            MessageBox.Show(error, "Заказы", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}