using CafeBar.Data;
using CafeBar.Modules.TechCards.Data;
using Microsoft.EntityFrameworkCore;

namespace CafeBar.Modules.TechCards.Logic;

// позиция меню в списке техкарт
public class TechCardRow
{
    public int MenuItemID { get; init; }
    public string Name { get; init; } = string.Empty;
    public string CategoryName { get; init; } = string.Empty;
    public decimal Price { get; init; }
    public bool HasCard { get; init; }
    public decimal Cost { get; init; }

    public string CardText => HasCard ? "Есть" : "Нет";
}

// строка состава
public class RecipeLineRow
{
    public int RecipItemID { get; init; }
    public int IngredientID { get; init; }
    public string IngredientName { get; init; } = string.Empty;
    public string Unit { get; init; } = string.Empty;
    public decimal Amount { get; init; }
    public decimal AvgPrice { get; init; }

    public decimal Cost => Amount * AvgPrice;
}

public class TechCardService
{
    public List<TechCardRow> GetMenuRows()
    {
        using var db = AppDatabase.CreateContext();
        var items = db.MenuItems.AsNoTracking().Include(m => m.Category).ToList();
        var recipes = db.RecipItems.AsNoTracking().Include(r => r.Ingredient).ToList();

        // суммы считаем в коде, SQLite не умеет суммировать decimal
        return items.Select(m =>
        {
            var lines = recipes.Where(r => r.MenuItemID == m.MenuItemID).ToList();
            return new TechCardRow
            {
                MenuItemID = m.MenuItemID,
                Name = m.Name,
                CategoryName = m.Category.Name,
                Price = m.Price,
                HasCard = lines.Count > 0,
                Cost = lines.Sum(r => r.Amount * r.Ingredient.AvgPurchasePrice)
            };
        })
            .OrderBy(r => r.CategoryName, StringComparer.CurrentCulture)
            .ThenBy(r => r.Name, StringComparer.CurrentCulture)
            .ToList();
    }

    public List<RecipeLineRow> GetLines(int menuItemId)
    {
        using var db = AppDatabase.CreateContext();
        return db.RecipItems.AsNoTracking().Include(r => r.Ingredient)
            .Where(r => r.MenuItemID == menuItemId)
            .ToList()
            .Select(r => new RecipeLineRow
            {
                RecipItemID = r.RecipItemID,
                IngredientID = r.IngredientID,
                IngredientName = r.Ingredient.Name,
                Unit = r.Ingredient.Unit,
                Amount = r.Amount,
                AvgPrice = r.Ingredient.AvgPurchasePrice
            })
            .OrderBy(r => r.IngredientName, StringComparer.CurrentCulture)
            .ToList();
    }

    // id == null - новая строка состава
    public bool TrySaveLine(int? id, int menuItemId, int ingredientId, decimal amount, out string error)
    {
        error = string.Empty;
        if (amount <= 0)
        {
            error = "Количество должно быть больше нуля.";
            return false;
        }

        using var db = AppDatabase.CreateContext();
        if (!db.MenuItems.Any(m => m.MenuItemID == menuItemId))
        {
            error = "Позиция меню не найдена.";
            return false;
        }

        if (!db.Ingredients.Any(i => i.IngredientID == ingredientId))
        {
            error = "Ингредиент не найден.";
            return false;
        }

        // один ингредиент в техкарте только один раз
        bool taken = db.RecipItems.AsNoTracking().ToList()
            .Any(r => r.RecipItemID != id && r.MenuItemID == menuItemId && r.IngredientID == ingredientId);
        if (taken)
        {
            error = "Этот ингредиент уже есть в техкарте. Измените его количество.";
            return false;
        }

        if (id == null)
        {
            db.RecipItems.Add(new RecipItems
            {
                MenuItemID = menuItemId,
                IngredientID = ingredientId,
                Amount = amount
            });
        }
        else
        {
            var line = db.RecipItems.SingleOrDefault(r => r.RecipItemID == id);
            if (line == null)
            {
                error = "Строка не найдена: возможно, её уже удалили.";
                return false;
            }
            line.IngredientID = ingredientId;
            line.Amount = amount;
        }

        db.SaveChanges();
        return true;
    }

    public void DeleteLine(int id)
    {
        using var db = AppDatabase.CreateContext();
        var line = db.RecipItems.SingleOrDefault(r => r.RecipItemID == id);
        if (line == null) return;
        db.RecipItems.Remove(line);
        db.SaveChanges();
    }
}