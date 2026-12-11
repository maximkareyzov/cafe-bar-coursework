using System.IO;
using CafeBar.Modules.Analytics.Logic;
using CafeBar.Modules.Inventory.Logic;
using CafeBar.Modules.MenuManagement.Logic;
using CafeBar.Modules.OrderManagement.Logic;
using CafeBar.Modules.StaffManagement.Logic;
using CafeBar.Modules.TechCards.Logic;
using Xunit;

namespace CafeBar.Tests;

[Collection("Database")]
public class OrdersAndReportsTests
{
    [Fact]
    public void OrderLifecycle_Discount_Payment_StockDeduction_And_Reports()
    {
        using var scope = new TestDatabaseScope();
        var employees = new EmployeeService();
        employees.TryCreate("Официант", "waiter", EmployeeRoles.WaiterBartender, 5, "123", out _);
        int empId = employees.GetAll().Single().EmployeeID;

        var menu = new MenuService();
        menu.TrySaveCategory(null, "Напитки", out _);
        int catId = menu.GetCategories().Single().CategoryID;
        menu.TrySaveMenuItem(null, catId, "Латте", 250m, "мл", "", true, out _);
        int latteId = menu.GetMenuItems().Single().MenuItemID;
        menu.TrySaveModifier(null, latteId, "Сироп", "Ваниль", 50m, out _);
        int modId = menu.GetModifiers().Single().ModifierID;

        var ingredients = new IngredientService();
        ingredients.TrySave(null, "Молоко", "мл", 500, 100, out _);
        int milkId = ingredients.GetRows("", false).Single().IngredientID;
        new TechCardService().TrySaveLine(null, latteId, milkId, 200, out _);

        var orders = new OrderService();
        Assert.True(orders.TryCreate(empId, OrderTypes.Table, "3", out int orderId, out _));
        // 2 порции: (250 + 50) * 2 = 600
        Assert.True(orders.TryAddItem(orderId, latteId, 2, new[] { modId }, out _));
        Assert.True(orders.TrySetDiscount(orderId, "10", empId, out _));

        var orderRow = orders.GetOrders(empId, seeAll: true).Single();
        Assert.Equal(540m, orderRow.TotalAmount);

        // оплата списывает 400 мл молока (остаётся 100 мл)
        Assert.True(orders.TryPay(orderId, PaymentTypes.Card, empId, out string warning, out string error));
        Assert.Equal(string.Empty, warning);
        Assert.Equal(string.Empty, error);
        Assert.Equal(100m, ingredients.GetRows("Молоко", false).Single().Stock);

        // второй заказ на 1 порцию (200 мл) не пройдёт оплату — остаток не должен измениться
        Assert.True(orders.TryCreate(empId, OrderTypes.Bar, "", out int order2Id, out _));
        Assert.True(orders.TryAddItem(order2Id, latteId, 1, Array.Empty<int>(), out _));
        Assert.False(orders.TryPay(order2Id, PaymentTypes.Cash, empId, out _, out string payError));
        Assert.Contains("Не хватает ингредиентов", payError);
        Assert.Equal(100m, ingredients.GetRows("Молоко", false).Single().Stock);

        // чек содержит позицию, скидку и итог
        string receipt = orders.BuildReceipt(orderId);
        Assert.Contains("Латте", receipt);
        Assert.Contains("540", receipt);

        // проверяем все 6 отчётов и экспорт CSV
        var reports = new ReportService();
        foreach (string reportName in ReportService.Names)
        {
            var res = reports.Build(reportName, DateTime.Today.AddDays(-1), DateTime.Today);
            Assert.NotNull(res.Table);
            Assert.False(string.IsNullOrWhiteSpace(res.Summary));
        }

        var salesReport = reports.Build(ReportService.Sales, DateTime.Today, DateTime.Today);
        string csvPath = Path.Combine(scope.TempDirectory, "sales.csv");
        CsvExporter.Write(csvPath, salesReport.Table);
        string csvText = File.ReadAllText(csvPath);
        Assert.Contains("Дата;Заказов;Выручка", csvText);
        Assert.Contains("540,00", csvText);
    }
}
