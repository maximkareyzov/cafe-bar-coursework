namespace CafeBar.Modules.Administration.UI;

// объединяет вкладки раздела «Администрирование»
public class AdminViewModel
{
    public AdminViewModel()
    {
        Audit = new AuditViewModel();
        Database = new DatabaseViewModel();
        Database.AuditChanged += Audit.Reload;
    }

    public AuditViewModel Audit { get; }

    public DatabaseViewModel Database { get; }
}
