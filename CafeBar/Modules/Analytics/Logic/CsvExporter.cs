using System.Data;
using System.Globalization;
using System.Text;
using System.IO;

namespace CafeBar.Modules.Analytics.Logic;

public static class CsvExporter
{
    // разделитель ; и запятая в числах: так файл правильно открывается в русском Excel
    private static readonly CultureInfo Russian = new("ru-RU");

    public static void Write(string path, DataTable table)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(";", table.Columns.Cast<DataColumn>().Select(c => Escape(c.ColumnName))));

        foreach (DataRow row in table.Rows)
        {
            sb.AppendLine(string.Join(";", row.ItemArray.Select(Format)));
        }

        // BOM нужен, чтобы Excel распознал UTF-8 и кириллицу
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    private static string Format(object? value) => value switch
    {
        null or DBNull => string.Empty,
        decimal d => d.ToString("0.00", Russian),
        DateTime dt => dt.ToString("dd.MM.yyyy HH:mm", Russian),
        IFormattable f => f.ToString(null, Russian),
        _ => Escape(value.ToString() ?? string.Empty)
    };

    private static string Escape(string text) =>
        text.IndexOfAny(new[] { ';', '"', '\n', '\r' }) >= 0
            ? "\"" + text.Replace("\"", "\"\"") + "\""
            : text;
}