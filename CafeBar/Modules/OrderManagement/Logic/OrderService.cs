using CafeBar.Data;
using CafeBar.Modules.OrderManagement.Data;
using Microsoft.EntityFrameworkCore;
using CafeBar.Modules.MenuManagement.Data;

namespace CafeBar.Modules.OrderManagement.Logic;

// способы подачи; хранятся в Orders.TableNumber (отдельного поля на диаграммах нет)
public static class OrderTypes
{
    public const string Table = "Стол";
    public const string Bar = "Стойка";
    public const string Takeaway = "Навынос";

    public static readonly string[] All = { Table, Bar, Takeaway };

    public static string ToStored(string type, string tableNumber) =>
        type == Table ? tableNumber.Trim() : type;

    public static string ToDisplay(string? stored) =>
        string.IsNullOrEmpty(stored) ? "—"
        : stored is Bar or Takeaway ? stored
        : $"Стол {stored}";
}

// статусы заказа; «Оплачен» появится на этапе 12
public static class OrderStatuses
{
    public const string Open = "Открыт";
    public const string Ready = "Готов";
    public const string Cancelled = "Отменён";
}

public class OrderRow
{
    public int OrderID { get; init; }
    public string Place { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string EmployeeName { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public decimal DiscountPercent { get; init; }
    public decimal TotalAmount { get; init; }
}

public class OrderLineRow
{
    public int OrderItemID { get; init; }
    public int MenuItemID { get; init; }
    public string Name { get; init; } = string.Empty;
    public string ModifiersText { get; init; } = string.Empty;
    public int Quantity { get; init; }
    public decimal UnitPrice { get; init; }
    public decimal ModifiersExtra { get; init; }

    public string NameWithModifiers =>
        ModifiersText.Length == 0 ? Name : $"{Name} ({ModifiersText})";

    // цена одной порции с модификаторами
    public decimal PortionPrice => UnitPrice + ModifiersExtra;
    public decimal Sum => Quantity * PortionPrice;
}

public class OrderMenuRow
{
    public int MenuItemID { get; init; }
    public string Name { get; init; } = string.Empty;
    public decimal Price { get; init; }

    public string Display => $"{Name} — {Price:0.00}";
}

// модификатор в окне позиции
public class ModifierChoice
{
    public int ModifierID { get; init; }
    public string GroupName { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public decimal PriceExtra { get; init; }
    public bool IsSelected { get; set; }

    public string Display => PriceExtra == 0
        ? $"{GroupName}: {Name}"
        : $"{GroupName}: {Name} (+{PriceExtra:0.00})";
}

public class OrderService
{
    public List<OrderRow> GetOrders(int employeeId, bool seeAll)
    {
        using var db = AppDatabase.CreateContext();
        var query = db.Orders.AsNoTracking().Include(o => o.Employee).AsQueryable();
        if (!seeAll) query = query.Where(o => o.EmployeeID == employeeId);

        return query.ToList()
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new OrderRow
            {
                OrderID = o.OrderID,
                Place = OrderTypes.ToDisplay(o.TableNumber),
                Status = o.Status,
                EmployeeName = o.Employee.FullName,
                CreatedAt = o.CreatedAt,
                DiscountPercent = o.DiscountPercent,
                TotalAmount = o.TotalAmount
            })
            .ToList();
    }

    public List<OrderLineRow> GetLines(int orderId)
    {
        using var db = AppDatabase.CreateContext();
        return db.OrderItems.AsNoTracking()
            .Include(i => i.MenuItem)
            .Include(i => i.OrderItemModifiers).ThenInclude(m => m.Modifier)
            .Where(i => i.OrderID == orderId)
            .ToList()
            .Select(i => new OrderLineRow
            {
                OrderItemID = i.OrderItemID,
                MenuItemID = i.MenuItemID,
                Name = i.MenuItem.Name,
                ModifiersText = string.Join(", ", i.OrderItemModifiers.Select(m => m.Modifier.Name)),
                Quantity = i.Quantity,
                UnitPrice = i.UnitPrice,
                ModifiersExtra = i.OrderItemModifiers.Sum(m => m.PriceExtra)
            })
            .OrderBy(l => l.OrderItemID)
            .ToList();
    }

    public List<OrderMenuRow> GetAvailableMenu()
    {
        using var db = AppDatabase.CreateContext();
        return db.MenuItems.AsNoTracking()
            .Where(m => m.IsAvailable)
            .ToList()
            .Select(m => new OrderMenuRow { MenuItemID = m.MenuItemID, Name = m.Name, Price = m.Price })
            .OrderBy(m => m.Name, StringComparer.CurrentCulture)
            .ToList();
    }

    // модификаторы позиции меню; selectedIds - уже выбранные (при изменении позиции заказа)
    public List<ModifierChoice> GetModifiers(int menuItemId, IEnumerable<int>? selectedIds = null)
    {
        var selected = selectedIds?.ToHashSet() ?? new HashSet<int>();
        using var db = AppDatabase.CreateContext();
        return db.Modifiers.AsNoTracking()
            .Where(m => m.MenuItemID == menuItemId)
            .ToList()
            .OrderBy(m => m.GroupName, StringComparer.CurrentCulture)
            .ThenBy(m => m.Name, StringComparer.CurrentCulture)
            .Select(m => new ModifierChoice
            {
                ModifierID = m.ModifierID,
                GroupName = m.GroupName,
                Name = m.Name,
                PriceExtra = m.PriceExtra,
                IsSelected = selected.Contains(m.ModifierID)
            })
            .ToList();
    }

    public List<int> GetSelectedModifierIds(int orderItemId)
    {
        using var db = AppDatabase.CreateContext();
        return db.OrderItems.AsNoTracking()
            .Include(i => i.OrderItemModifiers)
            .Where(i => i.OrderItemID == orderItemId)
            .ToList()
            .SelectMany(i => i.OrderItemModifiers.Select(m => m.ModifierID))
            .ToList();
    }

    public bool TryCreate(int employeeId, string type, string tableNumber, out int orderId, out string error)
    {
        orderId = 0;
        error = string.Empty;

        if (!OrderTypes.All.Contains(type))
        {
            error = "Выберите стол, стойку или навынос.";
            return false;
        }
        if (type == OrderTypes.Table && string.IsNullOrWhiteSpace(tableNumber))
        {
            error = "Укажите номер стола.";
            return false;
        }

        using var db = AppDatabase.CreateContext();
        var order = new Orders
        {
            EmployeeID = employeeId,
            TableNumber = OrderTypes.ToStored(type, tableNumber),
            Status = OrderStatuses.Open,
            DiscountPercent = 0,
            TotalAmount = 0,
            CreatedAt = DateTime.Now
        };
        db.Orders.Add(order);
        db.SaveChanges();
        orderId = order.OrderID;
        return true;
    }

    // цена и надбавки фиксируются в момент добавления и дальше не меняются
    public bool TryAddItem(int orderId, int menuItemId, int quantity, IList<int> modifierIds, out string error)
    {
        error = string.Empty;
        if (quantity <= 0)
        {
            error = "Количество должно быть больше нуля.";
            return false;
        }

        using var db = AppDatabase.CreateContext();
        var order = db.Orders.SingleOrDefault(o => o.OrderID == orderId);
        if (order == null)
        {
            error = "Заказ не найден.";
            return false;
        }
        if (order.Status != OrderStatuses.Open)
        {
            error = "Заказ уже нельзя изменять.";
            return false;
        }

        var menu = db.MenuItems.SingleOrDefault(m => m.MenuItemID == menuItemId);
        if (menu == null || !menu.IsAvailable)
        {
            error = "Позиция недоступна для заказа.";
            return false;
        }

        var modifiers = LoadModifiers(db, menuItemId, modifierIds, out error);
        if (modifiers == null) return false;

        var line = new OrderItems
        {
            OrderID = orderId,
            MenuItemID = menuItemId,
            Quantity = quantity,
            UnitPrice = menu.Price
        };
        foreach (var m in modifiers)
        {
            line.OrderItemModifiers.Add(new OrderItemModifiers { ModifierID = m.ModifierID, PriceExtra = m.PriceExtra });
        }
        db.OrderItems.Add(line);
        db.SaveChanges();
        RecalculateTotal(db, order);
        return true;
    }

    // меняем количество и набор модификаторов; цена позиции остаётся зафиксированной
    public bool TryUpdateItem(int orderItemId, int quantity, IList<int> modifierIds, out string error)
    {
        error = string.Empty;
        if (quantity <= 0)
        {
            error = "Количество должно быть больше нуля.";
            return false;
        }

        using var db = AppDatabase.CreateContext();
        var line = db.OrderItems.Include(i => i.Order).Include(i => i.OrderItemModifiers)
            .SingleOrDefault(i => i.OrderItemID == orderItemId);
        if (line == null)
        {
            error = "Позиция не найдена: возможно, её уже удалили.";
            return false;
        }
        if (line.Order.Status != OrderStatuses.Open)
        {
            error = "Заказ уже нельзя изменять.";
            return false;
        }

        var modifiers = LoadModifiers(db, line.MenuItemID, modifierIds, out error);
        if (modifiers == null) return false;

        // у уже выбранных модификаторов надбавка остаётся прежней, у новых берётся текущая
        var oldExtras = line.OrderItemModifiers.ToDictionary(m => m.ModifierID, m => m.PriceExtra);
        db.RemoveRange(line.OrderItemModifiers.ToList());
        line.Quantity = quantity;
        foreach (var m in modifiers)
        {
            decimal extra = oldExtras.TryGetValue(m.ModifierID, out var old) ? old : m.PriceExtra;
            line.OrderItemModifiers.Add(new OrderItemModifiers { ModifierID = m.ModifierID, PriceExtra = extra });
        }
        db.SaveChanges();
        RecalculateTotal(db, line.Order);
        return true;
    }

    public bool TryDeleteItem(int orderItemId, out string error)
    {
        error = string.Empty;
        using var db = AppDatabase.CreateContext();
        var line = db.OrderItems.Include(i => i.Order).SingleOrDefault(i => i.OrderItemID == orderItemId);
        if (line == null) return true;
        if (line.Order.Status != OrderStatuses.Open)
        {
            error = "Заказ уже нельзя изменять.";
            return false;
        }

        var order = line.Order;
        db.OrderItems.Remove(line);
        db.SaveChanges();
        RecalculateTotal(db, order);
        return true;
    }

    // скидка на конкретный заказ, 0-100 %
    public bool TrySetDiscount(int orderId, string text, out string error)
    {
        error = string.Empty;
        if (!decimal.TryParse(text.Trim().Replace(',', '.'),
                System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out decimal percent))
        {
            error = "Введите число, например 10 или 7,5.";
            return false;
        }
        if (percent < 0 || percent > 100)
        {
            error = "Скидка должна быть от 0 до 100 процентов.";
            return false;
        }

        using var db = AppDatabase.CreateContext();
        var order = db.Orders.SingleOrDefault(o => o.OrderID == orderId);
        if (order == null)
        {
            error = "Заказ не найден.";
            return false;
        }
        if (order.Status != OrderStatuses.Open)
        {
            error = "Заказ уже нельзя изменять.";
            return false;
        }

        order.DiscountPercent = percent;
        db.SaveChanges();
        RecalculateTotal(db, order);
        return true;
    }

    // допустимые переходы: Открыт -> Готов, Открыт/Готов -> Отменён
    public bool TrySetStatus(int orderId, string newStatus, out string error)
    {
        error = string.Empty;
        using var db = AppDatabase.CreateContext();
        var order = db.Orders.SingleOrDefault(o => o.OrderID == orderId);
        if (order == null)
        {
            error = "Заказ не найден.";
            return false;
        }

        bool allowed =
            (newStatus == OrderStatuses.Ready && order.Status == OrderStatuses.Open) ||
            (newStatus == OrderStatuses.Cancelled &&
             (order.Status == OrderStatuses.Open || order.Status == OrderStatuses.Ready));
        if (!allowed)
        {
            error = $"Нельзя перевести заказ из статуса «{order.Status}» в «{newStatus}».";
            return false;
        }

        if (newStatus == OrderStatuses.Ready &&
            !db.OrderItems.Any(i => i.OrderID == orderId))
        {
            error = "В заказе нет позиций.";
            return false;
        }

        order.Status = newStatus;
        db.SaveChanges();
        return true;
    }

    // не больше одного модификатора из каждой группы; модификатор должен принадлежать позиции меню
    private static List<Modifiers>? LoadModifiers(CafeBarDbContext db, int menuItemId,
        IList<int> modifierIds, out string error)
    {
        error = string.Empty;
        var ids = modifierIds.Distinct().ToList();
        var list = db.Modifiers.Where(m => m.MenuItemID == menuItemId).ToList()
            .Where(m => ids.Contains(m.ModifierID)).ToList();
        if (list.Count != ids.Count)
        {
            error = "Выбран модификатор, которого нет у этой позиции меню.";
            return null;
        }

        var duplicate = list.GroupBy(m => m.GroupName).FirstOrDefault(g => g.Count() > 1);
        if (duplicate != null)
        {
            error = $"Из группы «{duplicate.Key}» можно выбрать только одно значение.";
            return null;
        }
        return list;
    }

    // сумма = позиции с модификаторами минус скидка; считаем в коде, SQLite не суммирует decimal
    private static void RecalculateTotal(CafeBarDbContext db, Orders order)
    {
        var lines = db.OrderItems.AsNoTracking().Include(i => i.OrderItemModifiers)
            .Where(i => i.OrderID == order.OrderID).ToList();
        decimal subtotal = lines.Sum(l => l.Quantity * (l.UnitPrice + l.OrderItemModifiers.Sum(m => m.PriceExtra)));
        order.TotalAmount = Math.Round(subtotal * (1 - order.DiscountPercent / 100m), 2);
        db.SaveChanges();
    }
}