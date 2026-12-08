using System.Windows;
using System.Windows.Controls;

namespace CafeBar.Modules.Administration.UI;

public partial class AuditView : UserControl
{
    public AuditView()
    {
        InitializeComponent();
    }

    private AuditViewModel ViewModel => (AuditViewModel)DataContext;

    private void Find_Click(object sender, RoutedEventArgs e) => ViewModel.Reload();

    private void Reset_Click(object sender, RoutedEventArgs e) => ViewModel.Reset();
}