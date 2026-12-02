using CafeBar.Data;
using CafeBar.Modules.OrderManagement.Data;
using Microsoft.EntityFrameworkCore;

namespace CafeBar.Modules.OrderManagement.Logic;

// способы подачи; хранятся в Orders.TableNumber (отдельного поля на диаграммах нет)
public static class OrderTypes
{
    public const string Table = "Стол";
    public const string Bar = "Стойка";
    public const string Takeaway = "Навынос";

    public static readonly string[] All = { Table, Bar, Takeaway };

    // строка для БД: номер стола или название способа
    public static string ToStored(string type, string tableNumber) =>
        type == Table ? tableNumber.Trim() : type;

    public static string ToDisplay(string? stored) =>
        string.IsNullOrEmpty(stored) ? "—"
        : stored is Bar or Takeaway ? stored
        : $"Стол {stored}";
}

public static class OrderStatuses
{
    public const string Open = "Открыт";
}

public class OrderRow
{
    public int OrderID { get; init; }
    public string Place { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string EmployeeName { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; }
    public decimal TotalAmount { get; init; }
}

public class OrderLineRow
{
    public int OrderItemID { get; init; }
    public int MenuItemID { get; init; }
    public string Name { get; init; } = string.Empty;
    public int Quantity { get; init; }
    public decimal UnitPrice { get; init; }

    public decimal Sum => Quantity * UnitPrice;
}

public class OrderMenuRow
{
    public int MenuItemID { get; init; }
    public string Name { get; init; } = string.Empty;
    public decimal Price { get; init; }

    public string Display => $"{Name} — {Price:0.00}";
}

public class OrderService
{
    // администратор видит все заказы, остальные только свои
    public List<OrderRow> GetOrders(int employeeId, bool seeAll)
    {
        using var db = AppDatabase.CreateContext();
        var query = db.Orders.AsNoTracking().Include(o => o.Employee).AsQueryable();
        if (!seeAll) query = query.Where(o => o.EmployeeID == employeeId);

        // сортируем после загрузки: SQLite не умеет сортировать decimal/datetime надёжно
        return query.ToList()
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new OrderRow
            {
                OrderID = o.OrderID,
                Place = OrderTypes.ToDisplay(o.TableNumber),
                Status = o.Status,
                EmployeeName = o.Employee.FullName,
                CreatedAt = o.CreatedAt,
                TotalAmount = o.TotalAmount
            })
            .ToList();
    }

    public List<OrderLineRow> GetLines(int orderId)
    {
        using var db = AppDatabase.CreateContext();
        return db.OrderItems.AsNoTracking().Include(i => i.MenuItem)
            .Where(i => i.OrderID == orderId)
            .ToList()
            .Select(i => new OrderLineRow
            {
                OrderItemID = i.OrderItemID,
                MenuItemID = i.MenuItemID,
                Name = i.MenuItem.Name,
                Quantity = i.Quantity,
                UnitPrice = i.UnitPrice
            })
            .OrderBy(l => l.OrderItemID)
            .ToList();
    }

    // в заказ можно добавить только доступные позиции меню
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

    // цена берётся из меню в момент добавления и дальше не меняется
    public bool TryAddItem(int orderId, int menuItemId, int quantity, out string error)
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

        db.OrderItems.Add(new OrderItems
        {
            OrderID = orderId,
            MenuItemID = menuItemId,
            Quantity = quantity,
            UnitPrice = menu.Price
        });
        db.SaveChanges();
        RecalculateTotal(db, order);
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

    // сумму считаем в коде, SQLite не умеет суммировать decimal
    private static void RecalculateTotal(CafeBarDbContext db, Orders order)
    {
        var lines = db.OrderItems.AsNoTracking().Where(i => i.OrderID == order.OrderID).ToList();
        order.TotalAmount = lines.Sum(l => l.Quantity * l.UnitPrice);
        db.SaveChanges();
    }
}