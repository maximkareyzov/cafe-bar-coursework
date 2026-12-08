using System.Windows;
using CafeBar.Modules.OrderManagement.Logic;
namespace CafeBar.Modules.OrderManagement.UI;
using CafeBar.Modules.StaffManagement.Logic;

public partial class DiscountWindow : Window
{
    private readonly OrderService _service;
    private readonly int _orderId;

    public DiscountWindow(OrderService service, int orderId, decimal current)
    {
        InitializeComponent();
        _service = service;
        _orderId = orderId;
        PercentBox.Text = current.ToString("0.##");
        PercentBox.SelectAll();
        PercentBox.Focus();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var employee = Session.Current.Employee;
        if (employee == null) return;

        if (!_service.TrySetDiscount(_orderId, PercentBox.Text, employee.EmployeeID, out string error))
        {
            ErrorText.Text = error;
            return;
        }
        DialogResult = true;
    }
}