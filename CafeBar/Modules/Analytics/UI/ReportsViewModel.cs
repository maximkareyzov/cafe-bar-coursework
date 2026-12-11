using System.Data;
using CafeBar.Modules.Analytics.Logic;
using CafeBar.Modules.StaffManagement.Logic;
using CafeBar.ViewModels;
using System.IO;

namespace CafeBar.Modules.Analytics.UI;

public class ReportsViewModel : ViewModelBase
{
    private readonly ReportService _service = new();
    private string _selectedReport = ReportService.Sales;
    private DateTime? _from;
    private DateTime? _to;
    private DataView? _table;
    private string _summary = string.Empty;
    private ReportResult? _current;

    public ReportsViewModel()
    {
        // по умолчанию период - с начала текущего месяца по сегодня
        var today = DateTime.Today;
        _from = new DateTime(today.Year, today.Month, 1);
        _to = today;
        Generate(out _);
    }

    public string[] Reports => ReportService.Names;

    public string SelectedReport
    {
        get => _selectedReport;
        set => Set(ref _selectedReport, value);
    }

    public DateTime? From
    {
        get => _from;
        set => Set(ref _from, value);
    }

    public DateTime? To
    {
        get => _to;
        set => Set(ref _to, value);
    }

    public DataView? Table
    {
        get => _table;
        private set => Set(ref _table, value);
    }

    public string Summary
    {
        get => _summary;
        private set => Set(ref _summary, value);
    }

    public bool Generate(out string error)
    {
        error = string.Empty;
        if (From == null || To == null)
        {
            error = "Укажите обе даты периода.";
            return false;
        }
        if (From.Value.Date > To.Value.Date)
        {
            error = "Дата «с» не может быть позже даты «по».";
            return false;
        }

        _current = _service.Build(SelectedReport, From.Value, To.Value);
        Table = _current.Table.DefaultView;
        Summary = _current.Summary;
        return true;
    }

    // формирует отчёт заново и сохраняет его в CSV
    public bool Export(string path, out string error)
    {
        error = string.Empty;
        if (!Generate(out error) || _current == null) return false;

        try
        {
            CsvExporter.Write(path, _current.Table);
        }
        catch (IOException ex)
        {
            error = "Не удалось записать файл: " + ex.Message;
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            error = "Нет доступа к выбранной папке. Выберите другую.";
            return false;
        }

        var employee = Session.Current.Employee;
        if (employee != null) _service.LogExport(employee.EmployeeID, _current.Name, From!.Value, To!.Value);
        return true;
    }

    public string SuggestedFileName =>
        $"{SelectedReport} {From:yyyy-MM-dd} — {To:yyyy-MM-dd}.csv";
}