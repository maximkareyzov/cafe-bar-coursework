using System.Collections.ObjectModel;
using CafeBar.Modules.Inventory.Logic;
using CafeBar.Modules.StaffManagement.Logic;
using CafeBar.ViewModels;

namespace CafeBar.Modules.Inventory.UI;

public class StocktakeViewModel : ViewModelBase
{
    private readonly StockService _service = new();

    public StocktakeViewModel()
    {
        Reload();
    }

    // после инвентаризации остатки на складе изменились
    public event Action? Applied;

    public ObservableCollection<StocktakeRow> Rows { get; } = new();

    public int CountedCount => Rows.Count(r => r.Actual != null);

    // заново загружает остатки, введённые значения сбрасываются
    public void Reload()
    {
        Rows.Clear();
        foreach (var row in _service.GetStocktakeRows()) Rows.Add(row);
    }

    public bool Apply(out string summary, out string error)
    {
        summary = string.Empty;
        error = string.Empty;
        var employee = Session.Current.Employee;
        if (employee == null) return false;

        var counted = Rows.Where(r => r.Actual != null).ToList();
        if (!_service.TryApplyStocktake(counted, employee.EmployeeID, out summary, out error)) return false;

        Reload();
        Applied?.Invoke();
        return true;
    }
}