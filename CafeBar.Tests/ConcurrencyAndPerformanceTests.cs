using System.Diagnostics;
using CafeBar.Data;
using CafeBar.Modules.Administration.Data;
using CafeBar.Modules.Administration.Logic;
using CafeBar.Modules.Analytics.Logic;
using CafeBar.Modules.Inventory.Logic;
using CafeBar.Modules.MenuManagement.Logic;
using CafeBar.Modules.OrderManagement.Data;
using CafeBar.Modules.OrderManagement.Logic;
using CafeBar.Modules.StaffManagement.Logic;
using CafeBar.Modules.TechCards.Logic;
using Xunit;
using Xunit.Abstractions;

namespace CafeBar.Tests;

[Collection("Database")]
public class ConcurrencyAndPerformanceTests
{
    private readonly ITestOutputHelper _output;

    public ConcurrencyAndPerformanceTests(ITestOutputHelper output)
    {
        _output = output;
    }

    // проверка одновременной работы 5 пользователей (3 официанта, кладовщик, администратор)
    [Fact]
    public async Task FiveConcurrentUsers_OperateWithoutErrorsOrLostStock()
    {
        using var scope = new TestDatabaseScope();

        var empService = new EmployeeService();
        empService.TryCreate("Админ", "admin", EmployeeRoles.Administrator, 0, "123", out _);
        empService.TryCreate("Кладовщик", "store", EmployeeRoles.Storekeeper, 0, "123", out _);
        empService.TryCreate("Официант 1", "w1", EmployeeRoles.WaiterBartender, 5, "123", out _);
        empService.TryCreate("Официант 2", "w2", EmployeeRoles.WaiterBartender, 5, "123", out _);
        empService.TryCreate("Официант 3", "w3", EmployeeRoles.WaiterBartender, 5, "123", out _);
        var staff = empService.GetAll();
        int adminId = staff.Single(e => e.Login == "admin").EmployeeID;
        int storeId = staff.Single(e => e.Login == "store").EmployeeID;
        int[] waiterIds = staff.Where(e => e.Login.StartsWith("w")).Select(e => e.EmployeeID).ToArray();

        var menu = new MenuService();
        menu.TrySaveCategory(null, "Кофе", out _);
        int catId = menu.GetCategories().Single().CategoryID;
        menu.TrySaveMenuItem(null, catId, "Эспрессо", 150m, "мл", "", true, out _);
        int espressoId = menu.GetMenuItems().Single().MenuItemID;

        var ingService = new IngredientService();
        ingService.TrySave(null, "Кофе", "г", 1000m, 100m, out _);
        int coffeeId = ingService.GetRows("", false).Single().IngredientID;
        new TechCardService().TrySaveLine(null, espressoId, coffeeId, 10m, out _);

        const int ordersPerWaiter = 5;
        const int writeOffCount = 3;

        var sw = Stopwatch.StartNew();

        // запускаем 5 параллельных потоков, имитирующих 5 рабочих мест
        var tasks = new List<Task>();

        // 3 официанта создают, наполняют и оплачивают по 5 заказов (всего 15 заказов -> 150 г кофе)
        for (int i = 0; i < 3; i++)
        {
            int waiterId = waiterIds[i];
            int idx = i + 1;
            tasks.Add(Task.Run(() =>
            {
                var svc = new OrderService();
                for (int n = 0; n < ordersPerWaiter; n++)
                {
                    bool created = AppDatabase.RunWithRetry(() =>
                        svc.TryCreate(waiterId, OrderTypes.Table, $"{idx}-{n}", out int oid, out _) ? oid : 0) > 0;
                    Assert.True(created);

                    var myOrder = AppDatabase.RunWithRetry(() =>
                        svc.GetOrders(waiterId, false).First(o => o.Status == OrderStatuses.Open));

                    Assert.True(AppDatabase.RunWithRetry(() =>
                        svc.TryAddItem(myOrder.OrderID, espressoId, 1, Array.Empty<int>(), out _)));

                    Assert.True(svc.TryPay(myOrder.OrderID, PaymentTypes.Card, waiterId, out _, out string err), err);
                }
            }));
        }

        // 4-й пользователь: кладовщик смотрит остатки и делает 3 списания по 5 г (15 г)
        tasks.Add(Task.Run(() =>
        {
            var stock = new StockService();
            var ing = new IngredientService();
            for (int n = 0; n < writeOffCount; n++)
            {
                _ = ing.GetRows("", false);
                Assert.True(stock.TryWriteOff(coffeeId, 5m, "Дегустация", storeId, out string err), err);
            }
        }));

        // 5-й пользователь: администратор строит отчёты и читает журнал
        tasks.Add(Task.Run(() =>
        {
            var reports = new ReportService();
            var audit = new AuditService();
            for (int n = 0; n < 5; n++)
            {
                _ = reports.Build(ReportService.Sales, DateTime.Today, DateTime.Today);
                _ = reports.Build(ReportService.Stock, DateTime.Today, DateTime.Today);
                _ = audit.GetRows("", null, null);
            }
        }));

        await Task.WhenAll(tasks);
        sw.Stop();

        // проверяем итоговую согласованность остатков: 1000 - 15*10 - 3*5 = 835 г
        decimal remaining = ingService.GetRows("Кофе", false).Single().Stock;
        Assert.Equal(835m, remaining);

        var paidOrders = new OrderService().GetOrders(adminId, seeAll: true)
            .Count(o => o.Status == OrderStatuses.Paid);
        Assert.Equal(15, paidOrders);

        _output.WriteLine($"5 пользователей (15 оплат, 3 списания, 10 отчётов, 5 чтений журнала): {sw.ElapsedMilliseconds} мс");
    }

    // проверка требований производительности на объёме 500 заказов и 1000 записей журнала
    [Fact]
    public void Performance_KeyOperationsMeetResponseTimeLimits()
    {
        using var scope = new TestDatabaseScope();

        var empService = new EmployeeService();
        empService.TryCreate("Админ", "admin", EmployeeRoles.Administrator, 0, "123", out _);
        int adminId = empService.GetAll().Single().EmployeeID;

        var menu = new MenuService();
        menu.TrySaveCategory(null, "Основное", out _);
        int catId = menu.GetCategories().Single().CategoryID;
        for (int i = 1; i <= 30; i++)
        {
            menu.TrySaveMenuItem(null, catId, $"Блюдо {i}", 100m + i * 10, "шт", "", true, out _);
        }
        var menuIds = menu.GetMenuItems().Select(m => m.MenuItemID).ToList();

        var ingService = new IngredientService();
        for (int i = 1; i <= 50; i++)
        {
            ingService.TrySave(null, $"Ингредиент {i}", "г", 5000m, 500m, out _);
        }
        int firstIngId = ingService.GetRows("", false).First().IngredientID;
        new TechCardService().TrySaveLine(null, menuIds[0], firstIngId, 20m, out _);

        // заполняем 500 оплаченных заказов и 1000 записей аудита напрямую для замера скорости выборок
        using (var db = AppDatabase.CreateContext())
        {
            var baseDate = DateTime.Today.AddDays(-20);
            for (int i = 0; i < 500; i++)
            {
                var created = baseDate.AddHours(i % 480);
                var order = new Orders
                {
                    EmployeeID = adminId,
                    TableNumber = (i % 10 + 1).ToString(),
                    Status = OrderStatuses.Paid,
                    PaymentType = i % 2 == 0 ? PaymentTypes.Card : PaymentTypes.Cash,
                    DiscountPercent = 0,
                    TotalAmount = 220m,
                    CreatedAt = created,
                    PaidAt = created.AddMinutes(15)
                };
                order.OrderItems.Add(new OrderItems
                {
                    MenuItemID = menuIds[i % menuIds.Count],
                    Quantity = 2,
                    UnitPrice = 110m
                });
                db.Orders.Add(order);
            }

            for (int i = 0; i < 1000; i++)
            {
                db.AuditLogs.Add(new AuditLogs
                {
                    EmployeeID = adminId,
                    Action = "Оплата заказа",
                    Details = $"Тестовая запись № {i}",
                    Timestamp = DateTime.Now.AddMinutes(-i)
                });
            }
            db.SaveChanges();
        }

        // замеры ключевых операций
        var sw = Stopwatch.StartNew();
        var ordersList = new OrderService().GetOrders(adminId, seeAll: true);
        long ordersMs = sw.ElapsedMilliseconds;

        sw.Restart();
        var stockList = ingService.GetRows("Ингредиент", false);
        long stockMs = sw.ElapsedMilliseconds;

        sw.Restart();
        var reports = new ReportService();
        foreach (string name in ReportService.Names)
        {
            reports.Build(name, DateTime.Today.AddDays(-30), DateTime.Today);
        }
        long reportsMs = sw.ElapsedMilliseconds;

        sw.Restart();
        var auditRows = new AuditService().GetRows("Оплата", null, null);
        long auditMs = sw.ElapsedMilliseconds;

        sw.Restart();
        var orderSvc = new OrderService();
        Assert.True(orderSvc.TryCreate(adminId, OrderTypes.Table, "7", out int newOrderId, out _));
        Assert.True(orderSvc.TryAddItem(newOrderId, menuIds[0], 1, Array.Empty<int>(), out _));
        Assert.True(orderSvc.TryPay(newOrderId, PaymentTypes.Cash, adminId, out _, out _));
        long payCycleMs = sw.ElapsedMilliseconds;

        _output.WriteLine($"Список 500 заказов: {ordersMs} мс");
        _output.WriteLine($"Поиск по 50 ингредиентам: {stockMs} мс");
        _output.WriteLine($"Построение всех 6 отчётов (500 заказов): {reportsMs} мс");
        _output.WriteLine($"Журнал аудита (1000 записей): {auditMs} мс");
        _output.WriteLine($"Полный цикл заказа (создание + позиция + оплата): {payCycleMs} мс");

        Assert.Equal(500, ordersList.Count);
        Assert.Equal(50, stockList.Count);
        Assert.Equal(1000, auditRows.Count);

        // требования по времени отклика (с запасом для слабого ПК / CI)
        Assert.True(ordersMs < 2000, $"Список заказов загрузился за {ordersMs} мс");
        Assert.True(stockMs < 1000, $"Поиск по складу занял {stockMs} мс");
        Assert.True(reportsMs < 3000, $"Построение 6 отчётов заняло {reportsMs} мс");
        Assert.True(auditMs < 2000, $"Выборка журнала заняла {auditMs} мс");
        Assert.True(payCycleMs < 2000, $"Цикл оплаты занял {payCycleMs} мс");
    }
}
