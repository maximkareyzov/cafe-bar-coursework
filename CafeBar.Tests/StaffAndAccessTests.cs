using CafeBar.Modules.StaffManagement.Logic;
using Xunit;

namespace CafeBar.Tests;

[Collection("Database")]
public class StaffAndAccessTests
{
    [Fact]
    public void PasswordHasher_HashesAndVerifiesCorrectly()
    {
        string hash = PasswordHasher.Hash("Secret123!");

        Assert.StartsWith("PBKDF2-SHA256$600000$", hash);
        Assert.DoesNotContain("Secret123!", hash);
        Assert.True(PasswordHasher.Verify("Secret123!", hash));
        Assert.False(PasswordHasher.Verify("wrong", hash));
        Assert.False(PasswordHasher.Verify("Secret123!", "broken-format"));
    }

    [Fact]
    public void EmployeeService_CreatesSignsInAndRejectsDuplicateLogin()
    {
        using var scope = new TestDatabaseScope();
        var employees = new EmployeeService();

        Assert.False(employees.HasEmployees());

        Assert.True(employees.TryCreate("Иванов Иван", "Admin", EmployeeRoles.Administrator, 0, "pass123", out _));
        Assert.True(employees.HasEmployees());

        // логин сравнивается без учёта регистра
        Assert.False(employees.TryCreate("Петров Пётр", "admin", EmployeeRoles.WaiterBartender, 5, "1234", out string dupError));
        Assert.Contains("уже занят", dupError);

        var signed = employees.SignIn("ADMIN", "pass123");
        Assert.NotNull(signed);
        Assert.Equal("Иванов Иван", signed!.FullName);

        Assert.Null(employees.SignIn("admin", "badpass"));

        // единственного администратора удалить нельзя
        Assert.False(employees.TryDelete(signed.EmployeeID, null, out string delError));
        Assert.Contains("единственного администратора", delError);
    }

    [Fact]
    public void AccessPolicy_And_ShiftService_WorkByRole()
    {
        using var scope = new TestDatabaseScope();
        var employees = new EmployeeService();
        Assert.True(employees.TryCreate("Сидоров Алексей", "waiter1", EmployeeRoles.WaiterBartender, 5, "1234", out _));
        var waiter = employees.GetAll().Single();

        Assert.True(AccessPolicy.CanOpen(EmployeeRoles.Administrator, "Администрирование"));
        Assert.True(AccessPolicy.CanOpen(EmployeeRoles.Administrator, "Отчёты"));
        Assert.True(AccessPolicy.CanOpen(EmployeeRoles.WaiterBartender, "Заказы"));
        Assert.False(AccessPolicy.CanOpen(EmployeeRoles.WaiterBartender, "Склад"));
        Assert.True(AccessPolicy.CanOpen(EmployeeRoles.Storekeeper, "Склад"));
        Assert.False(AccessPolicy.CanOpen(EmployeeRoles.Storekeeper, "Заказы"));

        var shifts = new ShiftService();
        Assert.Null(shifts.GetOpenShift(waiter.EmployeeID));
        Assert.True(shifts.TryStart(waiter.EmployeeID, out _));
        Assert.NotNull(shifts.GetOpenShift(waiter.EmployeeID));
        Assert.False(shifts.TryStart(waiter.EmployeeID, out _));
        Assert.True(shifts.TryEnd(waiter.EmployeeID, out _));
        Assert.Null(shifts.GetOpenShift(waiter.EmployeeID));
    }
}
