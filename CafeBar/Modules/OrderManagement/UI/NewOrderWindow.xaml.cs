using System.Windows;
using System.Windows.Controls;
using CafeBar.Modules.OrderManagement.Logic;

namespace CafeBar.Modules.OrderManagement.UI;

public partial class NewOrderWindow : Window
{
    private readonly OrdersViewModel _viewModel;

    public NewOrderWindow(OrdersViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        TypeBox.ItemsSource = OrderTypes.All;
        TypeBox.SelectedIndex = 0;
    }

    private void TypeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        bool isTable = TypeBox.SelectedItem as string == OrderTypes.Table;
        var visibility = isTable ? Visibility.Visible : Visibility.Collapsed;
        TableLabel.Visibility = visibility;
        TableBox.Visibility = visibility;
    }

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        string type = TypeBox.SelectedItem as string ?? string.Empty;
        if (!_viewModel.CreateOrder(type, TableBox.Text, out string error))
        {
            ErrorText.Text = error;
            return;
        }
        DialogResult = true;
    }
}