using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace CafeBar.Modules.OrderManagement.UI;

public partial class ReceiptWindow : Window
{
    private readonly string _text;

    public ReceiptWindow(string text)
    {
        InitializeComponent();
        _text = text;
        ReceiptBox.Text = text;
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(_text);
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true) return;

        var document = new FlowDocument(new Paragraph(new Run(_text)))
        {
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            PageWidth = dialog.PrintableAreaWidth,
            PagePadding = new Thickness(20)
        };
        dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, "Чек");
    }
}