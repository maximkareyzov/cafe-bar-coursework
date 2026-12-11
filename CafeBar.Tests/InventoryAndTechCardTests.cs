using CafeBar.Modules.Administration.Logic;
using CafeBar.Modules.Inventory.Logic;
using CafeBar.Modules.MenuManagement.Logic;
using CafeBar.Modules.StaffManagement.Logic;
using CafeBar.Modules.TechCards.Logic;
using Xunit;

namespace CafeBar.Tests;

[Collection("Database")]
public class InventoryAndTechCardTests
{
    [Fact]
    public void Supply_RecalculatesWeightedAveragePrice_AndUpdatesStock()
    {
        using var scope = new TestDatabaseScope();
        var employees = new EmployeeService();
        employees.TryCreate("Кладовщик", "store", EmployeeRoles.Storekeeper, 0, "123", out _);
        int empId = employees.GetAll().Single().EmployeeID;

        var ingredients = new IngredientService();
        Assert.True(ingredients.TrySave(null, "Кофе зерновой", "г", 0, 500, out _));
        int coffeeId = ingredients.GetRows("", false).Single().IngredientID;

        var suppliers = new SupplierService();
        Assert.True(suppliers.TrySave(null, "ООО КофеОпт", "7701234567", "+79990001122", out _));
        int supplierId = suppliers.GetAll().Single().SupplierID;

        var supplies = new SupplyService();
        // первая поставка: 1000 г по 2 руб/г
        Assert.True(supplies.TryPost(supplierId, DateTime.Today, new[]
        {
            new SupplyLine
            {
                IngredientID = coffeeId,
                IngredientName = "Кофе зерновой",
                Unit = "г",
                Quantity = 1000,
                UnitPrice = 2m,
                ExpirationDate = DateTime.Today.AddMonths(6)
            }
        }, empId, out _));

        // вторая поставка: 1000 г по 4 руб/г -> средняя должна стать 3 руб/г
        Assert.True(supplies.TryPost(supplierId, DateTime.Today, new[]
        {
            new SupplyLine
            {
                IngredientID = coffeeId,
                IngredientName = "Кофе зерновой",
                Unit = "г",
                Quantity = 1000,
                UnitPrice = 4m,
                ExpirationDate = DateTime.Today.AddMonths(6)
            }
        }, empId, out _));

        var row = ingredients.GetRows("кофе", false).Single();
        Assert.Equal(2000m, row.Stock);
        Assert.Equal(3m, row.AvgPrice);
        Assert.False(row.IsLow);
    }

    [Fact]
    public void TechCard_WriteOff_And_Stocktake_WorkAndWriteAudit()
    {
        using var scope = new TestDatabaseScope();
        var employees = new EmployeeService();
        employees.TryCreate("Админ", "admin", EmployeeRoles.Administrator, 0, "123", out _);
        int empId = employees.GetAll().Single().EmployeeID;

        var menu = new MenuService();
        Assert.True(menu.TrySaveCategory(null, "Кофе", out _));
        int catId = menu.GetCategories().Single().CategoryID;
        Assert.True(menu.TrySaveMenuItem(null, catId, "Капучино", 220m, "мл", "", true, out _));
        int itemId = menu.GetMenuItems().Single().MenuItemID;

        var ingredients = new IngredientService();
        Assert.True(ingredients.TrySave(null, "Кофе", "г", 100, 50, out _));
        Assert.True(ingredients.TrySave(null, "Молоко", "мл", 1000, 300, out _));
        var ingRows = ingredients.GetRows("", false);
        int coffeeId = ingRows.Single(r => r.Name == "Кофе").IngredientID;
        int milkId = ingRows.Single(r => r.Name == "Молоко").IngredientID;

        // задаём закупочные цены через поступление
        var suppliers = new SupplierService();
        suppliers.TrySave(null, "Поставщик", "7701234567", "", out _);
        int supId = suppliers.GetAll().Single().SupplierID;
        new SupplyService().TryPost(supId, DateTime.Today, new[]
        {
            new SupplyLine { IngredientID = coffeeId, IngredientName = "Кофе", Unit = "г", Quantity = 100, UnitPrice = 2m, ExpirationDate = DateTime.Today.AddDays(30) },
            new SupplyLine { IngredientID = milkId, IngredientName = "Молоко", Unit = "мл", Quantity = 1000, UnitPrice = 0.1m, ExpirationDate = DateTime.Today.AddDays(10) }
        }, empId, out _);

        var tech = new TechCardService();
        Assert.True(tech.TrySaveLine(null, itemId, coffeeId, 18, out _));
        Assert.True(tech.TrySaveLine(null, itemId, milkId, 180, out _));

        var card = tech.GetMenuRows().Single(r => r.MenuItemID == itemId);
        Assert.True(card.HasCard);
        // себестоимость: 18 * 1 (средняя: (100*0 + 100*2)/200 = 1) + 180 * 0.05 = 18 + 9 = 27
        Assert.Equal(27m, card.Cost);

        // ручное списание и проверка отказа при нехватке
        var stock = new StockService();
        Assert.False(stock.TryWriteOff(coffeeId, 999, "Порча", empId, out _));
        Assert.True(stock.TryWriteOff(coffeeId, 20, "Порча", empId, out _));
        Assert.Equal(180m, ingredients.GetRows("Кофе", false).Single().Stock);

        // инвентаризация фиксирует расхождение и обновляет остаток
        var stocktakeRows = stock.GetStocktakeRows();
        var coffeeTake = stocktakeRows.Single(r => r.IngredientID == coffeeId);
        coffeeTake.Actual = 175m;
        Assert.True(stock.TryApplyStocktake(new[] { coffeeTake }, empId, out string summary, out _));
        Assert.Contains("расхождений: 1", summary);
        Assert.Equal(175m, ingredients.GetRows("Кофе", false).Single().Stock);

        var audit = new AuditService().GetRows("", null, null);
        Assert.Contains(audit, a => a.Action == "Ручное списание");
        Assert.Contains(audit, a => a.Action == "Инвентаризация: расхождение");
    }
}
