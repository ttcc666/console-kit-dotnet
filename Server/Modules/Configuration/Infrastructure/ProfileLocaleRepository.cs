using SqlSugar;
using static ConsoleKit.Infrastructure.Persistence.Store;

namespace ConsoleKit.Configuration;

internal sealed class ProfileLocaleRepository(Store store) : IProfileLocaleRepository
{
    public string? Get(string account)
    {
        using var connection = store.Open();
        return Orm(connection).Queryable<LocalePreference>()
            .Where(row => row.account == account)
            .Select(row => row.locale)
            .First();
    }

    public void Save(string account, string locale)
    {
        using var connection = store.Open();
        using var transaction = connection.BeginTransaction();
        Lock(connection, transaction, "preferences:" + account);
        var orm = Orm(connection, transaction);
        if (orm.Updateable<LocalePreference>()
            .SetColumns(row => row.locale == locale)
            .Where(row => row.account == account)
            .ExecuteCommand() == 0)
        {
            orm.Insertable(new LocalePreference { account = account, locale = locale }).ExecuteCommand();
        }
        transaction.Commit();
    }
}
