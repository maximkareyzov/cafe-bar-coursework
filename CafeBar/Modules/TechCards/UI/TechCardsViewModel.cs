using System.Collections.ObjectModel;
using CafeBar.Modules.StaffManagement.Logic;
using CafeBar.Modules.TechCards.Logic;
using CafeBar.ViewModels;

namespace CafeBar.Modules.TechCards.UI;

public class TechCardsViewModel : ViewModelBase
{
    private readonly TechCardService _service = new();
    private TechCardRow? _selectedMenu;
    private RecipeLineRow? _selectedLine;
    private string _title = "Выберите позицию меню";
    private string _costText = string.Empty;
    private string _profitText = string.Empty;
    private string _yieldText = string.Empty;

    public TechCardsViewModel()
    {
        Reload();
    }

    public ObservableCollection<TechCardRow> MenuRows { get; } = new();

    public ObservableCollection<RecipeLineRow> Lines { get; } = new();

    // менять состав может только администратор
    public bool CanEdit => Session.Current.Employee?.Role == EmployeeRoles.Administrator;

    public TechCardRow? SelectedMenu
    {
        get => _selectedMenu;
        set
        {
            if (!Set(ref _selectedMenu, value)) return;
            OnPropertyChanged(nameof(IsMenuSelected));
            LoadLines();
        }
    }

    public RecipeLineRow? SelectedLine
    {
        get => _selectedLine;
        set
        {
            if (Set(ref _selectedLine, value)) OnPropertyChanged(nameof(IsLineSelected));
        }
    }

    public bool IsMenuSelected => _selectedMenu != null;

    public bool IsLineSelected => _selectedLine != null;

    public string Title
    {
        get => _title;
        private set => Set(ref _title, value);
    }

    public string CostText
    {
        get => _costText;
        private set => Set(ref _costText, value);
    }

    public string ProfitText
    {
        get => _profitText;
        private set => Set(ref _profitText, value);
    }

    public string YieldText
    {
        get => _yieldText;
        private set => Set(ref _yieldText, value);
    }

    public void Reload()
    {
        int? selectedId = SelectedMenu?.MenuItemID;
        MenuRows.Clear();
        foreach (var row in _service.GetMenuRows()) MenuRows.Add(row);
        SelectedMenu = MenuRows.FirstOrDefault(r => r.MenuItemID == selectedId);
        // если выбранной позиции нет, SelectedMenu не изменится, поэтому обновляем вручную
        LoadLines();
    }

    public void DeleteSelectedLine()
    {
        if (SelectedLine == null) return;
        _service.DeleteLine(SelectedLine.RecipItemID);
        Reload();
    }

    private void LoadLines()
    {
        Lines.Clear();
        if (SelectedMenu == null)
        {
            Title = "Выберите позицию меню";
            CostText = string.Empty;
            ProfitText = string.Empty;
            YieldText = string.Empty;
            return;
        }

        foreach (var line in _service.GetLines(SelectedMenu.MenuItemID)) Lines.Add(line);

        decimal cost = Lines.Sum(l => l.Cost);
        decimal price = SelectedMenu.Price;
        decimal profit = price - cost;

        Title = SelectedMenu.Name;
        CostText = $"Себестоимость порции: {cost:0.00}";
        ProfitText = price > 0
            ? $"Цена {price:0.00}, прибыль {profit:0.00} ({profit / price * 100:0.#}%)"
            : "Цена в меню не задана";

        // выход считаем по ингредиентам в г и мл, кг и л переводим
        decimal yield = Lines.Sum(l => l.Unit switch
        {
            "г" or "мл" => l.Amount,
            "кг" or "л" => l.Amount * 1000,
            _ => 0m
        });
        YieldText = yield > 0 ? $"Выход порции: {yield:0.#} г/мл" : "Выход порции: не рассчитан";
    }
}