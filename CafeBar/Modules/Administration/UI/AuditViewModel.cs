using System.Collections.ObjectModel;
using CafeBar.Modules.Administration.Logic;
using CafeBar.ViewModels;

namespace CafeBar.Modules.Administration.UI;

public class AuditViewModel : ViewModelBase
{
    private readonly AuditService _service = new();
    private string _search = string.Empty;
    private DateTime? _from;
    private DateTime? _to;

    public AuditViewModel()
    {
        Reload();
    }

    public ObservableCollection<AuditRow> Rows { get; } = new();

    public string Search
    {
        get => _search;
        set => Set(ref _search, value ?? string.Empty);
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

    public void Reload()
    {
        Rows.Clear();
        foreach (var row in _service.GetRows(Search, From, To)) Rows.Add(row);
    }

    public void Reset()
    {
        Search = string.Empty;
        From = null;
        To = null;
        Reload();
    }
}