using System.Windows;
using System.Windows.Controls;

namespace CafeBar.Modules.Inventory.UI;

public partial class WriteOffsView : UserControl
{
    public WriteOffsView()
    {
        InitializeComponent();
    }

    private WriteOffsViewModel ViewModel => (WriteOffsViewModel)DataContext;

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var window = new WriteOffWindow(ViewModel.Service) { Owner = Window.GetWindow(this), ShowInTaskbar = false };
        if (window.ShowDialog() == true) ViewModel.AfterWriteOff();
    }
}