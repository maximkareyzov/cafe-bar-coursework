using System.Data;
using CafeBar.Data;
using CafeBar.Modules.Administration.Logic;
using CafeBar.Modules.Inventory.Logic;
using CafeBar.Modules.OrderManagement.Data;
using CafeBar.Modules.OrderManagement.Logic;
using Microsoft.EntityFrameworkCore;

namespace CafeBar.Modules.Analytics.Logic;

public class ReportResult
{
    public string Name { get; init; } = string.Empty;
    public DataTable Table { get; init; } = new();
    public string Summary { get; init; } = string.Empty;
}

public class ReportService
{
    public const string Sales = "Продажи по дням";
    public const string GuestsByType = "Гости по способу подачи";
    public const string GuestsByHour = "Гости по часам";
    public const string FoodCost = "Фудкост по позициям";
    public const string Stock = "Остатки склада";
    public const string WriteOffs = "Списания за период";

    public static readonly string[] Names = { Sales, GuestsByType, GuestsByHour, FoodCost, Stock, WriteOffs };

    public ReportResult Build(string name, DateTime from, DateTime to) => name switch
    {
        Sales => BuildSales(from, to),
        GuestsByType => BuildGuestsByType(from, to),
        GuestsByHour => BuildGuestsByHour(from, to),
        FoodCost => BuildFoodCost(from, to),
        Stock => BuildStock(),
        WriteOffs => BuildWriteOffs(from, to),
        _ => throw new ArgumentException("Неизвестный отчёт.")
    };

    // запись об экспорте в журнал (путь к файлу не пишем)
    public void LogExport(int employeeId, string reportName, DateTime from, DateTime to)
    {
        using var db = AppDatabase.CreateContext();
        AuditService.Add(db, employeeId, "Экспорт отчёта",
            $"{reportName}, период {from:dd.MM.yyyy}–{to:dd.MM.yyyy}");
        db.SaveChanges();
    }

    // ---- продажи ----

    private static ReportResult BuildSales(DateTime from, DateTime to)
    {
        using var db = AppDatabase.CreateContext();
        var orders = LoadPaid(db, from, to);

        var table = new DataTable();
        table.Columns.Add("Дата", typeof(string));
        table.Columns.Add("Заказов", typeof(int));
        table.Columns.Add("Выручка", typeof(decimal));
        table.Columns.Add("Скидки", typeof(decimal));
        table.Columns.Add("Средний чек", typeof(decimal));

        foreach (var day in orders.GroupBy(o => o.PaidAt!.Value.Date).OrderBy(g => g.Key))
        {
            decimal revenue = day.Sum(o => o.TotalAmount);
            decimal discount = day.Sum(o => Subtotal(o) - o.TotalAmount);
            table.Rows.Add(day.Key.ToString("dd.MM.yyyy"), day.Count(), revenue, discount, Avg(revenue, day.Count()));
        }

        decimal totalRevenue = orders.Sum(o => o.TotalAmount);
        decimal totalDiscount = orders.Sum(o => Subtotal(o) - o.TotalAmount);
        table.Rows.Add("Итого", orders.Count, totalRevenue, totalDiscount, Avg(totalRevenue, orders.Count));

        return new ReportResult
        {
            Name = Sales,
            Table = table,
            Summary = $"Оплачено заказов: {orders.Count}, выручка {totalRevenue:0.00}, скидки {totalDiscount:0.00}, " +
                      $"средний чек {Avg(totalRevenue, orders.Count):0.00}. Учитываются только оплаченные заказы."
        };
    }

    // ---- гости ----

    // количества гостей в базе нет (на диаграммах такого поля нет), поэтому один оплаченный заказ считаем одним чеком
    private static ReportResult BuildGuestsByType(DateTime from, DateTime to)
    {
        using var db = AppDatabase.CreateContext();
        var orders = LoadPaid(db, from, to);

        var table = new DataTable();
        table.Columns.Add("Способ подачи", typeof(string));
        table.Columns.Add("Заказов", typeof(int));
        table.Columns.Add("Доля заказов, %", typeof(decimal));
        table.Columns.Add("Выручка", typeof(decimal));
        table.Columns.Add("Средний чек", typeof(decimal));

        foreach (var g in orders.GroupBy(o => PlaceType(o.TableNumber)).OrderByDescending(g => g.Count()))
        {
            decimal revenue = g.Sum(o => o.TotalAmount);
            table.Rows.Add(g.Key, g.Count(), orders.Count == 0 ? 0 : Math.Round(100m * g.Count() / orders.Count, 1),
                revenue, Avg(revenue, g.Count()));
        }

        return new ReportResult
        {
            Name = GuestsByType,
            Table = table,
            Summary = $"Оплачено заказов: {orders.Count}. Поля «количество гостей» в базе нет, один заказ считается одним чеком."
        };
    }

    private static ReportResult BuildGuestsByHour(DateTime from, DateTime to)
    {
        using var db = AppDatabase.CreateContext();
        var orders = LoadPaid(db, from, to);

        var table = new DataTable();
        table.Columns.Add("Час", typeof(string));
        table.Columns.Add("Заказов", typeof(int));
        table.Columns.Add("Выручка", typeof(decimal));
        table.Columns.Add("Средний чек", typeof(decimal));

        foreach (var g in orders.GroupBy(o => o.CreatedAt.Hour).OrderBy(g => g.Key))
        {
            decimal revenue = g.Sum(o => o.TotalAmount);
            table.Rows.Add($"{g.Key:00}:00–{g.Key:00}:59", g.Count(), revenue, Avg(revenue, g.Count()));
        }

        var peak = orders.GroupBy(o => o.CreatedAt.Hour).OrderByDescending(g => g.Count()).FirstOrDefault();
        return new ReportResult
        {
            Name = GuestsByHour,
            Table = table,
            Summary = peak == null
                ? "За период нет оплаченных заказов."
                : $"Пик: {peak.Key:00}:00–{peak.Key:00}:59, заказов {peak.Count()}. Час считается по времени создания заказа."
        };
    }

    // ---- фудкост ----

    // себестоимость считается по текущей средней закупочной цене ингредиентов
    private static ReportResult BuildFoodCost(DateTime from, DateTime to)
    {
        using var db = AppDatabase.CreateContext();
        var orders = LoadPaid(db, from, to);

        var recipes = db.RecipItems.AsNoTracking().Include(r => r.Ingredient).ToList();
        var portionCost = recipes.GroupBy(r => r.MenuItemID)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.Amount * r.Ingredient.AvgPurchasePrice));

        var lines = orders.SelectMany(o => o.OrderItems).ToList();

        var table = new DataTable();
        table.Columns.Add("Позиция", typeof(string));
        table.Columns.Add("Техкарта", typeof(string));
        table.Columns.Add("Продано", typeof(int));
        table.Columns.Add("Выручка", typeof(decimal));
        table.Columns.Add("Себестоимость", typeof(decimal));
        table.Columns.Add("Фудкост, %", typeof(decimal));
        table.Columns.Add("Прибыль", typeof(decimal));

        decimal totalRevenue = 0, totalCost = 0;
        var rows = lines.GroupBy(l => l.MenuItemID).Select(g =>
        {
            int qty = g.Sum(l => l.Quantity);
            decimal revenue = g.Sum(l => l.Quantity * (l.UnitPrice + l.OrderItemModifiers.Sum(m => m.PriceExtra)));
            bool hasCard = portionCost.TryGetValue(g.Key, out decimal cost);
            return (Name: g.First().MenuItem.Name, HasCard: hasCard, Qty: qty, Revenue: revenue, Cost: cost * qty);
        }).OrderByDescending(r => r.Revenue).ToList();

        foreach (var r in rows)
        {
            totalRevenue += r.Revenue;
            totalCost += r.Cost;
            table.Rows.Add(r.Name, r.HasCard ? "Есть" : "Нет", r.Qty, r.Revenue, r.Cost,
                r.Revenue > 0 ? Math.Round(100m * r.Cost / r.Revenue, 1) : 0m, r.Revenue - r.Cost);
        }

        table.Rows.Add("Итого", string.Empty, rows.Sum(r => r.Qty), totalRevenue, totalCost,
            totalRevenue > 0 ? Math.Round(100m * totalCost / totalRevenue, 1) : 0m, totalRevenue - totalCost);

        return new ReportResult
        {
            Name = FoodCost,
            Table = table,
            Summary = $"Выручка по позициям {totalRevenue:0.00} (до скидки на заказ), себестоимость {totalCost:0.00}, " +
                      $"фудкост {(totalRevenue > 0 ? 100m * totalCost / totalRevenue : 0m):0.0}%. " +
                      "У позиций без техкарты себестоимость 0. Цены ингредиентов берутся текущие."
        };
    }

    // ---- склад ----

    private static ReportResult BuildStock()
    {
        var rows = new IngredientService().GetRows(string.Empty, false);

        var table = new DataTable();
        table.Columns.Add("Ингредиент", typeof(string));
        table.Columns.Add("Ед.", typeof(string));
        table.Columns.Add("Остаток", typeof(decimal));
        table.Columns.Add("Минимум", typeof(decimal));
        table.Columns.Add("Средняя цена", typeof(decimal));
        table.Columns.Add("Стоимость", typeof(decimal));
        table.Columns.Add("Статус", typeof(string));

        foreach (var r in rows)
        {
            table.Rows.Add(r.Name, r.Unit, r.Stock, r.MinThreshold, r.AvgPrice, r.Stock * r.AvgPrice, r.Status);
        }

        decimal total = rows.Sum(r => r.Stock * r.AvgPrice);
        int low = rows.Count(r => r.IsLow);
        table.Rows.Add("Итого", string.Empty, DBNull.Value, DBNull.Value, DBNull.Value, total, string.Empty);

        return new ReportResult
        {
            Name = Stock,
            Table = table,
            Summary = $"Ингредиентов: {rows.Count}, стоимость остатков {total:0.00}, ниже порога: {low}. Отчёт на текущий момент, период не используется."
        };
    }

    private static ReportResult BuildWriteOffs(DateTime from, DateTime to)
    {
        using var db = AppDatabase.CreateContext();
        var items = db.InventoryWriteOffs.AsNoTracking().Include(w => w.Ingredient).Include(w => w.Employee).ToList()
            .Where(w => w.CreatedAt.Date >= from.Date && w.CreatedAt.Date <= to.Date)
            .OrderBy(w => w.CreatedAt).ToList();

        var table = new DataTable();
        table.Columns.Add("Дата", typeof(string));
        table.Columns.Add("Ингредиент", typeof(string));
        table.Columns.Add("Количество", typeof(decimal));
        table.Columns.Add("Ед.", typeof(string));
        table.Columns.Add("Сумма", typeof(decimal));
        table.Columns.Add("Причина", typeof(string));
        table.Columns.Add("Сотрудник", typeof(string));

        foreach (var w in items)
        {
            table.Rows.Add(w.CreatedAt.ToString("dd.MM.yyyy HH:mm"), w.Ingredient.Name, w.Quantity,
                w.Ingredient.Unit, w.Quantity * w.Ingredient.AvgPurchasePrice, w.Reason, w.Employee.FullName);
        }

        decimal total = items.Sum(w => w.Quantity * w.Ingredient.AvgPurchasePrice);
        table.Rows.Add("Итого", string.Empty, DBNull.Value, string.Empty, total, string.Empty, string.Empty);

        return new ReportResult
        {
            Name = WriteOffs,
            Table = table,
            Summary = $"Списаний: {items.Count}, на сумму {total:0.00} (по текущей средней закупочной цене)."
        };
    }

    // ---- общее ----

    // оплаченные заказы за период по дате оплаты; фильтруем в коде (SQLite и даты/decimal)
    private static List<Orders> LoadPaid(CafeBarDbContext db, DateTime from, DateTime to)
    {
        return db.Orders.AsNoTracking()
            .Include(o => o.OrderItems).ThenInclude(i => i.MenuItem)
            .Include(o => o.OrderItems).ThenInclude(i => i.OrderItemModifiers)
            .Where(o => o.Status == OrderStatuses.Paid)
            .ToList()
            .Where(o => o.PaidAt != null && o.PaidAt.Value.Date >= from.Date && o.PaidAt.Value.Date <= to.Date)
            .ToList();
    }

    // сумма заказа до скидки
    private static decimal Subtotal(Orders o) =>
        o.OrderItems.Sum(i => i.Quantity * (i.UnitPrice + i.OrderItemModifiers.Sum(m => m.PriceExtra)));

    private static decimal Avg(decimal sum, int count) => count == 0 ? 0 : Math.Round(sum / count, 2);

    private static string PlaceType(string? stored) =>
        string.IsNullOrEmpty(stored) ? "Не указано"
        : stored is OrderTypes.Bar or OrderTypes.Takeaway ? stored
        : OrderTypes.Table;
}