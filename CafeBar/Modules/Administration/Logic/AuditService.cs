using CafeBar.Data;
using CafeBar.Modules.Administration.Data;
using Microsoft.EntityFrameworkCore;

namespace CafeBar.Modules.Administration.Logic;

public class AuditRow
{
    public DateTime Timestamp { get; init; }
    public string EmployeeName { get; init; } = string.Empty;
    public string Action { get; init; } = string.Empty;
    public string Details { get; init; } = string.Empty;
}

public class AuditService
{
    // запись в журнал в рамках уже открытого контекста: сохраняется вместе с остальными изменениями
    public static void Add(CafeBarDbContext db, int employeeId, string action, string details)
    {
        db.AuditLogs.Add(new AuditLogs
        {
            EmployeeID = employeeId,
            Action = action,
            Details = details,
            Timestamp = DateTime.Now
        });
    }

    // последние 1000 записей; поиск и сортировку делаем в коде (SQLite и кириллица)
    public List<AuditRow> GetRows(string search, DateTime? from, DateTime? to)
    {
        search = search.Trim();
        using var db = AppDatabase.CreateContext();
        return db.AuditLogs.AsNoTracking().Include(l => l.Employee).ToList()
            .Where(l => from == null || l.Timestamp.Date >= from.Value.Date)
            .Where(l => to == null || l.Timestamp.Date <= to.Value.Date)
            .Where(l => search.Length == 0
                || l.Action.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || l.Details.Contains(search, StringComparison.CurrentCultureIgnoreCase)
                || l.Employee.FullName.Contains(search, StringComparison.CurrentCultureIgnoreCase))
            .OrderByDescending(l => l.Timestamp).ThenByDescending(l => l.LogID)
            .Take(1000)
            .Select(l => new AuditRow
            {
                Timestamp = l.Timestamp,
                EmployeeName = l.Employee.FullName,
                Action = l.Action,
                Details = l.Details
            })
            .ToList();
    }
}