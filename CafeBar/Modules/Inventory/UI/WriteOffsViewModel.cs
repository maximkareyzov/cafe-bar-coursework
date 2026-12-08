using System.Collections.ObjectModel;
using CafeBar.Modules.Inventory.Logic;
using CafeBar.ViewModels;

namespace CafeBar.Modules.Inventory.UI;

public class WriteOffsViewModel : ViewModelBase
{
    private readonly StockService _service = new();

    public WriteOffsViewModel()
    {
        Reload();
    }

    // после списания остатки изменились
    public event Action? Changed;

    public StockService Service => _service;

    public ObservableCollection<WriteOffRow> Rows { get; } = new();

    public void Reload()
    {
        Rows.Clear();
        foreach (var row in _service.GetWriteOffs()) Rows.Add(row);
    }

    public void AfterWriteOff()
    {
        Reload();
        Changed?.Invoke();
    }
}