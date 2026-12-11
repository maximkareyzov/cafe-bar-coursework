using CafeBar.Data;
using CafeBar.Modules.OrderManagement.Data;
using Microsoft.EntityFrameworkCore;
using CafeBar.Modules.MenuManagement.Data;
using System.Globalization;
using System.Text;
using CafeBar.Modules.Administration.Data;
using CafeBar.Modules.Inventory.Logic;
using CafeBar.Modules.Administration.Logic;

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

public static class OrderStatuses
{
    public const string Open = "Открыт";
    public const string Ready = "Готов";
    public const string Paid = "Оплачен";
    public const string Cancelled = "Отменён";
}

public static class PaymentTypes
{
    public const string Cash = "Наличные";
    public const string Card = "Карта";

    public static readonly string[] All = { Cash, Card };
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
    // оплата: проверка остатков, списание по техкартам, смена статуса и запись в журнал - одной транзакцией
    // warning - позиции без техкарты: по ним ничего не списывается
    public bool TryPay(int orderId, string paymentType, int employeeId, out string warning, out string error)
    {
        string localWarning = string.Empty;
        string localError = string.Empty;

        if (!PaymentTypes.All.Contains(paymentType))
        {
            warning = string.Empty;
            error = "Выберите способ оплаты.";
            return false;
        }

        bool ok = AppDatabase.RunWithRetry(() =>
        {
            localWarning = string.Empty;
            localError = string.Empty;

            using var db = AppDatabase.CreateContext();
            using var transaction = db.Database.BeginTransaction();

            var order = db.Orders.Include(o => o.OrderItems).ThenInclude(i => i.MenuItem)
                .SingleOrDefault(o => o.OrderID == orderId);
            if (order == null)
            {
                localError = "Заказ не найден.";
                return false;
            }
            if (order.Status != OrderStatuses.Open && order.Status != OrderStatuses.Ready)
            {
                localError = $"Заказ в статусе «{order.Status}» оплатить нельзя.";
                return false;
            }
            if (order.OrderItems.Count == 0)
            {
                localError = "В заказе нет позиций.";
                return false;
            }

            // составы всех позиций заказа одним запросом
            var menuIds = order.OrderItems.Select(i => i.MenuItemID).Distinct().ToList();
            var recipes = db.RecipItems.Include(r => r.Ingredient)
                .Where(r => menuIds.Contains(r.MenuItemID)).ToList();

            // сколько каждого ингредиента нужно на весь заказ
            var need = new Dictionary<int, decimal>();
            var ingredients = new Dictionary<int, Inventory.Data.Ingredients>();
            foreach (var line in order.OrderItems)
            {
                foreach (var r in recipes.Where(r => r.MenuItemID == line.MenuItemID))
                {
                    need[r.IngredientID] = need.GetValueOrDefault(r.IngredientID) + line.Quantity * r.Amount;
                    ingredients[r.IngredientID] = r.Ingredient;
                }
            }

            // сначала проверяем все остатки, и только потом что-то меняем
            var shortages = new List<string>();
            foreach (var (id, amount) in need)
            {
                var ingredient = ingredients[id];
                decimal stock = IngredientService.ParseStock(ingredient.CurrentStock);
                if (stock < amount)
                {
                    shortages.Add($"{ingredient.Name}: нужно {amount:0.###} {ingredient.Unit}, на складе {stock:0.###}");
                }
            }
            if (shortages.Count > 0)
            {
                localError = "Не хватает ингредиентов:\n" + string.Join("\n", shortages);
                return false;
            }

            foreach (var (id, amount) in need)
            {
                var ingredient = ingredients[id];
                decimal stock = IngredientService.ParseStock(ingredient.CurrentStock);
                ingredient.CurrentStock = (stock - amount).ToString(CultureInfo.InvariantCulture);
            }

            var withoutCard = order.OrderItems
                .Where(i => !recipes.Any(r => r.MenuItemID == i.MenuItemID))
                .Select(i => i.MenuItem.Name).Distinct().ToList();
            if (withoutCard.Count > 0)
            {
                localWarning = "Нет техкарты, остатки не списаны: " + string.Join(", ", withoutCard);
            }

            order.Status = OrderStatuses.Paid;
            order.PaymentType = paymentType;
            order.PaidAt = DateTime.Now;

            db.AuditLogs.Add(new AuditLogs
            {
                EmployeeID = employeeId,
                Action = "Оплата заказа",
                Details = $"Заказ № {orderId}, {paymentType}, сумма {order.TotalAmount:0.00}",
                Timestamp = DateTime.Now
            });

            db.SaveChanges();
            transaction.Commit();
            return true;
        });

        warning = localWarning;
        error = localError;
        return ok;
    }

    // чек по уже сохранённым данным: цены, надбавки и скидка берутся из заказа, а не из меню
    public string BuildReceipt(int orderId)
    {
        using var db = AppDatabase.CreateContext();
        var order = db.Orders.AsNoTracking()
            .Include(o => o.Employee)
            .Include(o => o.OrderItems).ThenInclude(i => i.MenuItem)
            .Include(o => o.OrderItems).ThenInclude(i => i.OrderItemModifiers).ThenInclude(m => m.Modifier)
            .SingleOrDefault(o => o.OrderID == orderId);
        if (order == null) return "Заказ не найден.";

        const int width = 40;
        string line = new('-', width);
        var sb = new StringBuilder();
        sb.AppendLine("КАФЕ-БАР".PadLeft((width + 8) / 2));
        sb.AppendLine($"Чек к заказу № {order.OrderID}");
        sb.AppendLine($"Дата: {(order.PaidAt ?? order.CreatedAt):dd.MM.yyyy HH:mm}");
        sb.AppendLine($"Место: {OrderTypes.ToDisplay(order.TableNumber)}");
        sb.AppendLine($"Сотрудник: {order.Employee.FullName}");
        sb.AppendLine(line);

        decimal subtotal = 0;
        foreach (var item in order.OrderItems.OrderBy(i => i.OrderItemID))
        {
            decimal extra = item.OrderItemModifiers.Sum(m => m.PriceExtra);
            decimal portion = item.UnitPrice + extra;
            decimal sum = item.Quantity * portion;
            subtotal += sum;

            sb.AppendLine(item.MenuItem.Name);
            if (item.OrderItemModifiers.Count > 0)
            {
                sb.AppendLine("  + " + string.Join(", ", item.OrderItemModifiers.Select(m => m.Modifier.Name)));
            }
            string left = $"  {item.Quantity} x {portion:0.00}";
            sb.AppendLine(left + sum.ToString("0.00").PadLeft(width - left.Length));
        }

        sb.AppendLine(line);
        sb.AppendLine(Row("Сумма", subtotal, width));
        if (order.DiscountPercent > 0)
        {
            sb.AppendLine(Row($"Скидка {order.DiscountPercent:0.##}%", order.TotalAmount - subtotal, width));
        }
        sb.AppendLine(Row("ИТОГО", order.TotalAmount, width));
        sb.AppendLine(line);
        sb.AppendLine($"Оплата: {order.PaymentType ?? "не оплачен"}");
        sb.AppendLine("Спасибо за визит!");
        return sb.ToString();
    }

    private static string Row(string title, decimal value, int width)
    {
        string number = value.ToString("0.00");
        return title + number.PadLeft(width - title.Length);
    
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
    public bool TrySetDiscount(int orderId, string text, int employeeId, out string error)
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
        AuditService.Add(db, employeeId, "Скидка на заказ",
    $"Заказ № {orderId}: {order.DiscountPercent:0.##}% → {percent:0.##}%");
        order.DiscountPercent = percent;
        db.SaveChanges();
        RecalculateTotal(db, order);
        return true;
    }

    // допустимые переходы: Открыт -> Готов, Открыт/Готов -> Отменён
    public bool TrySetStatus(int orderId, string newStatus, int employeeId, out string error)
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
        if (newStatus == OrderStatuses.Cancelled)
        {
            AuditService.Add(db, employeeId, "Отмена заказа",
                $"Заказ № {orderId}, был «{order.Status}», сумма {order.TotalAmount:0.00}");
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