using System.Globalization;
using CafeBar.Data;
using CafeBar.Modules.Administration.Logic;
using CafeBar.Modules.Inventory.Data;
using CafeBar.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace CafeBar.Modules.Inventory.Logic;

public static class WriteOffReasons
{
    public static readonly string[] All =
    {
        "Порча", "Истёк срок годности", "Бой или потеря", "Дегустация", "Прочее"
    };
}

public class WriteOffRow
{
    public DateTime CreatedAt { get; init; }
    public string IngredientName { get; init; } = string.Empty;
    public string Unit { get; init; } = string.Empty;
    public decimal Quantity { get; init; }
    public string Reason { get; init; } = string.Empty;
    public string EmployeeName { get; init; } = string.Empty;
}

// строка инвентаризации: Actual == null - ингредиент не пересчитывали
public class StocktakeRow : ViewModelBase
{
    private decimal? _actual;

    public int IngredientID { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Unit { get; init; } = string.Empty;
    public decimal BookStock { get; init; }

    public decimal? Actual
    {
        get => _actual;
        set
        {
            if (Set(ref _actual, value)) OnPropertyChanged(nameof(DifferenceText));
        }
    }

    public string DifferenceText =>
        Actual == null ? string.Empty : (Actual.Value - BookStock).ToString("+0.###;-0.###;0");
}

public class StockService
{
    // число из поля ввода: принимаем и запятую, и точку
    public static bool TryParseNumber(string text, out decimal value) =>
        decimal.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out value);

    public List<WriteOffRow> GetWriteOffs()
    {
        using var db = AppDatabase.CreateContext();
        return db.InventoryWriteOffs.AsNoTracking()
            .Include(w => w.Ingredient).Include(w => w.Employee)
            .ToList()
            .OrderByDescending(w => w.CreatedAt).ThenByDescending(w => w.WriteOffID)
            .Select(w => new WriteOffRow
            {
                CreatedAt = w.CreatedAt,
                IngredientName = w.Ingredient.Name,
                Unit = w.Ingredient.Unit,
                Quantity = w.Quantity,
                Reason = w.Reason,
                EmployeeName = w.Employee.FullName
            })
            .ToList();
    }

    public List<StocktakeRow> GetStocktakeRows()
    {
        using var db = AppDatabase.CreateContext();
        return db.Ingredients.AsNoTracking().ToList()
            .OrderBy(i => i.Name, StringComparer.CurrentCulture)
            .Select(i => new StocktakeRow
            {
                IngredientID = i.IngredientID,
                Name = i.Name,
                Unit = i.Unit,
                BookStock = IngredientService.ParseStock(i.CurrentStock)
            })
            .ToList();
    }

    // списание: остаток уменьшается, запись в списания и в журнал - одной транзакцией
    public bool TryWriteOff(int ingredientId, decimal quantity, string reason, int employeeId, out string error)
    {
        error = string.Empty;
        reason = reason.Trim();
        if (quantity <= 0) error = "Количество должно быть больше нуля.";
        else if (reason.Length == 0) error = "Укажите причину списания.";
        if (error.Length > 0) return false;

        string localError = string.Empty;
        bool ok = AppDatabase.RunWithRetry(() =>
        {
            localError = string.Empty;
            using var db = AppDatabase.CreateContext();
            using var transaction = db.Database.BeginTransaction();

            var ingredient = db.Ingredients.SingleOrDefault(i => i.IngredientID == ingredientId);
            if (ingredient == null)
            {
                localError = "Ингредиент не найден.";
                return false;
            }

            decimal stock = IngredientService.ParseStock(ingredient.CurrentStock);
            if (quantity > stock)
            {
                localError = $"На складе только {stock:0.###} {ingredient.Unit}.";
                return false;
            }

            ingredient.CurrentStock = (stock - quantity).ToString(CultureInfo.InvariantCulture);
            db.InventoryWriteOffs.Add(new InventoryWriteOffs
            {
                EmployeeID = employeeId,
                IngredientID = ingredientId,
                Quantity = quantity,
                Reason = reason,
                CreatedAt = DateTime.Now
            });
            AuditService.Add(db, employeeId, "Ручное списание",
                $"{ingredient.Name}: {quantity:0.###} {ingredient.Unit}, причина: {reason}");

            db.SaveChanges();
            transaction.Commit();
            return true;
        });

        error = localError;
        return ok;
    }

    // инвентаризация: остаток становится фактическим, каждое расхождение попадает в журнал
    public bool TryApplyStocktake(IReadOnlyList<StocktakeRow> counted, int employeeId,
        out string summary, out string error)
    {
        summary = string.Empty;
        error = string.Empty;
        if (counted.Count == 0)
        {
            error = "Введите фактический остаток хотя бы у одного ингредиента.";
            return false;
        }
        if (counted.Any(c => c.Actual < 0))
        {
            error = "Остаток не может быть отрицательным.";
            return false;
        }

        using var db = AppDatabase.CreateContext();
        using var transaction = db.Database.BeginTransaction();

        var ids = counted.Select(c => c.IngredientID).ToList();
        var ingredients = db.Ingredients.Where(i => ids.Contains(i.IngredientID)).ToList()
            .ToDictionary(i => i.IngredientID);

        int differences = 0;
        foreach (var row in counted)
        {
            if (!ingredients.TryGetValue(row.IngredientID, out var ingredient))
            {
                error = $"Ингредиент «{row.Name}» не найден.";
                return false;
            }

            // сравниваем с текущим учётным остатком в базе, а не с тем, что был на экране
            decimal book = IngredientService.ParseStock(ingredient.CurrentStock);
            decimal actual = row.Actual!.Value;
            decimal diff = actual - book;
            if (diff == 0) continue;

            differences++;
            ingredient.CurrentStock = actual.ToString(CultureInfo.InvariantCulture);
            AuditService.Add(db, employeeId, "Инвентаризация: расхождение",
                $"{ingredient.Name}: по учёту {book:0.###} {ingredient.Unit}, факт {actual:0.###}, " +
                $"разница {diff:+0.###;-0.###} {ingredient.Unit} ({diff * ingredient.AvgPurchasePrice:+0.00;-0.00} руб.)");
        }

        summary = $"Проверено позиций: {counted.Count}, расхождений: {differences}.";
        AuditService.Add(db, employeeId, "Инвентаризация проведена", summary);

        db.SaveChanges();
        transaction.Commit();
        return true;
    }
}