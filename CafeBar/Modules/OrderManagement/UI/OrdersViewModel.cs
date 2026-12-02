using System.Collections.ObjectModel;
using CafeBar.Modules.OrderManagement.Logic;
using CafeBar.Modules.StaffManagement.Logic;
using CafeBar.ViewModels;

namespace CafeBar.Modules.OrderManagement.UI;

public class OrdersViewModel : ViewModelBase
{
    private readonly OrderService _service = new();
    private OrderRow? _selectedOrder;
    private OrderLineRow? _selectedLine;
    private string _title = "Выберите заказ";
    private string _totalText = string.Empty;

    public OrdersViewModel()
    {
        Reload();
    }

    public ObservableCollection<OrderRow> Orders { get; } = new();
    public ObservableCollection<OrderLineRow> Lines { get; } = new();

    public OrderService Service => _service;

    public OrderRow? SelectedOrder
    {
        get => _selectedOrder;
        set
        {
            if (!Set(ref _selectedOrder, value)) return;
            OnPropertyChanged(nameof(IsOrderSelected));
            OnPropertyChanged(nameof(CanEditOrder));
            LoadLines();
        }
    }

    public OrderLineRow? SelectedLine
    {
        get => _selectedLine;
        set
        {
            if (Set(ref _selectedLine, value)) OnPropertyChanged(nameof(IsLineSelected));
        }
    }

    public bool IsOrderSelected => _selectedOrder != null;
    public bool IsLineSelected => _selectedLine != null;
    public bool CanEditOrder => _selectedOrder?.Status == OrderStatuses.Open;

    public string Title
    {
        get => _title;
        private set => Set(ref _title, value);
    }

    public string TotalText
    {
        get => _totalText;
        private set => Set(ref _totalText, value);
    }

    public void Reload()
    {
        var employee = Session.Current.Employee;
        if (employee == null) return;

        int? selectedId = SelectedOrder?.OrderID;
        bool seeAll = employee.Role == EmployeeRoles.Administrator;

        Orders.Clear();
        foreach (var row in _service.GetOrders(employee.EmployeeID, seeAll)) Orders.Add(row);
        SelectedOrder = Orders.FirstOrDefault(o => o.OrderID == selectedId);
        LoadLines();
    }

    // true - заказ создан и выбран
    public bool CreateOrder(string type, string tableNumber, out string error)
    {
        error = string.Empty;
        var employee = Session.Current.Employee;
        if (employee == null) return false;

        if (!_service.TryCreate(employee.EmployeeID, type, tableNumber, out int id, out error)) return false;
        Reload();
        SelectedOrder = Orders.FirstOrDefault(o => o.OrderID == id);
        return true;
    }

    public bool DeleteSelectedLine(out string error)
    {
        error = string.Empty;
        if (SelectedLine == null) return true;
        bool ok = _service.TryDeleteItem(SelectedLine.OrderItemID, out error);
        Reload();
        return ok;
    }

    private void LoadLines()
    {
        Lines.Clear();
        if (SelectedOrder == null)
        {
            Title = "Выберите заказ";
            TotalText = string.Empty;
            return;
        }

        foreach (var line in _service.GetLines(SelectedOrder.OrderID)) Lines.Add(line);
        Title = $"Заказ № {SelectedOrder.OrderID}, {SelectedOrder.Place}";
        TotalText = $"Итого: {Lines.Sum(l => l.Sum):0.00}";
    }
}