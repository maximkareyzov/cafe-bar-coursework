using System.Windows;
using CafeBar.Modules.OrderManagement.Logic;

namespace CafeBar.Modules.OrderManagement.UI;

public partial class PaymentWindow : Window
{
    private readonly OrdersViewModel _viewModel;

    public PaymentWindow(OrdersViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        SumText.Text = $"К оплате: {viewModel.SelectedOrder?.TotalAmount:0.00}";
        TypeBox.ItemsSource = PaymentTypes.All;
        TypeBox.SelectedIndex = 0;
    }

    private void Pay_Click(object sender, RoutedEventArgs e)
    {
        string type = TypeBox.SelectedItem as string ?? string.Empty;
        if (!_viewModel.Pay(type, out string warning, out string error))
        {
            ErrorText.Text = error;
            return;
        }

        if (warning.Length > 0)
        {
            MessageBox.Show(warning, "Оплата", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        DialogResult = true;
    }
}